using System.Globalization;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace GrblPilot.Simulator.Tests;

/// <summary>
/// `agent/specs/grbl-protocol.md` 를 **실행으로** 검증한다(문서 §11.2). 이 파일이 실패하면 문서와
/// 시뮬레이터가 어긋난 것이다 — 둘 중 하나를 고치고 다시 돌린다.
/// </summary>
/// <remarks>
/// 실제 컨트롤러의 규칙 중 여기서 고정하는 것:
/// <list type="bullet">
/// <item>§6.3 실시간 명령은 모션 중에도 즉시 처리된다(모션에 막히지 않는다)</item>
/// <item>§7.1 상태 보고의 위치는 이동 중에도 현재 값이다</item>
/// <item>§6.2 `ok` 는 planner 가 줄을 받아들인 시점이고, 이동이 끝난 시점이 아니다</item>
/// <item>§6.2 `Bf:` 는 planner 여유를 보고한다</item>
/// <item>§7.3 피드 홀드는 현재 위치에서 멈추고, 사이클 시작이 남은 구간을 잇는다</item>
/// <item>§8 수동 공구 교체는 `Tool` 상태 → `0xA3` → **사이클 시작** 순서로 재개된다</item>
/// </list>
/// </remarks>
public class ProtocolConformanceTests : IAsyncLifetime
{
    private const int Port = 23324;

    /// <summary>50mm at F600 = 5초. 이동 중 관찰 창을 만들 만큼 길고 테스트는 빠르다.</summary>
    private const string SlowMove = "G1 X50 F600";
    private const double SlowMoveSeconds = 5d;

    private TcpGrblServer? _server;
    private SimulatorConfig _config = null!;
    private CancellationTokenSource _serverCts = null!;
    private Task _serverTask = null!;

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

        _server = new TcpGrblServer(_config, new TestLogger());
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

    // ── Test 1: 실시간 명령은 모션에 막히지 않는다 (§6.3) ─────────────────────────

    [Fact]
    public async Task RealtimeCommands_AreAnsweredWhileAMoveIsRunning()
    {
        using var conn = await ConnectAsync();
        await conn.SendLineAsync("G21");
        await conn.ExpectOkAsync();

        conn.SendLine(SlowMove);

        // 이동이 끝나기를 기다리지 않고 곧바로 상태를 묻는다.
        await Task.Delay(200);
        var started = DateTime.UtcNow;

        string report = await conn.ReadStatusAsync(within: TimeSpan.FromMilliseconds(750));
        var elapsed = DateTime.UtcNow - started;

        Assert.True(elapsed < TimeSpan.FromMilliseconds(750),
            $"실시간 상태 요청은 즉시 답해야 한다 (실제 {elapsed.TotalMilliseconds:F0}ms)");
        Assert.Contains("Run", report);
    }

    // ── Test 2: 이동 중 위치는 현재 값이다 (§7.1) ─────────────────────────────────

    [Fact]
    public async Task StatusReports_ShowThePositionMovingDuringAMove()
    {
        using var conn = await ConnectAsync();
        await conn.SendLineAsync("G21");
        await conn.ExpectOkAsync();
        await conn.SendLineAsync("G0 X0 Y0 Z0");
        await conn.ExpectOkAsync();

        conn.SendLine(SlowMove);
        await Task.Delay(200);

        var first = ParsePosition(await conn.ReadStatusAsync(within: TimeSpan.FromSeconds(1)));
        await Task.Delay(600);
        var second = ParsePosition(await conn.ReadStatusAsync(within: TimeSpan.FromSeconds(1)));

        Assert.True(first.X < 50d, $"이동이 아직 끝나지 않았다 (X={first.X:F3})");
        Assert.True(second.X > first.X,
            $"이동 중에는 위치가 진행해야 한다 (X {first.X:F3} → {second.X:F3})");
    }

    // ── Test 3: ok 는 수용 시점에 온다 (§6.2) ─────────────────────────────────────

