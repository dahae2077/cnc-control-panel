using System.Net.Sockets;
using System.Text;

namespace GrblSimulator;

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
    private readonly SimulatorConfig _config;
    private readonly CancellationTokenSource _cts = new();
    private readonly byte[] _readBuffer = new byte[256];
    private readonly List<byte> _lineBuffer = new(256);
    private readonly ILogger _logger;

    /// <summary>
    /// 줄 실행 대기열. **읽기 루프는 여기에 넣기만 한다** — 실행(모션)이 읽기 루프를 막으면
    /// 실시간 명령이 모션 뒤에 줄을 서게 된다(`docs/grbl-protocol.md` §6.3).
    /// </summary>
    private readonly Queue<string> _pendingLines = new();
    private readonly SemaphoreSlim _lineReady = new(0);
    private readonly object _lineGate = new();

    /// <summary>`M6` 줄의 `ok` 를 보류하고 있는 동안 켜진다. 사이클 시작이 풀어 준다(§8).</summary>
    private TaskCompletionSource<bool>? _toolChangeRelease;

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
        _responses = new ResponseBuilder(_machine, config);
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
                        ProcessRealTimeCommand(b);
                        continue;
                    }

                    // Character commands: !, ~, ?
                    if (b is (byte)'!' or (byte)'~' or (byte)'?')
                    {
                        ProcessCharacterCommand((char)b);
                        continue;
                    }

                    // Line data: buffer until \n
                    if (b == '\n')
                    {
                        if (_lineBuffer.Count > 0)
                        {
                            // Remove trailing \r if present
                            if (_lineBuffer[^1] == '\r')
                                _lineBuffer.RemoveAt(_lineBuffer.Count - 1);

                            string line = Encoding.ASCII.GetString(_lineBuffer.ToArray());
                            _lineBuffer.Clear();

                            // 실행이 아니라 **대기열에 넣는다**: 모션이 읽기 루프를 막으면
                            // 그 동안 실시간 명령이 처리되지 않는다(§6.3).
                            lock (_lineGate)
                                _pendingLines.Enqueue(line);

                            _lineReady.Release();
                        }
                    }
                    else
                    {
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

    #region Real-time commands

    private void ProcessRealTimeCommand(byte cmd)
    {
        switch (cmd)
        {
            case GrblCommands.CMD_RESET: // 0x18 — Soft reset
                _logger.Log("  ← RT: RESET (0x18)");
                _planner.Clear();
                AbortToolChange();
                _machine.Reset();
                SendLine(_responses.WelcomeMessage);
                break;

            case GrblCommands.CMD_STOP: // 0x19 — Stop
                _logger.Log("  ← RT: STOP (0x19)");
                _planner.Clear();
                AbortToolChange();
                _machine.SetState(GrblState.Idle);
                break;

            case GrblCommands.CMD_FEED_HOLD: // 0x82 — Feed hold
                _logger.Log("  ← RT: FEED_HOLD (0x82)");
                HandleFeedHold();
                break;

            case GrblCommands.CMD_CYCLE_START: // 0x81 — Cycle start
                _logger.Log("  ← RT: CYCLE_START (0x81)");
                HandleCycleStart();
                break;

            case GrblCommands.CMD_SAFETY_DOOR: // 0x84 — Safety door toggle
                _logger.Log("  ← RT: SAFETY_DOOR");
                if (_machine.State == GrblState.Door)
                {
                    _machine.SetState(GrblState.Idle);
                }
                else if (_machine.State == GrblState.Run)
                {
                    _planner.Hold();
                    _machine.SetState(GrblState.Door);
                }
                else
                {
                    _machine.SetState(GrblState.Door);
                }
                break;

            case GrblCommands.CMD_JOG_CANCEL: // 0x85 — Jog cancel
                _logger.Log("  ← RT: JOG_CANCEL");
                _planner.Clear();
                _machine.SetState(GrblState.Idle);
                break;

            case GrblCommands.CMD_STATUS_REPORT:      // 0x80
            case GrblCommands.CMD_STATUS_REPORT_ALL:  // 0x87
                _logger.Log("  ← RT: STATUS_REPORT");
                SendStatusReport();
                break;

            case GrblCommands.CMD_GCODE_REPORT: // 0x83
                _logger.Log("  ← RT: GCODE_REPORT");
                SendLine(_responses.ParserState);
                break;

            case GrblCommands.CMD_OPTIONAL_STOP_TOGGLE: // 0x88
                _machine.IsOptionalStopEnabled = !_machine.IsOptionalStopEnabled;
                _logger.Log($"  ← RT: OPTIONAL_STOP (now {_machine.IsOptionalStopEnabled})");
                break;

            case GrblCommands.CMD_SINGLE_BLOCK_TOGGLE: // 0x89
                _machine.IsSingleBlockEnabled = !_machine.IsSingleBlockEnabled;
                _logger.Log($"  ← RT: SINGLE_BLOCK (now {_machine.IsSingleBlockEnabled})");
                break;

            case GrblCommands.CMD_OVERRIDE_FAN0_TOGGLE: // 0x8A
                _machine.FanEnabled = !_machine.FanEnabled;
                _logger.Log($"  ← RT: FAN_TOGGLE (now {_machine.FanEnabled})");
                break;

            case GrblCommands.CMD_MPG_MODE_TOGGLE: // 0x8B
                _machine.IsMpgModeEnabled = !_machine.IsMpgModeEnabled;
                _logger.Log($"  ← RT: MPG_MODE (now {_machine.IsMpgModeEnabled})");
                break;

            case GrblCommands.CMD_AUTO_REPORTING_TOGGLE: // 0x8C
                _machine.AutoReportingEnabled = !_machine.AutoReportingEnabled;
                _logger.Log($"  ← RT: AUTO_REPORTING (now {_machine.AutoReportingEnabled})");
                if (_machine.AutoReportingEnabled)
                    StartAutoReporting();
                break;

            case GrblCommands.CMD_PID_REPORT: // 0xA2
                _logger.Log("  ← RT: PID_REPORT (not implemented)");
                break;

            case GrblCommands.CMD_TOOL_ACK: // 0xA3
                _logger.Log("  ← RT: TOOL_ACK");
                if (_machine.ToolChangePending)
                {
                    // §8: ack 는 보조 입력 버퍼로 넘길 뿐이다. 보류된 `ok` 는 **사이클 시작**이
                    // 풀어 준다(HandleCycleStart 가 _toolChangeRelease 를 깨운다).
                    _logger.Log("  → tool change acknowledged (waiting for cycle start)");
                }
                else if (_machine.State == GrblState.Tool)
                {
                    _machine.SetState(GrblState.Idle);
                    _logger.Log("  → tool ack with no pending change");
                }
                else
                {
                    _logger.Log($"  → tool ack ignored (state {_machine.State})");
                }
                break;

            case GrblCommands.CMD_PROBE_CONNECTED_TOGGLE: // 0xA4
                _machine.IsProbeConnected = !_machine.IsProbeConnected;
                _logger.Log($"  ← RT: PROBE_TOGGLE (now {_machine.IsProbeConnected})");
                break;

            // Feed override commands
            case GrblCommands.CMD_OVERRIDE_FEED_RESET:      _machine.FeedOverride = 100; break;
            case GrblCommands.CMD_OVERRIDE_FEED_COARSE_PLUS:  _machine.FeedOverride = Math.Min(200, _machine.FeedOverride + 10); break;
            case GrblCommands.CMD_OVERRIDE_FEED_COARSE_MINUS: _machine.FeedOverride = Math.Max(10, _machine.FeedOverride - 10); break;
            case GrblCommands.CMD_OVERRIDE_FEED_FINE_PLUS:    _machine.FeedOverride = Math.Min(200, _machine.FeedOverride + 1); break;
            case GrblCommands.CMD_OVERRIDE_FEED_FINE_MINUS:   _machine.FeedOverride = Math.Max(10, _machine.FeedOverride - 1); break;
            // Rapid override commands
            case GrblCommands.CMD_OVERRIDE_RAPID_RESET:     _machine.RapidOverride = 100; break;
            case GrblCommands.CMD_OVERRIDE_RAPID_MEDIUM:    _machine.RapidOverride = 50; break;
            case GrblCommands.CMD_OVERRIDE_RAPID_LOW:       _machine.RapidOverride = 25; break;
            // Spindle override commands
            case GrblCommands.CMD_OVERRIDE_SPINDLE_RESET:       _machine.SpindleOverride = 100; break;
            case GrblCommands.CMD_OVERRIDE_SPINDLE_COARSE_PLUS:  _machine.SpindleOverride = Math.Min(200, _machine.SpindleOverride + 10); break;
            case GrblCommands.CMD_OVERRIDE_SPINDLE_COARSE_MINUS: _machine.SpindleOverride = Math.Max(10, _machine.SpindleOverride - 10); break;
            case GrblCommands.CMD_OVERRIDE_SPINDLE_FINE_PLUS:    _machine.SpindleOverride = Math.Min(200, _machine.SpindleOverride + 1); break;
            case GrblCommands.CMD_OVERRIDE_SPINDLE_FINE_MINUS:   _machine.SpindleOverride = Math.Max(10, _machine.SpindleOverride - 1); break;
            case GrblCommands.CMD_OVERRIDE_SPINDLE_STOP:         _machine.SpindleOverride = 0; break;
            // Coolant override
            case GrblCommands.CMD_OVERRIDE_COOLANT_FLOOD_TOGGLE: _machine.FloodCoolant = !_machine.FloodCoolant; break;
            case GrblCommands.CMD_OVERRIDE_COOLANT_MIST_TOGGLE:  _machine.MistCoolant = !_machine.MistCoolant; break;

            default:
                _logger.Log($"  ← RT: unknown 0x{cmd:X2}");
                break;
        }
    }

    /// <summary>Simulate Hold deceleration: after a short delay, mark hold complete.</summary>
    private async Task CompleteHoldAfterDelay()
    {
        try
        {
            await Task.Delay(200, _cts.Token); // Simulate deceleration time
        }
        catch (OperationCanceledException) { return; }
        _machine.CompleteHold();
    }

    private void ProcessCharacterCommand(char c)
    {
        switch (c)
        {
            case '?':
                // 4Hz로 오므로 로그를 남기지 않는다(로그가 넘친다).
                SendStatusReport();
                break;
            case '~':
                _logger.Log("  ← CHAR: CYCLE_START '~' (0x7E)");
                HandleCycleStart();
                break;
            case '!':
                _logger.Log("  ← CHAR: FEED_HOLD '!' (0x21)");
                HandleFeedHold();
                break;
        }
    }

    /// <summary>상태 보고: `Bf:` 가 실제 planner 여유를 보고하도록 맞춰 보낸다(§5.2).</summary>
    private void SendStatusReport()
    {
        _machine.PlanBufferAvailable = _planner.FreeBlocks;
        SendLine(_responses.BuildStatusReport());
    }

    /// <summary>피드 홀드: 진행을 그 자리에서 멈춘다(§7.3).</summary>
    private void HandleFeedHold()
    {
        if (_machine.State is not (GrblState.Run or GrblState.Idle or GrblState.Jog))
            return;

        _planner.Hold();
        _machine.SetState(GrblState.Hold);

        // 감속 시간을 흉내낸 뒤 Hold:0 (문서 §5.1).
        _ = CompleteHoldAfterDelay();
    }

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
            ProcessSystemCommand(line);
            return;
        }

        // Program demarcation
        if (line == "%")
        {
            SendLine("ok");
            return;
        }

        // A probe move is run to its end before it is acknowledged, and it answers with the position it
        // stopped at — the acknowledgement waits for the probe (docs/grbl-protocol.md §9.1).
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
            long requestedAt = Environment.TickCount64;
            var (response, delayMs) = await _interpreter.ExecuteLineAsync(line, ct);

            // A manual tool change withholds the acknowledgement: the operator acknowledges with
            // 0xA3, and the program resumes on **cycle start** (docs/grbl-protocol.md §8).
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

    private void ProcessSystemCommand(string cmd)
    {
        string response;

        switch (cmd)
        {
            case "$I":
                response = _responses.InfoLegacy;
                SendLine(response);
                SendLine("ok");
                break;

            case "$I+":
                foreach (var line in _responses.InfoExtended)
                    SendLine(line);
                break;

            case "$$":
                foreach (var line in _responses.GetSettings())
                    SendLine(line);
                break;

            case "$+": // Extended settings (same as $$ for now)
                foreach (var line in _responses.GetSettings())
                    SendLine(line);
                break;

            case "$ES": // Settings metadata
                foreach (var line in _responses.GetSettingsDetails())
                    SendLine(line);
                break;

            case "$EG": // Settings groups
                foreach (var line in ResponseBuilder.GetSettingsGroups())
                    SendLine(line);
                break;

            case "$EA": // Alarm codes
                foreach (var line in ResponseBuilder.GetAlarmCodes())
                    SendLine(line);
                break;

            case "$EE": // Error codes
                foreach (var line in ResponseBuilder.GetErrorCodes())
                    SendLine(line);
                break;

            case "$SPINDLESH": // Spindle definitions
                foreach (var line in ResponseBuilder.GetSpindleDefinitions())
                    SendLine(line);
                break;

            case "$PWD": // Filesystem password
                SendLine("ok");
                break;

            case "$G":
                SendLine(_responses.ParserState);
                SendLine("ok");
                break;

            case "$#":
                foreach (var line in _responses.GetNgcParameters())
                    SendLine(line);
                break;

            case "$N":
                foreach (var line in _responses.StartupLines)
                    SendLine(line);
                break;

            case "$X": // Unlock
                _machine.SetState(GrblState.Idle);
                SendLine("ok");
                break;

            case "$H": // Home
                _ = HomeAsync();
                break;

            case "$C": // Check mode
                if (_machine.State == GrblState.Check)
                    _machine.SetState(GrblState.Idle);
                else
                    _machine.SetState(GrblState.Check);
                SendLine("ok");
                break;

            default:
                // Jog command: $J=G91 <axis><distance> F<rate>
                if (cmd.StartsWith("$J="))
                {
                    _ = ProcessJogCommandAsync(cmd[3..]);
                    return;
                }

                // SD card commands
                if (cmd.StartsWith("$FM")) { SendLine("ok"); return; }   // Mount
                if (cmd.StartsWith("$FR")) { SendLine("ok"); return; }   // Rewind
                if (cmd.StartsWith("$F=")) { SendLine("ok"); return; }  // Run
                if (cmd.StartsWith("$FD=")) { SendLine("ok"); return; }  // Delete
                if (cmd.StartsWith("$F<=")) { SendLine("ok"); return; }  // Dump
                if (cmd == "$F" || cmd == "$F+") // Dir listing
                {
                    SendLine("[SD:/]"); // Root directory
                    SendLine("[FILE:test.nc|SIZE:1024]");
                    SendLine("ok");
                    return;
                }

                // Settings write: $N=value
                if (cmd.Length > 2 && cmd[1] != '$' && cmd.Contains('='))
                {
                    SendLine("ok");
                }
                // Other unknown $ commands
                else
                {
                    SendLine("error:20"); // Unsupported or invalid command
                }
                break;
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
            while (!_cts.IsCancellationRequested && _machine.AutoReportingEnabled)
            {
                try
                {
                    await Task.Delay(_config.AutoReportIntervalMs, _cts.Token);
                }
                catch (OperationCanceledException) { break; }

                SendLine(_responses.BuildStatusReport());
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
            _stream.Write(data, 0, data.Length);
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
        _planner.Dispose();
        _stream.Dispose();
        _client.Dispose();
    }
}
