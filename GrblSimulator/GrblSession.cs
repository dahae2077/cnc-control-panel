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
    private readonly MotionEngine _motion;
    private readonly GCodeInterpreter _interpreter;
    private readonly ResponseBuilder _responses;
    private readonly SimulatorConfig _config;
    private readonly CancellationTokenSource _cts = new();
    private readonly byte[] _readBuffer = new byte[256];
    private readonly List<byte> _lineBuffer = new(256);
    private readonly ILogger _logger;

    private Task? _readTask;
    private Task? _autoReportTask;
    private bool _disposed;

    public GrblSession(TcpClient client, SimulatorConfig config, ILogger logger)
    {
        _client = client;
        _stream = client.GetStream();
        _config = config;
        _logger = logger;

        _machine = new VirtualMachine(config);
        _motion = new MotionEngine(_machine, config);
        _interpreter = new GCodeInterpreter(_machine, _motion);
        _responses = new ResponseBuilder(_machine, config);
    }

    /// <summary>Start the read loop and send welcome message.</summary>
    public void Start()
    {
        _logger.Log($"Client connected: {_client.Client.RemoteEndPoint}");

        // Send welcome message (like grblHAL on boot)
        SendLine(_responses.WelcomeMessage);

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

                            await ProcessLineAsync(line, ct);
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

    #region Real-time commands

    private void ProcessRealTimeCommand(byte cmd)
    {
        switch (cmd)
        {
            case GrblCommands.CMD_RESET: // 0x18 — Soft reset
                _logger.Log("  ← RT: RESET (0x18)");
                _motion.CancelMotion();
                _machine.Reset();
                SendLine(_responses.WelcomeMessage);
                break;

            case GrblCommands.CMD_STOP: // 0x19 — Stop
                _logger.Log("  ← RT: STOP (0x19)");
                _motion.CancelMotion();
                _machine.SetState(GrblState.Idle);
                break;

            case GrblCommands.CMD_FEED_HOLD: // 0x82 — Feed hold
                _logger.Log("  ← RT: FEED_HOLD (0x82)");
                if (_machine.State is GrblState.Run or GrblState.Idle)
                {
                    _motion.CancelMotion();
                    _machine.SetState(GrblState.Hold);
                    // Simulate deceleration period then complete hold
                    _ = CompleteHoldAfterDelay();
                }
                break;

            case GrblCommands.CMD_CYCLE_START: // 0x81 — Cycle start
                _logger.Log("  ← RT: CYCLE_START (0x81)");
                if (_machine.State == GrblState.Hold)
                    _machine.SetState(GrblState.Idle);
                break;

            case GrblCommands.CMD_SAFETY_DOOR: // 0x84 — Safety door toggle
                _logger.Log("  ← RT: SAFETY_DOOR");
                if (_machine.State == GrblState.Door)
                {
                    _machine.SetState(GrblState.Idle);
                }
                else if (_machine.State == GrblState.Run)
                {
                    _motion.CancelMotion();
                    _machine.SetState(GrblState.Door);
                }
                else
                {
                    _machine.SetState(GrblState.Door);
                }
                break;

            case GrblCommands.CMD_JOG_CANCEL: // 0x85 — Jog cancel
                _logger.Log("  ← RT: JOG_CANCEL");
                _motion.CancelMotion();
                _machine.SetState(GrblState.Idle);
                break;

            case GrblCommands.CMD_STATUS_REPORT:      // 0x80
            case GrblCommands.CMD_STATUS_REPORT_ALL:  // 0x87
                _logger.Log("  ← RT: STATUS_REPORT");
                SendLine(_responses.BuildStatusReport());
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
                    // Releases the parked M6 line: the controller is idle again.
                    _machine.ToolChangePending = false;
                    _machine.SetState(GrblState.Idle);
                    SendLine("ok");
                    _logger.Log("  → tool change acknowledged");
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
                SendLine(_responses.BuildStatusReport());
                break;
            case '~':
                if (_machine.State == GrblState.Hold)
                    _machine.SetState(GrblState.Idle);
                break;
            case '!':
                if (_machine.State is GrblState.Run or GrblState.Idle)
                {
                    _motion.CancelMotion();
                    _machine.SetState(GrblState.Hold);
                    _ = CompleteHoldAfterDelay();
                }
                break;
        }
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

        // GCode line
        try
        {
            var (response, delayMs) = await _interpreter.ExecuteLineAsync(line, ct);

            // A manual tool change withholds the acknowledgement until the operator confirms it.
            if (_machine.ToolChangePending && string.IsNullOrEmpty(response))
            {
                _logger.Log("  → (manual tool change pending — waiting for tool ack 0xA3)");
                return;
            }

            SendLine(response);
            _logger.Log($"  → {response} (delay: {delayMs:F0}ms)");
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

        // Simulate homing: move to zero with delay
        try
        {
            await _motion.MoveLinearAsync(0, 0, 0, _config.RapidFeedRate, isRapid: true, _cts.Token);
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
                await _motion.MoveLinearAsync(targetX, targetY, targetZ,
                    feedRate, isRapid: false, _cts.Token);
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
        _motion.CancelMotion();
        _stream.Dispose();
        _client.Dispose();
    }
}
