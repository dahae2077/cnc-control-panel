using System.Globalization;
using System.Text.RegularExpressions;

namespace GrblPilot.Simulator;

/// <summary>
/// Parses a single GCode line and executes it against the virtual machine.
/// </summary>
/// <remarks>
/// 모션은 직접 실행하지 않고 <see cref="MovePlanner"/> 에 넘긴다: 실제 컨트롤러처럼 줄은
/// planner 버퍼에 들어가고(그때 `ok`), 실행은 백그라운드에서 시간에 따라 진행된다
/// (`agent/specs/grbl-protocol.md` §6.2, §6.3).
/// </remarks>
public class GCodeInterpreter
{
    private readonly VirtualMachine _machine;
    private readonly MovePlanner _planner;

    // Regex to extract letter-number pairs: G1 X10 Y20 F100
    private static readonly Regex WordRegex = new(
        @"([A-Za-z])([+-]?\d*\.?\d+)", RegexOptions.Compiled);

    /// <summary>The <c>G38.x</c> family: a probe move, which stops on the probe signal.</summary>
    private static readonly Regex ProbeRegex = new(
        @"G\s*38\s*\.\s*([0-9]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public GCodeInterpreter(VirtualMachine machine, MovePlanner planner)
    {
        _machine = machine;
        _planner = planner;
    }

    /// <summary>
    /// Execute a single GCode line. Returns (response, delayMs).
    /// The caller should send "ok" after the delay.
    /// </summary>
    public async Task<(string response, double delayMs)> ExecuteLineAsync(
        string line, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(line))
            return ("ok", 0);

        line = line.Trim();

        // Strip comments
        int commentIdx = line.IndexOfAny(new[] { ';', '(' });
        if (commentIdx >= 0)
            line = line[..commentIdx].Trim();

        if (line.Length == 0)
            return ("ok", 0);

        // Parse words
        var words = ParseWords(line);
        if (words.Count == 0)
            return ("ok", 0);

        // Check for system commands (handled by GrblSession)
        if (line.StartsWith('$'))
            return ("ok", 0);

        // Track motion words
        double? targetX = null, targetY = null, targetZ = null;
        double? feedRate = null;
        double? spindleRpm = null;
        double? dwellSeconds = null;
        int? toolIndex = null;

        bool hasMotion = false;
        bool isRapid = false;
        bool isG92 = false;
        bool isG10 = false;
        bool isG43 = false;
        bool isG49 = false;
        double? g10L = null;
        int? g10P = null;

        // G43: the tool whose table entry applies. Its absence is what makes the block's own Z word
        // the offset (the G43.1 form).
        int? toolLengthTool = null;

        foreach (var (letter, value) in words)
        {
            switch (char.ToUpperInvariant(letter))
            {
                case 'G':
                    switch ((int)value)
                    {
                        case 0:  // Rapid move
                            hasMotion = true;
                            isRapid = true;
                            _machine.IsLastMotionG1 = false;
                            break;
                        case 1:  // Linear move
                            hasMotion = true;
                            _machine.IsLastMotionG1 = true;
                            break;
                        case 2:  // CW Arc (simplified — treat as linear)
                        case 3:  // CCW Arc (simplified)
                            hasMotion = true;
                            break;
                        case 4:  // Dwell
                            dwellSeconds = 0; // will be overridden by P
                            break;
                        case 17: _machine.Plane = 17; break; // XY plane
                        case 18: _machine.Plane = 18; break; // XZ plane
                        case 19: _machine.Plane = 19; break; // YZ plane
                        case 20: _machine.IsMetric = false; break; // inches
                        case 21: _machine.IsMetric = true; break;  // mm
                        case 28: // Go to home
                        case 30: // Go to home
                            targetX = targetY = targetZ = 0;
                            hasMotion = true;
                            isRapid = true;
                            break;
                        case 43: // G43 — a tool length offset, applied after the words are read
                            isG43 = true;
                            break;
                        case 49: // G49 — take the tool length offset off again
                            isG49 = true;
                            break;
                        case 90: _machine.IsAbsoluteMode = true; break;
                        case 91: _machine.IsAbsoluteMode = false; break;
                        case 10: // G10 — write a work coordinate system's origin (see isG10 below)
                            isG10 = true;
                            break;
                        case 92: // G92 — a coordinate offset, not a move (handled after the words)
                            isG92 = true;
                            break;
                        case 93: break; // Inverse time
                        case 94: break; // Feed per minute
                        case >= 54 and <= 59: // Work coordinate system
                            _machine.ActiveCoordSystem = (int)value - 54 + 1;
                            break;
                    }
                    break;

                case 'M':
                    switch ((int)value)
                    {
                        case 3: _machine.SetSpindleState(cw: true, ccw: false); break;
                        case 4: _machine.SetSpindleState(cw: false, ccw: true); break;
                        case 5: _machine.SetSpindleState(cw: false, ccw: false); break;
                        case 6: // Tool change — manual, waits for the operator (see ToolChangePending)
                            _machine.ToolChangePending = true;
                            _machine.SetState(GrblState.Tool);
                            break;
                        case 7: _machine.MistCoolant = true; break;
                        case 8: _machine.FloodCoolant = true; break;
                        case 9:
                            _machine.MistCoolant = false;
                            _machine.FloodCoolant = false;
                            break;
                        case 30: break; // Program end
                        case 2: break;  // Program end (optional)
                    }
                    break;

                // G92, G10 and G43 all name axes in order to hold a value rather than to go somewhere:
                // those words are an offset, not a destination, so they must not arm a move. Arming one
                // — which is what happened before — drove the machine to the value: zeroing the DRO
                // yanked the axis to X0 instead of leaving an origin behind.
                case 'X':
                    targetX = value;
                    if (!hasMotion && !isG92 && !isG10 && !isG43) hasMotion = _machine.IsAbsoluteMode;
                    break;
                case 'Y':
                    targetY = value;
                    if (!hasMotion && !isG92 && !isG10 && !isG43) hasMotion = _machine.IsAbsoluteMode;
                    break;
                case 'Z':
                    targetZ = value;
                    if (!hasMotion && !isG92 && !isG10 && !isG43) hasMotion = _machine.IsAbsoluteMode;
                    break;
                case 'F':
                    feedRate = value;
                    _machine.FeedRate = value;
                    break;
                case 'S':
                    spindleRpm = value;
                    _machine.SpindleRPM = (int)value;
                    break;
                case 'L':
                    g10L = value; // G10: 2 = absolute offset, 20 = "this position is the origin"
                    break;
                case 'P':
                    // One word, two meanings: G4's dwell in seconds, G10's coordinate system number.
                    if (isG10)
                        g10P = (int)value;
                    else
                        dwellSeconds = value;
                    break;
                case 'T':
                    toolIndex = (int)value;
                    _machine.ToolIndex = (int)value;
                    break;
                // G43: the tool whose table entry holds the length to apply. Without one the block's
                // own Z word is the offset, so a G43.1 line needs no tool number at all.
                case 'H':
                    toolLengthTool = (int)value;
                    break;
            }
        }

        // A pending manual tool change blocks the line: like a real controller, the block is not
        // executed (and not acknowledged) until the operator confirms the change.
        if (_machine.ToolChangePending)
            return (string.Empty, 0);

        // G10 — write a work coordinate system's origin, and the machine does not move. L20 takes the
        // value as the position the machine is standing at ("this spot is X0"), L2 as an absolute
        // offset in machine coordinates; P names the system (0 = the active one, 1..6 = G54..G59).
        // The L20 sum is the one WorkX uses: WorkX = X - WorkOffsetX - G92OffsetX.
        if (isG10)
        {
            // G10 L1: a tool table entry, and the machine does not move. Z is the tool length — the
            // number a program's G43 applies and that a reset leaves behind. The other words a real
            // controller accepts here (X/Y offsets, R radius) are not modelled: nothing in this app
            // writes them, and what a G43 applies is the length.
            if (g10L == 1d)
            {
                int entry = g10P ?? 0;

                if (entry > 0)
                    _machine.ToolLengths[entry] = targetZ.HasValue
                        ? ToMillimetres(targetZ.Value)
                        : (_machine.ToolLengths.TryGetValue(entry, out double held) ? held : 0d);

                return ("ok", 0);
            }

            if (g10L is 2d or 20d)
            {
                int system = g10P ?? 0;
                int index = system == 0 ? _machine.ActiveCoordSystem : system;

                if (index is >= 1 and <= 6)
                {
                    int slot = (index - 1) * 3;

                    if (targetX.HasValue)
                        _machine.WorkOffsets[slot] = g10L == 20d
                            ? _machine.X - _machine.G92OffsetX - targetX.Value
                            : targetX.Value;
                    if (targetY.HasValue)
                        _machine.WorkOffsets[slot + 1] = g10L == 20d
                            ? _machine.Y - _machine.G92OffsetY - targetY.Value
                            : targetY.Value;
                    if (targetZ.HasValue)
                        _machine.WorkOffsets[slot + 2] = g10L == 20d
                            ? _machine.Z - _machine.G92OffsetZ - _machine.ToolLengthOffset - targetZ.Value
                            : targetZ.Value;
                }
            }

            return ("ok", 0);
        }

        // G92 — a coordinate offset, and the machine does not move. The offset is picked so the
        // current position *reads* as the value given; with no words at all the offset is cleared,
        // which is how Grbl takes a G92 back off. The model is
        // WorkX = X - WorkOffsetX - G92OffsetX.
        if (isG92)
        {
            if (targetX.HasValue)
                _machine.G92OffsetX = _machine.X - _machine.WorkOffsetX - targetX.Value;
            if (targetY.HasValue)
                _machine.G92OffsetY = _machine.Y - _machine.WorkOffsetY - targetY.Value;
            if (targetZ.HasValue)
                _machine.G92OffsetZ = _machine.Z - _machine.WorkOffsetZ - targetZ.Value;

            if (!targetX.HasValue && !targetY.HasValue && !targetZ.HasValue)
                _machine.G92OffsetX = _machine.G92OffsetY = _machine.G92OffsetZ = 0d;

            return ("ok", 0);
        }

        // G49 — the tool length offset comes off, and the machine does not move: the tool stays where it
        // is and the work position is re-read in the frame that is left behind.
        if (isG49)
        {
            _machine.ToolLengthOffset = 0d;
            return ("ok", 0);
        }

        // G43 — a tool length offset, and the machine does not move. With an H word the offset is the
        // table's entry for that tool; without one the block's own Z word carries it, which is how
        // G43.1 is written (the word reader reads "G43.1" as G43, so both forms arrive here).
        if (isG43)
        {
            if (targetZ.HasValue)
                _machine.ToolLengthOffset = ToMillimetres(targetZ.Value);
            else
            {
                int tool = toolLengthTool ?? _machine.ToolIndex;

                _machine.ToolLengthOffset =
                    _machine.ToolLengths.TryGetValue(tool, out double length) ? length : 0d;
            }

            return ("ok", 0);
        }

        // Handle G4 dwell
        if (dwellSeconds.HasValue)
        {
            if (!_machine.CanExecuteMotion)
                return ("ok", 0);

            double ms = Math.Min(dwellSeconds.Value * 1000d, 30000d);
            double held = await _planner.AcceptDwellAsync(ms);

            return ("ok", held);
        }

        // Handle motion
        if (hasMotion && (targetX.HasValue || targetY.HasValue || targetZ.HasValue))
        {
            if (!_machine.CanExecuteMotion)
                return ("ok", 0);

            // 좌표 해석의 기준은 기계가 아니라 **planner 의 계획 위치**다: 아직 실행되지 않은
            // 이동들이 큐에 있으므로, 기계 위치를 기준으로 삼으면 뒤따르는 줄들이 모두 같은
            // 지점으로 몰린다.
            (double X, double Y, double Z) planned = _planner.PlannedPosition;

            // A program's words are in the work coordinate system (G54 unless the program says
            // otherwise), so the controller adds the active origin before the move is planned — a
            // G0 X0 is the work zero, not the machine's. An axis the block does not name stays where
            // the program has already planned it: in absolute mode that is its machine coordinate, and
            // in relative mode it is a zero increment.
            (double x, double y, double z) target = _machine.IsAbsoluteMode
                ? (targetX is double x ? x + _machine.WorkOffsetX + _machine.G92OffsetX : planned.X,
                   targetY is double y ? y + _machine.WorkOffsetY + _machine.G92OffsetY : planned.Y,
                   targetZ is double z ? z + _machine.WorkOffsetZ + _machine.G92OffsetZ
                                         + _machine.ToolLengthOffset : planned.Z)
                : (targetX ?? 0, targetY ?? 0, targetZ ?? 0);

            var resolved = _machine.ResolveTargetFrom(planned.X, planned.Y, planned.Z,
                target.x, target.y, target.z);

            double fr = feedRate ?? _machine.FeedRate;
            if (isRapid)
                fr = 0; // rapid uses config rapid rate

            double delay = await _planner.AcceptAsync(resolved.x, resolved.y, resolved.z, fr, isRapid);

            return ("ok", delay);
        }

        return ("ok", 0);
    }

