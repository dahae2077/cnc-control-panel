using System.Net.Sockets;
using System.Text;
using Xunit;

namespace GrblPilot.Simulator.Tests;

/// <summary>
/// End-to-end integration tests: TCP connection, full protocol handshake, GCode streaming.
/// </summary>
public class GrblSessionIntegrationTests : IAsyncLifetime
{
    private TcpGrblServer? _server;
    private SimulatorConfig _config = null!;
    private CancellationTokenSource _serverCts = null!;
    private Task _serverTask = null!;
    private const int Port = 23323;

    public async Task InitializeAsync()
    {
        _config = new SimulatorConfig
        {
            Port = Port,
            Axes = 3,
            MaxTravelX = 300, MaxTravelY = 200, MaxTravelZ = 100,
            MaxFeedRate = 2000, RapidFeedRate = 5000,
            FirmwareVersion = "1.1f", FirmwareBuild = "20230401",
            Identity = "grblHAL",
            PlanBufferSize = 15, RxBufferSize = 128,
            SpindleMaxRPM = 12000,
            EnableAutoReporting = false
        };
        var logger = new TestLogger();
        _server = new TcpGrblServer(_config, logger);
        _serverCts = new CancellationTokenSource();
        _serverTask = _server.StartAsync(_serverCts.Token);
        await Task.Delay(200);
    }

    public async Task DisposeAsync()
    {
        _serverCts.Cancel();
        try { await Task.WhenAny(_serverTask, Task.Delay(1000)); } catch { }
        _server?.Dispose();
    }

