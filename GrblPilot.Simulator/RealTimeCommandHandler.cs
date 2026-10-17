/*
 * RealTimeCommandHandler.cs - part of GrblPilot Simulator
 *
 * Real-time and character commands of a GrblHAL session: the bytes that are answered the moment they
 * arrive, without waiting for the line being executed.
 */

namespace GrblPilot.Simulator;

/// <summary>
/// Answers the real-time commands (0x18 reset, 0x82 feed hold, 0x81 cycle start, overrides, toggles …)
/// and the character commands (<c>?</c>, <c>~</c>, <c>!</c>) of a session.
/// </summary>
/// <remarks>
/// These arrive between lines and are not queued with them — a hold or a status report has to be answered
/// while a move is still running (<c>agent/specs/grbl-protocol.md</c> §5, §7). What the handler cannot do
/// by itself it asks the session for: writing a line, releasing a parked tool change, starting the
/// auto-report loop.
///
/// A command byte belongs to exactly one family, so <see cref="Dispatch"/> hands it to the families in
/// turn and the first one that knows it answers.
/// </remarks>
internal sealed class RealTimeCommandHandler
{
    private readonly VirtualMachine _machine;
    private readonly MovePlanner _planner;
    private readonly ResponseBuilder _responses;
    private readonly ILogger _logger;
    private readonly Action<string> _sendLine;
    private readonly Action _cycleStart;
    private readonly Action _abortToolChange;
    private readonly Action _startAutoReporting;
    private readonly CancellationToken _ct;

    internal RealTimeCommandHandler(VirtualMachine machine, MovePlanner planner, ResponseBuilder responses,
                                    ILogger logger, Action<string> sendLine, Action cycleStart,
                                    Action abortToolChange, Action startAutoReporting, CancellationToken ct)
    {
        _machine = machine;
        _planner = planner;
        _responses = responses;
        _logger = logger;
        _sendLine = sendLine;
        _cycleStart = cycleStart;
        _abortToolChange = abortToolChange;
        _startAutoReporting = startAutoReporting;
        _ct = ct;
    }

    /// <summary>Answer one real-time command byte.</summary>
    internal void Dispatch(byte cmd)
    {
        if (HandleMotionAndState(cmd))
            return;

        if (HandleReporting(cmd))
            return;

        if (HandleToggle(cmd))
            return;

        ApplyOverride(cmd);
    }

    /// <summary>Answer one character command: <c>?</c> status, <c>~</c> cycle start, <c>!</c> feed hold.</summary>
    internal void Character(char c)
    {
        switch (c)
        {
            case '?':
                // 4Hz로 오므로 로그를 남기지 않는다(로그가 넘친다).
                SendStatusReport();
                break;
            case '~':
                _logger.Log("  ← CHAR: CYCLE_START '~' (0x7E)");
                _cycleStart();
                break;
            case '!':
                _logger.Log("  ← CHAR: FEED_HOLD '!' (0x21)");
                HandleFeedHold();
                break;
        }
    }

    // ── Command families ────────────────────────────────────────

    /// <summary>Reset, stop, hold, cycle start, safety door and jog cancel — the ones that stop the machine.</summary>
    private bool HandleMotionAndState(byte cmd)
    {
        switch (cmd)
        {
            case GrblCommands.CMD_RESET: // 0x18 — Soft reset
                _logger.Log("  ← RT: RESET (0x18)");
                _planner.Clear();
                _abortToolChange();
                _machine.Reset();
                _sendLine(_responses.WelcomeMessage);
                return true;

            case GrblCommands.CMD_STOP: // 0x19 — Stop
                _logger.Log("  ← RT: STOP (0x19)");
                _planner.Clear();
                _abortToolChange();
                _machine.SetState(GrblState.Idle);
                return true;

            case GrblCommands.CMD_FEED_HOLD: // 0x82 — Feed hold
                _logger.Log("  ← RT: FEED_HOLD (0x82)");
                HandleFeedHold();
                return true;

            case GrblCommands.CMD_CYCLE_START: // 0x81 — Cycle start
                _logger.Log("  ← RT: CYCLE_START (0x81)");
                _cycleStart();
                return true;

            case GrblCommands.CMD_SAFETY_DOOR: // 0x84 — Safety door toggle
                HandleSafetyDoor();
                return true;

            case GrblCommands.CMD_JOG_CANCEL: // 0x85 — Jog cancel
                _logger.Log("  ← RT: JOG_CANCEL");
                _planner.Clear();
                _machine.SetState(GrblState.Idle);
                return true;

            default:
                return false;
        }
    }