    /// <summary>
    /// Whether the line is a probe move, and what it asks for. A probe is <b>not</b> an ordinary motion
    /// block: the controller stops it the moment the probe signals, so the commanded end point is a
    /// <b>limit</b> rather than a destination (<c>agent/specs/grbl-protocol.md</c> §9.1).
    /// </summary>
    /// <remarks>
    /// The suffix says which way the probe travels and what a failure means: <c>.2</c>/<c>.4</c> travel
    /// until contact is made/lost and <b>alarm</b> if it never happens, <c>.3</c>/<c>.5</c> do the same
    /// but report the failure instead of locking the machine out.
    /// </remarks>
    public static bool TryParseProbe(string line, out ProbeMove probe)
    {
        probe = null!;

        if (string.IsNullOrWhiteSpace(line))
            return false;

        Match match = ProbeRegex.Match(line);

        if (!match.Success)
            return false;

        int suffix = int.TryParse(match.Groups[1].Value, NumberStyles.Integer,
            CultureInfo.InvariantCulture, out int parsed) ? parsed : 0;

        char axis = '\0';
        double? target = null;
        double feed = 0d;
        bool? absoluteDistance = null;
        bool? metric = null;

        foreach (var (letter, word) in ParseWords(line))
        {
            switch (char.ToUpperInvariant(letter))
            {
                case 'X' or 'Y' or 'Z':
                    axis = char.ToUpperInvariant(letter);
                    target = word;
                    break;
                case 'F':
                    feed = Math.Abs(word);
                    break;

                // A probe line carries its modal words like any other block (`G91 G38.2 Z-10` is the
                // usual way a sender asks for a relative probe), so the same block has to set them.
                case 'G' when (int)word is 90:
                    absoluteDistance = true;
                    break;
                case 'G' when (int)word is 91:
                    absoluteDistance = false;
                    break;
                case 'G' when (int)word is 20:
                    metric = false;
                    break;
                case 'G' when (int)word is 21:
                    metric = true;
                    break;
            }
        }

        probe = new ProbeMove(
            Away: suffix is 4 or 5,
            Axis: axis,
            Target: target ?? 0d,
            Feed: feed,
            AlarmOnFailure: suffix is 2 or 4,
            AbsoluteDistance: absoluteDistance,
            Metric: metric);

        return true;
    }

