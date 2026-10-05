using System.Globalization;
using System.Text.RegularExpressions;

namespace GrblSimulator;

/// <summary>
/// Parses a single GCode line and executes it against the virtual machine.
/// </summary>
/// <remarks>
/// 모션은 직접 실행하지 않고 <see cref="MovePlanner"/> 에 넘긴다: 실제 컨트롤러처럼 줄은
/// planner 버퍼에 들어가고(그때 `ok`), 실행은 백그라운드에서 시간에 따라 진행된다
/// (`docs/grbl-protocol.md` §6.2, §6.3).
/// </remarks>
public class GCodeInterpreter
{
    private readonly VirtualMachine _machine;
    private readonly MovePlanner _planner;

    // Regex to extract letter-number pairs: G1 X10 Y20 F100
    private static readonly Regex WordRegex = new(
        @"([A-Za-z])([+-]?\d*\.?\d+)", RegexOptions.Compiled);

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
        double? g10L = null;
        int? g10P = null;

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

                // G92 and G10 both name axes in order to set up a coordinate system: those words are a
                // value to hold the position at, not a destination, so they must not arm a move.
                // Arming one — which is what happened before — drove the machine to the value:
                // zeroing the DRO yanked the axis to X0 instead of leaving an origin behind.
                case 'X':
                    targetX = value;
                    if (!hasMotion && !isG92 && !isG10) hasMotion = _machine.IsAbsoluteMode;
                    break;
                case 'Y':
                    targetY = value;
                    if (!hasMotion && !isG92 && !isG10) hasMotion = _machine.IsAbsoluteMode;
                    break;
                case 'Z':
                    targetZ = value;
                    if (!hasMotion && !isG92 && !isG10) hasMotion = _machine.IsAbsoluteMode;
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
                            ? _machine.Z - _machine.G92OffsetZ - targetZ.Value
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

            var resolved = _machine.ResolveTargetFrom(planned.X, planned.Y, planned.Z,
                targetX ?? (_machine.IsAbsoluteMode ? _machine.WorkX + _machine.G92OffsetX : planned.X),
                targetY ?? (_machine.IsAbsoluteMode ? _machine.WorkY + _machine.G92OffsetY : planned.Y),
                targetZ ?? (_machine.IsAbsoluteMode ? _machine.WorkZ + _machine.G92OffsetZ : planned.Z));

            double fr = feedRate ?? _machine.FeedRate;
            if (isRapid)
                fr = 0; // rapid uses config rapid rate

            double delay = await _planner.AcceptAsync(resolved.x, resolved.y, resolved.z, fr, isRapid);

            return ("ok", delay);
        }

        return ("ok", 0);
    }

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
