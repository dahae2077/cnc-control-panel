using System.Net.Sockets;
using System.Text;

namespace GrblPilot.Simulator;

/// <summary>
/// Per-client TCP session: handles framing, real-time commands,
/// GCode parsing, and response generation according to the GrblHAL protocol.
/// </summary>
public class GrblSession : IDisposable
{
    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly VirtualMachine _machine;
    private readonly MovePlanner _planner;
    private readonly GCodeInterpreter _interpreter;
    private readonly ResponseBuilder _responses;
    private readonly SystemCommands _systemCommands;
    private readonly RealTimeCommandHandler _commands;
    private readonly SimulatorConfig _config;
    private readonly CancellationTokenSource _cts = new();
    private readonly byte[] _readBuffer = new byte[256];
    private readonly List<byte> _lineBuffer = new(256);
    private bool _lastWasCr;
    private readonly ILogger _logger;

    /// <summary>
    /// 줄 실행 대기열. **읽기 루프는 여기에 넣기만 한다** — 실행(모션)이 읽기 루프를 막으면
    /// 실시간 명령이 모션 뒤에 줄을 서게 된다(`agent/specs/grbl-protocol.md` §6.3).
    /// </summary>
    private readonly Queue<string> _pendingLines = new();
    private readonly SemaphoreSlim _lineReady = new(0);
    private readonly object _lineGate = new();
    private readonly object _writeLock = new();

    /// <summary>`M6` 줄의 `ok` 를 보류하고 있는 동안 켜진다. 사이클 시작이 풀어 준다(§8).</summary>
    private TaskCompletionSource<bool>? _toolChangeRelease;
    private long _resetGeneration;

    private Task? _readTask;
    private Task? _executorTask;
    private Task? _autoReportTask;
    private bool _disposed;

    public GrblSession(TcpClient client, SimulatorConfig config, ILogger logger)
    {
        _client = client;
        _stream = client.GetStream();
        _config = config;
        _logger = logger;

        _machine = new VirtualMachine(config);
        _planner = new MovePlanner(_machine, config);
        _interpreter = new GCodeInterpreter(_machine, _planner);
        var ota = new OtaSimulator(config, _machine, SendLine);
        _responses = new ResponseBuilder(_machine, config, ota);
        _systemCommands = new SystemCommands(_machine, _responses, SendLine, HomeAsync, ProcessJogCommandAsync, ota);
        _commands = new RealTimeCommandHandler(_machine, _planner, _responses, logger, SendLine,
                                               HandleCycleStart, AbortToolChange, StartAutoReporting, _cts.Token);
    }