    /// <summary>
    /// Run a probe move to its end and report what happened, the way grbl does: probing is a
    /// <b>synchronous</b> block, so the acknowledgement waits for the move and the position in the probe
    /// report is the one the probe stopped at.
    /// </summary>
    /// <returns>The response lines, in the order the controller sends them.</returns>
    public async Task<IReadOnlyList<string>> ExecuteProbeAsync(ProbeMove probe, CancellationToken ct = default)
    {
        if (!probe.IsValid)
            return [ResponseBuilder.Error(9)];   // G38 with no axis to travel along

        if (!_machine.CanExecuteMotion)
            return [ResponseBuilder.Error(9)];   // locked out: alarm, door, tool change, homing

        // The line's own modal words, before its end point is read: `G91 G38.2 Z-10` is a relative probe
        // of 10 mm, and the machine stays in G91 afterwards — which is why a sender puts G90 back.
        if (probe.Metric is { } metric)
            _machine.IsMetric = metric;
        if (probe.AbsoluteDistance is { } absolute)
            _machine.IsAbsoluteMode = absolute;

        (double X, double Y, double Z) planned = _planner.PlannedPosition;
        double start = AxisOf(planned, probe.Axis);
        double target = probe.Target;

        if (!_machine.IsMetric)
            target *= 25.4d;

        // A probe's end point is a programme coordinate like any other motion's: absolute is the work
        // system's, so the work offset (and a G92) has to come off it before it is a machine position.
        target = _machine.IsAbsoluteMode ? target + WorkOffsetOf(probe.Axis) : start + target;

        if (!_machine.IsProbeConnected)
            return await FailAsync(probe, initial: true, at: start, ct);

        if (Math.Abs(target - start) < 0.000001d)
            return await FailAsync(probe, initial: false, at: start, ct);

        double? surface = _machine.ProbeSurface(probe.Axis);

        // No surface configured: a bench fixture that trips at the end of the move, whichever way it was
        // sent — a probe always succeeds, so the app can be driven without setting a surface up first.
        if (surface is null)
            return await ReportAsync(probe, stoppedAt: target, success: true, ct);

        // The probe reads as touching once the tool has advanced past the surface *toward the work*:
        // that is the travel direction for a touch-off, and its opposite for a release.
        int approach = probe.Away ? -Math.Sign(target - start) : Math.Sign(target - start);

        bool Touching(double position) =>
            approach > 0 ? position >= surface.Value : position <= surface.Value;

        if (probe.Away ? !Touching(start) : Touching(start))
            return await FailAsync(probe, initial: true, at: start, ct);

        if (probe.Away ? !Touching(target) : Touching(target))
            return await ReportAsync(probe, stoppedAt: surface.Value, success: true, ct);

        return await FailAsync(probe, initial: false, at: target, ct);
    }