    [Fact]
    public async Task OkComesWhenTheLineIsAccepted_NotWhenTheMoveEnds()
    {
        using var conn = await ConnectAsync();
        await conn.SendLineAsync("G21");
        await conn.ExpectOkAsync();

        var watch = System.Diagnostics.Stopwatch.StartNew();
        await conn.SendLineAsync(SlowMove);
        await conn.ExpectOkAsync();
        watch.Stop();

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(SlowMoveSeconds / 2d),
            $"ok 는 planner 수용 시점에 온다 — 이동 완료가 아니다 (실제 {watch.Elapsed.TotalSeconds:F1}s)");
    }

    // ── Test 4: Bf 는 planner 여유를 보고한다 (§6.2) ────────────────────────────

    [Fact]
    public async Task BfReportsTheFreePlannerBlocks()
    {
        using var conn = await ConnectAsync();
        await conn.SendLineAsync("G21");
        await conn.ExpectOkAsync();

        int idle = ParseBfPlanner(await conn.ReadStatusAsync(within: TimeSpan.FromSeconds(1)));
        Assert.Equal(_config.PlanBufferSize, idle);

        conn.SendLine(SlowMove);
        await Task.Delay(200);

        int busy = ParseBfPlanner(await conn.ReadStatusAsync(within: TimeSpan.FromSeconds(1)));
        Assert.True(busy < idle, $"실행 중인 이동은 planner 블록을 점유한다 (Bf {idle} → {busy})");
    }

    // ── Test 5: 피드 홀드는 현재 위치에서 멈추고 재개가 잇는다 (§7.3) ──────────────

    [Fact]
    public async Task FeedHold_StopsWhereItIs_AndCycleStartCarriesOn()
    {
        using var conn = await ConnectAsync();
        await conn.SendLineAsync("G21");
        await conn.ExpectOkAsync();

        conn.SendLine(SlowMove);
        await Task.Delay(400);
        conn.SendRealtime(GrblCommands.CMD_FEED_HOLD);

        await Task.Delay(300);
        var held = ParsePosition(await conn.ReadStatusAsync(within: TimeSpan.FromSeconds(1)));
        await Task.Delay(400);
        var stillHeld = ParsePosition(await conn.ReadStatusAsync(within: TimeSpan.FromSeconds(1)));

        Assert.True(held.X > 0d, "이동이 시작된 뒤에 홀드했다");
        Assert.True(held.X < 50d, $"홀드는 끝점으로 점프하지 않는다 (X={held.X:F3})");
        Assert.True(Math.Abs(stillHeld.X - held.X) < 0.05d,
            $"홀드 중에는 위치가 고정된다 ({held.X:F3} → {stillHeld.X:F3})");

        conn.SendRealtime(GrblCommands.CMD_CYCLE_START);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        double x = stillHeld.X;

        while (x < 49.9d && watch.Elapsed < TimeSpan.FromSeconds(SlowMoveSeconds + 3d))
        {
            await Task.Delay(100);
            x = ParsePosition(await conn.ReadStatusAsync(within: TimeSpan.FromSeconds(1))).X;
        }

        Assert.True(x > 49.9d, $"사이클 시작은 남은 구간을 이어서 끝낸다 (X={x:F3})");
    }

    // ── Test 6: 공구 교체는 ack + 사이클 시작으로 재개된다 (§8) ────────────────────

    [Fact]
    public async Task ManualToolChange_ResumesOnToolAckAndCycleStart()
    {
        using var conn = await ConnectAsync();
        await conn.SendLineAsync("G21");
        await conn.ExpectOkAsync();

        await conn.SendLineAsync("T1 M6");

        // `?` 는 실시간 바이트라 도착 즉시 답한다 — 컨트롤러가 아직 M6 줄을 해석하는 중일 수 있으므로
        // Tool 상태가 나올 때까지 폴링한다(한 번 읽고 단정하면 순서에 따라 흔들린다).
        string report = await conn.ReadStatusAsync(within: TimeSpan.FromSeconds(1));
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
        while (!report.Contains("Tool") && DateTime.UtcNow < deadline)
            report = await conn.ReadStatusAsync(within: deadline - DateTime.UtcNow);

        Assert.Contains("Tool", report);

        Assert.Null(await conn.TryReadLineAsync(TimeSpan.FromMilliseconds(300)));
        conn.SendRealtime(GrblCommands.CMD_TOOL_ACK);

        Assert.Null(await conn.TryReadLineAsync(TimeSpan.FromMilliseconds(300)));
        conn.SendRealtime(GrblCommands.CMD_CYCLE_START);

        Assert.NotNull(await conn.TryReadLineAsync(TimeSpan.FromSeconds(1)));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────

    private static (double X, double Y, double Z) ParsePosition(string report)
    {
        var m = Regex.Match(report, @"MPos:(-?[\d.]+),(-?[\d.]+),(-?[\d.]+)");

        Assert.True(m.Success, $"상태 보고에 MPos 가 있어야 한다: {report}");

        return (double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture));
    }

    private static int ParseBfPlanner(string report)
    {
        var m = Regex.Match(report, @"Bf:(\d+),(\d+)");

        Assert.True(m.Success, $"상태 보고에 Bf 가 있어야 한다: {report}");

        return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    private static async Task<TestConnection> ConnectAsync()
    {
        var client = new TcpClient();
        await client.ConnectAsync("localhost", Port);
        client.NoDelay = true;

        var stream = client.GetStream();
        var reader = new StreamReader(stream, Encoding.ASCII);
        var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true, NewLine = "\r\n" };

        var connection = new TestConnection(client, stream, reader, writer);

        // 컨트롤러는 연결하면 환영 문구를 먼저 보낸다(grblHAL 도 그렇다). 시나리오는 그 다음부터
        // 읽으므로, 여기서 한 줄 소비해 둔다.
        _ = await connection.ReadLineAsync();

        return connection;
    }

    /// <summary>A connection that knows how to talk Grbl: lines, real-time bytes, status reports.</summary>
    private sealed class TestConnection : IDisposable
    {
        public TcpClient Client { get; }
        public NetworkStream Stream { get; }
        public StreamReader Reader { get; }
        public StreamWriter Writer { get; }

        public TestConnection(TcpClient c, NetworkStream s, StreamReader r, StreamWriter w)
        {
            Client = c; Stream = s; Reader = r; Writer = w;
        }

        /// <summary>A line command. No read: the caller decides what to wait for.</summary>
        public void SendLine(string line) => Writer.WriteLine(line);

        public Task SendLineAsync(string line)
        {
            Writer.WriteLine(line);
            return Task.CompletedTask;
        }

        /// <summary>A real-time byte: no newline, handled immediately by the controller.</summary>
        public void SendRealtime(byte command) => Stream.WriteByte(command);

        /// <summary>Wait for the next line and require it to be "ok".</summary>
        public async Task ExpectOkAsync(int timeoutMs = 3000)
        {
            string line = await ReadLineAsync(timeoutMs);

            Assert.Equal("ok", line);
        }

        public async Task<string?> TryReadLineAsync(TimeSpan within)
        {
            // 하나의 읽기를 계속 재사용한다: 시간 초과로 버린 읽기가 스트림을 붙잡고 있으면
            // 다음 읽기가 "The stream is currently in use" 로 실패한다.
            _pendingRead ??= Reader.ReadLineAsync();

            var done = await Task.WhenAny(_pendingRead, Task.Delay(within));

            if (done != _pendingRead)
                return null;

            string? line = await _pendingRead;
            _pendingRead = null;

            return line;
        }

        private Task<string?>? _pendingRead;

        public async Task<string> ReadLineAsync(int timeoutMs = 2000)
        {
            string? line = await TryReadLineAsync(TimeSpan.FromMilliseconds(timeoutMs));

            Assert.True(line is not null, "제한 시간 안에 응답이 와야 한다");
            return line!;
        }

        /// <summary>Ask for a status report and read it, skipping anything else on the wire.</summary>
        public async Task<string> ReadStatusAsync(TimeSpan? within = null)
        {
            var deadline = DateTime.UtcNow + (within ?? TimeSpan.FromSeconds(2));

            SendRealtime(GrblCommands.CMD_STATUS_REPORT);

            while (DateTime.UtcNow < deadline)
            {
                string? line = await TryReadLineAsync(deadline - DateTime.UtcNow);

                if (line is null)
                    break;

                if (line.StartsWith('<'))
                    return line;
            }

            throw new TimeoutException("상태 보고가 오지 않았다");
        }

        public void Dispose()
        {
            Writer.Dispose();
            Reader.Dispose();
            Stream.Dispose();
            Client.Dispose();
        }
    }
}