    /// <summary>The reports the controller answers on demand.</summary>
    private bool HandleReporting(byte cmd)
    {
        switch (cmd)
        {
            case GrblCommands.CMD_STATUS_REPORT:      // 0x80
            case GrblCommands.CMD_STATUS_REPORT_ALL:  // 0x87
                _logger.Log("  ← RT: STATUS_REPORT");
                SendStatusReport();
                return true;

            case GrblCommands.CMD_GCODE_REPORT: // 0x83
                _logger.Log("  ← RT: GCODE_REPORT");
                _sendLine(_responses.ParserState);
                return true;

            default:
                return false;
        }
    }

    /// <summary>The switches the operator flicks: optional stop, single block, fan, MPG, auto report, probe.</summary>
    private bool HandleToggle(byte cmd)
    {
        switch (cmd)
        {
            case GrblCommands.CMD_OPTIONAL_STOP_TOGGLE: // 0x88
                _machine.IsOptionalStopEnabled = !_machine.IsOptionalStopEnabled;
                _logger.Log($"  ← RT: OPTIONAL_STOP (now {_machine.IsOptionalStopEnabled})");
                return true;

            case GrblCommands.CMD_SINGLE_BLOCK_TOGGLE: // 0x89
                _machine.IsSingleBlockEnabled = !_machine.IsSingleBlockEnabled;
                _logger.Log($"  ← RT: SINGLE_BLOCK (now {_machine.IsSingleBlockEnabled})");
                return true;

            case GrblCommands.CMD_OVERRIDE_FAN0_TOGGLE: // 0x8A
                _machine.FanEnabled = !_machine.FanEnabled;
                _logger.Log($"  ← RT: FAN_TOGGLE (now {_machine.FanEnabled})");
                return true;

            case GrblCommands.CMD_MPG_MODE_TOGGLE: // 0x8B
                _machine.IsMpgModeEnabled = !_machine.IsMpgModeEnabled;
                _logger.Log($"  ← RT: MPG_MODE (now {_machine.IsMpgModeEnabled})");
                return true;

            case GrblCommands.CMD_AUTO_REPORTING_TOGGLE: // 0x8C
                _machine.AutoReportingEnabled = !_machine.AutoReportingEnabled;
                _logger.Log($"  ← RT: AUTO_REPORTING (now {_machine.AutoReportingEnabled})");
                if (_machine.AutoReportingEnabled)
                    _startAutoReporting();
                return true;

            case GrblCommands.CMD_PID_REPORT: // 0xA2
                _logger.Log("  ← RT: PID_REPORT (not implemented)");
                return true;

            case GrblCommands.CMD_TOOL_ACK: // 0xA3
                HandleToolAck();
                return true;

            case GrblCommands.CMD_PROBE_CONNECTED_TOGGLE: // 0xA4
                _machine.IsProbeConnected = !_machine.IsProbeConnected;
                _logger.Log($"  ← RT: PROBE_TOGGLE (now {_machine.IsProbeConnected})");
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// The override rates, and the end of the line: a byte that belongs to no family is reported as
    /// unknown rather than dropped silently.
    /// </summary>
    private void ApplyOverride(byte cmd)
    {
        switch (cmd)
        {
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

    // ── Commands with more to them than a toggle ────────────────

    /// <summary>Security door: opening it while a move runs parks the machine, closing it lets it idle.</summary>
    private void HandleSafetyDoor()
    {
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
    }

    /// <summary>
    /// Tool ack (0xA3): it only hands the acknowledgement to the auxiliary input buffer — the parked
    /// <c>ok</c> is released by a cycle start, not by this (§8).
    /// </summary>
    private void HandleToolAck()
    {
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
    }

    /// <summary>상태 보고: `Bf:` 가 실제 planner 여유를 보고하도록 맞춰 보낸다(§5.2).</summary>
    private void SendStatusReport()
    {
        _machine.PlanBufferAvailable = _planner.FreeBlocks;
        _sendLine(_responses.BuildStatusReport());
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

    /// <summary>Simulate Hold deceleration: after a short delay, mark hold complete.</summary>
    private async Task CompleteHoldAfterDelay()
    {
        try
        {
            await Task.Delay(200, _ct); // Simulate deceleration time
        }
        catch (OperationCanceledException) { return; }
        _machine.CompleteHold();
    }
}