    /// <summary>Start the read loop and send welcome message.</summary>
    public void Start()
    {
        _logger.Log($"Client connected: {_client.Client.RemoteEndPoint}");

        // Send welcome message (like grblHAL on boot)
        SendLine(_responses.WelcomeMessage);

        _executorTask = Task.Run(() => ExecuteLinesAsync(_cts.Token));
        _readTask = ReadLoopAsync(_cts.Token);
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                int bytesRead;
                try
                {
                    bytesRead = await _stream.ReadAsync(_readBuffer, 0, _readBuffer.Length, ct);
                }
                catch (IOException) { break; }
                catch (ObjectDisposedException) { break; }

                if (bytesRead == 0) break; // client disconnected

                for (int i = 0; i < bytesRead; i++)
                {
                    byte b = _readBuffer[i];

                    // Real-time commands: handle immediately
                    if (GrblCommands.IsRealTimeCommand(b))
                    {
                        _commands.Dispatch(b);
                        continue;
                    }

                    // Character commands: !, ~, ?
                    if (b is (byte)'!' or (byte)'~' or (byte)'?')
                    {
                        _commands.Character((char)b);
                        continue;
                    }

                    // Line data: buffer until \r or \n (matching Grbl/grblHAL, which accepts CR, LF, or CRLF).
                    // Collapse CRLF into a single line terminator while still acknowledging empty lines with ok.
                    if (b == (byte)'\r')
                    {
                        _lastWasCr = true;
                        EnqueueLine();
                    }
                    else if (b == (byte)'\n')
                    {
                        if (_lastWasCr)
                        {
                            _lastWasCr = false;
                            continue;
                        }
                        EnqueueLine();
                    }
                    else
                    {
                        _lastWasCr = false;
                        _lineBuffer.Add(b);
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            _logger.Log($"Client disconnected: {_client.Client.RemoteEndPoint}");
            Dispose();
        }
    }

    private void EnqueueLine()
    {
        string line = _lineBuffer.Count > 0
            ? Encoding.ASCII.GetString(_lineBuffer.ToArray())
            : string.Empty;
        _lineBuffer.Clear();

        // 실행이 아니라 **대기열에 넣는다**: 모션이 읽기 루프를 막으면
        // 그 동안 실시간 명령이 처리되지 않는다(§6.3).
        lock (_lineGate)
            _pendingLines.Enqueue(line);

        _lineReady.Release();
    }

    /// <summary>
    /// 줄을 하나씩, 순서대로 실행한다. 읽기 루프와 다른 작업이므로 모션 중에도 실시간 명령과
    /// 상태 보고가 계속 흐른다.
    /// </summary>
    private async Task ExecuteLinesAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await _lineReady.WaitAsync(ct);

                string? line;

                lock (_lineGate)
                    line = _pendingLines.Count > 0 ? _pendingLines.Dequeue() : null;

                if (line is null)
                    continue;

                await ProcessLineAsync(line, ct);
            }
        }
        catch (OperationCanceledException) { }
    }

    #region Tool change

    /// <summary>
    /// 사이클 시작: 멈춘 이동을 잇고, `M6` 로 보류된 `ok` 를 풀어 준다(§7.3, §8).
    /// </summary>
    private void HandleCycleStart()
    {
        _planner.Resume();

        if (_machine.State == GrblState.Hold)
            _machine.SetState(_planner.IsBusy ? GrblState.Run : GrblState.Idle);

        _toolChangeRelease?.TrySetResult(true);
    }

    /// <summary>
    /// Drop a parked manual tool change: a reset or a stop ends the program, so the line the change
    /// was holding goes with it instead of keeping the line executor blocked for good.
    /// </summary>
    /// <remarks>
    /// Releasing with <c>false</c> tells the executor the line was abandoned, so it is not
    /// acknowledged — a sender that got an "ok" here would stream on as if the controller had
    /// taken the line.
    /// </remarks>
    private void AbortToolChange()
    {
        Interlocked.Increment(ref _resetGeneration);
        lock (_lineGate)
            _pendingLines.Clear();

        if (!_machine.ToolChangePending)
            return;

        _logger.Log("  → tool change dropped (reset/stop)");

        _machine.ToolChangePending = false;
        _toolChangeRelease?.TrySetResult(false);
        _toolChangeRelease = null;
    }

    #endregion

    #region Line processing

    private async Task ProcessLineAsync(string line, CancellationToken ct)
    {
        _logger.Log($"  ← LINE: {line}");

        if (string.IsNullOrWhiteSpace(line))
        {
            SendLine("ok");
            return;
        }

        // System commands ($...)
        if (line.StartsWith('$'))
        {
            _systemCommands.Handle(line);
            return;
        }

        // Program demarcation
        if (line == "%")
        {
            SendLine("ok");
            return;
        }

        // A probe move is run to its end before it is acknowledged, and it answers with the position it
        // stopped at — the acknowledgement waits for the probe (agent/specs/grbl-protocol.md §9.1).
        if (GCodeInterpreter.TryParseProbe(line, out ProbeMove probe))
        {
            IReadOnlyList<string> replies = await _interpreter.ExecuteProbeAsync(probe, ct);

            foreach (string reply in replies)
                SendLine(reply);

            _logger.Log($"  → probe {(probe.Away ? "release" : "touch")} {probe.Axis}: " +
                        $"{string.Join(" / ", replies)}");
            return;
        }

        // GCode line
        try
        {
            long generation = Volatile.Read(ref _resetGeneration);
            long requestedAt = Environment.TickCount64;
            var (response, delayMs) = await _interpreter.ExecuteLineAsync(line, ct);

            // A reset or stop arrived while this line was executing: the line went with the
            // aborted program, so do not acknowledge it (sending "ok" after a reset makes the
            // sender stream the next line into a reset controller).
            if (generation != Volatile.Read(ref _resetGeneration))
            {
                _logger.Log("  → (line dropped — reset/stop arrived mid-execution)");
                return;
            }

            // A manual tool change withholds the acknowledgement: the operator acknowledges with
            // 0xA3, and the program resumes on **cycle start** (agent/specs/grbl-protocol.md §8).
            if (_machine.ToolChangePending && string.IsNullOrEmpty(response))
            {
                _logger.Log("  → (M6 parked — the line is acknowledged after the tool ack and a cycle start)");

                var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _toolChangeRelease = release;

                bool resumed = await release.Task.ConfigureAwait(false);

                _machine.ToolChangePending = false;
                _machine.SetState(_planner.IsBusy ? GrblState.Run : GrblState.Idle);

                if (!resumed)
                {
                    // The park was aborted (reset, stop): the line went with the program, so it must
                    // not be acknowledged — the sender would otherwise carry on streaming as if the
                    // controller had taken it.
                    _logger.Log("  → tool change aborted (reset/stop)");
                    return;
                }

                SendLine("ok");
                _logger.Log("  → tool change released (cycle start)");
                return;
            }

            SendLine(response);

            // `delayMs` 는 이 이동의 시간일 뿐이다. 플래너 버퍼가 가득 차 빈 블록을 기다린
            // 시간을 따로 남긴다 — 이 값이 없으면 "delay: 84ms" 만 보고 통신이 느린 것처럼
            // 오진한다(실제로는 컨트롤러가 앞선 이동을 실행하는 중이다).
            long waited = Environment.TickCount64 - requestedAt - (long)delayMs;

            _logger.Log(waited > 50
                ? $"  → {response} (move: {delayMs:F0}ms, waited: {waited}ms for a free planner block)"
                : $"  → {response} (delay: {delayMs:F0}ms)");
        }
        catch (OperationCanceledException)
        {
            _machine.SetState(GrblState.Idle);
            SendLine("error:1"); // Interrupted
        }
    }

    private async Task HomeAsync()
    {
        _machine.SetState(GrblState.Home);
        _machine.IsHoming = true;
        SendLine("ok"); // acknowledge home start

        // Homing is motion too: it goes through the planner so the position is reported live.
        try
        {
            await _planner.AcceptAsync(0, 0, 0, _config.RapidFeedRate, isRapid: true);
            await _planner.WaitUntilIdleAsync();
        }
        catch (OperationCanceledException) { }

        _machine.MoveTo(0, 0, 0);
        _machine.IsHomed = true;
        _machine.IsHoming = false;
        _machine.SetState(GrblState.Idle);
    }

    /// <summary>Parse and execute a $J= jog command.</summary>
    private async Task ProcessJogCommandAsync(string args)
    {
        // Format: $J=G91 [axis][distance] ... F<rate>
        // Example: $J=G91 X10 F500 or $J=G91 Y-5 X10 F300

        var words = new Dictionary<char, double>();
        var matches = System.Text.RegularExpressions.Regex.Matches(args,
            @"([A-Za-z])([+-]?\d*\.?\d+)");

        foreach (System.Text.RegularExpressions.Match m in matches)
        {
            char letter = char.ToUpperInvariant(m.Groups[1].Value[0]);
            if (double.TryParse(m.Groups[2].Value,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double val))
            {
                words[letter] = val;
            }
        }

        double targetX = _machine.X, targetY = _machine.Y, targetZ = _machine.Z;
        bool hasMotion = false;
        double feedRate = _machine.FeedRate;

        foreach (var (letter, value) in words)
        {
            switch (letter)
            {
                case 'X': targetX += value; hasMotion = true; break;
                case 'Y': targetY += value; hasMotion = true; break;
                case 'Z': targetZ += value; hasMotion = true; break;
                case 'F': feedRate = Math.Abs(value); break;
            }
        }

        if (hasMotion)
        {
            _machine.SetState(GrblState.Jog);
            SendLine("ok");
            try
            {
                await _planner.AcceptAsync(targetX, targetY, targetZ, feedRate, isRapid: false);
                await _planner.WaitUntilIdleAsync();
            }
            catch (OperationCanceledException) { }
            if (_machine.State == GrblState.Jog)
                _machine.SetState(GrblState.Idle);
        }
        else
        {
            SendLine("ok");
        }
    }

    #endregion

    #region Auto-reporting

    private void StartAutoReporting()
    {
        if (_autoReportTask != null) return;

        _autoReportTask = Task.Run(async () =>
        {
            try
            {
                while (!_cts.IsCancellationRequested && _machine.AutoReportingEnabled)
                {
                    try
                    {
                        await Task.Delay(_config.AutoReportIntervalMs, _cts.Token);
                    }
                    catch (OperationCanceledException) { break; }

                    SendLine(_responses.BuildStatusReport());
                }
            }
            finally
            {
                _autoReportTask = null;
            }
        });
    }

    #endregion

    #region I/O

    private void SendLine(string line)
    {
        if (_disposed) return;

        try
        {
            byte[] data = Encoding.ASCII.GetBytes(line + "\r\n");
            lock (_writeLock)
            {
                if (!_disposed)
                    _stream.Write(data, 0, data.Length);
            }
        }
        catch (IOException) { Dispose(); }
        catch (ObjectDisposedException) { }
    }

    #endregion

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _cts.Cancel();
        Interlocked.Exchange(ref _toolChangeRelease, null)?.TrySetCanceled();
        _planner.Dispose();
        _stream.Dispose();
        _client.Dispose();
        _cts.Dispose();
        _lineReady.Dispose();
    }
}