    private static async Task<TestConnection> ConnectAsync()
    {
        var client = new TcpClient();
        await client.ConnectAsync("localhost", Port);
        client.NoDelay = true;
        var stream = client.GetStream();
        var reader = new StreamReader(stream, Encoding.ASCII);
        var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true, NewLine = "\r\n" };
        return new TestConnection(client, stream, reader, writer);
    }

    private static async Task<string> ReadLineAsync(StreamReader reader, int timeoutMs = 2000)
    {
        var readTask = reader.ReadLineAsync();
        var completed = await Task.WhenAny(readTask, Task.Delay(timeoutMs));
        if (completed == readTask)
            return await readTask ?? throw new TimeoutException("Connection closed");
        throw new TimeoutException("Timed out waiting for response line");
    }

    private class TestConnection : IDisposable
    {
        public TcpClient Client { get; }
        public NetworkStream Stream { get; }
        public StreamReader Reader { get; }
        public StreamWriter Writer { get; }

        public TestConnection(TcpClient c, NetworkStream s, StreamReader r, StreamWriter w)
        {
            Client = c; Stream = s; Reader = r; Writer = w;
        }

        public void Dispose()
        {
            Writer.Dispose();
            Reader.Dispose();
            Stream.Dispose();
            Client.Dispose();
        }
    }

    [Fact]
    public async Task Connect_Receives_WelcomeMessage()
    {
        using var conn = await ConnectAsync();
        var welcome = await ReadLineAsync(conn.Reader);
        Assert.Contains("grblHAL", welcome);
    }

    [Fact]
    public async Task StatusReport_QuestionMark_Returns_ValidReport()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // consume welcome

        await conn.Writer.WriteLineAsync("?");
        var report = await ReadLineAsync(conn.Reader);
        Assert.NotNull(report);
        Assert.StartsWith("<", report);
        Assert.EndsWith(">", report);
        Assert.Contains("Idle", report);
        Assert.Contains("MPos:", report);
    }

    [Fact]
    public async Task StatusReport_RT_Byte_Returns_ValidReport()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // consume welcome

        conn.Stream.WriteByte(0x80); // CMD_STATUS_REPORT
        var report = await ReadLineAsync(conn.Reader);
        Assert.StartsWith("<", report);
        Assert.EndsWith(">", report);
    }

    [Fact]
    public async Task InfoQuery_DollarI_Returns_Firmware()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        await conn.Writer.WriteLineAsync("$I");
        var info = await ReadLineAsync(conn.Reader);
        Assert.StartsWith("[$I:", info);
        Assert.Contains("grblHAL", info);

        var ok = await ReadLineAsync(conn.Reader);
        Assert.Equal("ok", ok);
    }

    [Fact]
    public async Task InfoExtended_DollarIPlus_Returns_MultiLine()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        await conn.Writer.WriteLineAsync("$I+");
        var verLine = await ReadLineAsync(conn.Reader);
        Assert.StartsWith("[VER:", verLine);

        var axsLine = await ReadLineAsync(conn.Reader);
        Assert.StartsWith("[AXS:", axsLine);

        await ReadLineAsync(conn.Reader); // OPT
        await ReadLineAsync(conn.Reader); // NEWOPT
        await ReadLineAsync(conn.Reader); // FIRMWARE
        await ReadLineAsync(conn.Reader); // FW / BOARD / MCU
        var ok = await ReadLineAsync(conn.Reader);
        Assert.Equal("ok", ok);
    }

    [Fact]
    public async Task SettingsQuery_DollarDollar_Returns_Settings()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        await conn.Writer.WriteLineAsync("$$");
        var firstSetting = await ReadLineAsync(conn.Reader);
        Assert.StartsWith("$0=", firstSetting);

        string? line;
        int count = 0;
        while ((line = await ReadLineAsync(conn.Reader)) != "ok")
        {
            count++;
            if (count > 40) break;
        }
        Assert.True(count >= 20, $"Expected >=20 settings, got {count}");
    }

    [Fact]
    public async Task GCode_SimpleMove_Returns_Ok()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        // Use high feed rate to minimize motion delay
        await conn.Writer.WriteLineAsync("G1 X10 F5000");
        var response = await ReadLineAsync(conn.Reader, 5000);
        Assert.Equal("ok", response);
    }

    [Fact]
    public async Task GCode_MultipleMoves_AllReturnOk()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        await conn.Writer.WriteLineAsync("G1 X5 F5000");
        Assert.Equal("ok", await ReadLineAsync(conn.Reader, 5000));

        await conn.Writer.WriteLineAsync("G1 Y5 F5000");
        Assert.Equal("ok", await ReadLineAsync(conn.Reader, 5000));

        await conn.Writer.WriteLineAsync("G1 Z5 F5000");
        Assert.Equal("ok", await ReadLineAsync(conn.Reader, 5000));
    }

    [Fact]
    public async Task RealTimeCommand_Reset_SendsWelcomeAgain()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        conn.Stream.WriteByte(0x18); // CMD_RESET
        var newWelcome = await ReadLineAsync(conn.Reader);
        Assert.Contains("grblHAL", newWelcome);
    }

    [Fact]
    public async Task RealTimeCommand_FeedHold_ThenStatus()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        conn.Stream.WriteByte(0x82); // CMD_FEED_HOLD
        await Task.Delay(50);

        conn.Stream.WriteByte(0x80); // CMD_STATUS_REPORT
        var report = await ReadLineAsync(conn.Reader);
        Assert.Contains("Hold", report);
    }

    [Fact]
    public async Task SystemCommand_DollarG_Returns_ParserState()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        await conn.Writer.WriteLineAsync("$G");
        var gc = await ReadLineAsync(conn.Reader);
        Assert.StartsWith("[GC:", gc);
        Assert.EndsWith("]", gc);

        var ok = await ReadLineAsync(conn.Reader);
        Assert.Equal("ok", ok);
    }

    [Fact]
    public async Task SystemCommand_DollarX_Unlock_Returns_Ok()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        await conn.Writer.WriteLineAsync("$X");
        var response = await ReadLineAsync(conn.Reader);
        Assert.Equal("ok", response);
    }

    [Fact]
    public async Task SystemCommand_DollarH_Home_Returns_Ok()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        await conn.Writer.WriteLineAsync("$H");
        var response = await ReadLineAsync(conn.Reader);
        Assert.Equal("ok", response);
    }

    [Fact]
    public async Task Spindle_Commands_Work()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        await conn.Writer.WriteLineAsync("M3 S5000");
        Assert.Equal("ok", await ReadLineAsync(conn.Reader));

        await conn.Writer.WriteLineAsync("M5");
        Assert.Equal("ok", await ReadLineAsync(conn.Reader));
    }

    [Fact]
    public async Task Coolant_Commands_Work()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        await conn.Writer.WriteLineAsync("M8");
        Assert.Equal("ok", await ReadLineAsync(conn.Reader));

        await conn.Writer.WriteLineAsync("M9");
        Assert.Equal("ok", await ReadLineAsync(conn.Reader));
    }

    [Fact]
    public async Task FeedOverride_Sequence_AdjustsCorrectly()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        conn.Stream.WriteByte(0x90); // reset to 100%
        conn.Stream.WriteByte(0x91); // coarse plus -> 110%
        conn.Stream.WriteByte(0x91); // coarse plus -> 120%
        conn.Stream.WriteByte(0x80); // status report

        var report = await ReadLineAsync(conn.Reader);
        Assert.Contains("Ov:120", report);
    }

    [Fact]
    public async Task Percent_Demarcation_Returns_Ok()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        await conn.Writer.WriteLineAsync("%");
        var response = await ReadLineAsync(conn.Reader);
        Assert.Equal("ok", response);
    }

    [Fact]
    public async Task Empty_Line_Returns_Ok()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        await conn.Writer.WriteLineAsync("");
        var response = await ReadLineAsync(conn.Reader);
        Assert.Equal("ok", response);
    }

    /// <summary>
    /// A manual tool change (M6) parks the controller: like grblHAL, the line is not
    /// acknowledged while the change is pending, the status report shows the Tool state, the
    /// operator acknowledges with 0xA3, and the line is acknowledged when the **cycle start**
    /// releases the program (agent/specs/grbl-protocol.md §8).
    /// </summary>
    [Fact]
    public async Task ManualToolChange_M6_IsAcknowledgedAfterToolAckAndCycleStart()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        await conn.Writer.WriteLineAsync("T1 M6");
        await Task.Delay(200); // give the controller time to (wrongly) acknowledge the line

        // The first line after the status query must be the report: a premature "ok" would
        // arrive before it and fail the assertion below.
        conn.Stream.WriteByte(0x80); // CMD_STATUS_REPORT
        var report = await ReadLineAsync(conn.Reader);
        Assert.StartsWith("<", report);
        Assert.Contains("Tool", report);

        conn.Stream.WriteByte(0xA3); // CMD_TOOL_ACK — 보조 버퍼로 넘어갈 뿐, 재개가 아니다
        await Task.Delay(200);

        conn.Stream.WriteByte(0x81); // CMD_CYCLE_START — 주 버퍼로 돌아와 줄을 끝낸다
        Assert.Equal("ok", await ReadLineAsync(conn.Reader));

        conn.Stream.WriteByte(0x80);
        Assert.Contains("Idle", await ReadLineAsync(conn.Reader));
    }

    /// <summary>
    /// The `ok` for a move goes out when the planner takes it, not when it finishes (§6.2), so the
    /// next line — here the `M6` — is interpreted while that move is still running. When the move
    /// ended, the planner used to put the machine back in Idle and wipe the Tool state the change
    /// had just set: the sender never saw the change and its job sat at the M6 until it timed out.
    /// </summary>
    [Fact]
    public async Task ManualToolChange_WhileThePreviousMoveIsStillRunning_KeepsTheToolState()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        await conn.Writer.WriteLineAsync("G0 Z10");   // 120 ms at the configured rapid rate
        Assert.Equal("ok", await ReadLineAsync(conn.Reader));

        await conn.Writer.WriteLineAsync("T1 M6");    // interpreted while that move is running

        // Wait past the end of the move before asking: that is when the state used to be wiped.
        await Task.Delay(600);

        conn.Stream.WriteByte(0x80); // CMD_STATUS_REPORT
        Assert.Contains("Tool", await ReadLineAsync(conn.Reader));
    }

    /// <summary>
    /// A soft reset aborts the program, so it aborts the parked tool change with it. Otherwise the
    /// line stays held: the executor awaits a release that only cycle start used to give, so after
    /// a reset the controller still answered real-time commands but silently swallowed every
    /// following line.
    /// </summary>
    [Fact]
    public async Task SoftReset_WhileAToolChangeIsPending_DropsTheParkedLine()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        await conn.Writer.WriteLineAsync("T1 M6");
        await Task.Delay(200);            // parked: the line is held

        conn.Stream.WriteByte(0x18);      // CMD_RESET
        Assert.StartsWith("grblHAL", await ReadLineAsync(conn.Reader)); // welcome on reset

        // The program is gone, so the machine must take a new line again.
        await conn.Writer.WriteLineAsync("G21");
        Assert.Equal("ok", await ReadLineAsync(conn.Reader));

        conn.Stream.WriteByte(0x80);
        Assert.Contains("Idle", await ReadLineAsync(conn.Reader));
    }

    /// <summary>The same for a stop: the sender gave up on the program, so the held line goes too.</summary>
    [Fact]
    public async Task Stop_WhileAToolChangeIsPending_DropsTheParkedLine()
    {
        using var conn = await ConnectAsync();
        await ReadLineAsync(conn.Reader); // welcome

        await conn.Writer.WriteLineAsync("T1 M6");
        await Task.Delay(200);            // parked

        conn.Stream.WriteByte(0x19);      // CMD_STOP
        await Task.Delay(100);

        await conn.Writer.WriteLineAsync("G21");
        Assert.Equal("ok", await ReadLineAsync(conn.Reader));
    }
}

/// <summary>Test logger that discards output.</summary>
public class TestLogger : ILogger
{
    public void Log(string message)
    {
        // Silent for tests; uncomment for debugging
        // System.Diagnostics.Debug.WriteLine($"[{DateTime.Now:HH:mm:ss}] {message}");
    }
}