    /// <summary>The probe signalled: report where it stopped, then acknowledge the line.</summary>
    private async Task<IReadOnlyList<string>> ReportAsync(
        ProbeMove probe, double stoppedAt, bool success, CancellationToken ct)
    {
        await MoveAsync(probe, stoppedAt, ct);

        return [$"[PRB:{Format(WithAxis(probe.Axis, stoppedAt))}:{(success ? 1 : 0)}]",
                ResponseBuilder.Ok];
    }

    /// <summary>
    /// The probe never signalled, or was already tripped before it started. A <c>.2</c>/<c>.4</c> probe
    /// alarms — <c>ALARM:4</c> (fail initial) or <c>ALARM:5</c> (fail contact) — and the machine locks
    /// out; a <c>.3</c>/<c>.5</c> reports the failure and carries on. Either way the move travelled to
    /// its end.
    /// </summary>
    private async Task<IReadOnlyList<string>> FailAsync(
        ProbeMove probe, bool initial, double at, CancellationToken ct)
    {
        if (!initial)
            await MoveAsync(probe, at, ct);

        if (!probe.AlarmOnFailure)
            return [$"[PRB:{Format(WithAxis(probe.Axis, at))}:0]", ResponseBuilder.Ok];

        int alarm = initial ? 4 : 5;
        _machine.SetState(GrblState.Alarm, alarm);

        return [ResponseBuilder.Alarm(alarm)];
    }

    /// <summary>Travel along the probe's axis to <paramref name="coordinate"/>, and wait for it to end.</summary>
    private async Task MoveAsync(ProbeMove probe, double coordinate, CancellationToken ct)
    {
        (double X, double Y, double Z) from = _planner.PlannedPosition;

        (double X, double Y, double Z) to = probe.Axis switch
        {
            'X' => (coordinate, from.Y, from.Z),
            'Y' => (from.X, coordinate, from.Z),
            _ => (from.X, from.Y, coordinate),
        };

        double feed = probe.Feed > 0d ? probe.Feed : _machine.FeedRate;
        double milliseconds = await _planner.AcceptAsync(to.X, to.Y, to.Z, feed, isRapid: false);

        // The probe is synchronous: the line is not answered until the move is over, so wait for it —
        // with room for a slow feed and for a planner buffer that was still full.
        await _planner.WaitUntilIdleAsync(
            TimeSpan.FromMilliseconds(Math.Max(1000d, milliseconds * 2d + 1000d)));
    }

    private static double AxisOf((double X, double Y, double Z) point, char axis) => axis switch
    {
        'X' => point.X,
        'Y' => point.Y,
        _ => point.Z,
    };

    /// <summary>
    /// A programme value as millimetres — the unit the tool table is kept and reported in, whatever
    /// units the programme itself is written in (G20/G21).
    /// </summary>
    private double ToMillimetres(double value) => _machine.IsMetric ? value : value * 25.4d;

    /// <summary>The offset a programme coordinate on <paramref name="axis"/> sits above the machine's own.</summary>
    private double WorkOffsetOf(char axis) => axis switch
    {
        'X' => _machine.WorkOffsetX + _machine.G92OffsetX,
        'Y' => _machine.WorkOffsetY + _machine.G92OffsetY,
        _ => _machine.WorkOffsetZ + _machine.G92OffsetZ + _machine.ToolLengthOffset,
    };

    private (double X, double Y, double Z) WithAxis(char axis, double coordinate)
    {
        (double X, double Y, double Z) point = _planner.PlannedPosition;

        return axis switch
        {
            'X' => (coordinate, point.Y, point.Z),
            'Y' => (point.X, coordinate, point.Z),
            _ => (point.X, point.Y, coordinate),
        };
    }

    private static string Format((double X, double Y, double Z) point) =>
        FormattableString.Invariant($"{point.X:0.000},{point.Y:0.000},{point.Z:0.000}");

    private static List<(char letter, double value)> ParseWords(string line)
    {
        var words = new List<(char, double)>();
        var matches = WordRegex.Matches(line);
        foreach (Match m in matches)
        {
            if (double.TryParse(m.Groups[2].Value, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double val))
            {
                words.Add((m.Groups[1].Value[0], val));
            }
        }
        return words;
    }
}
