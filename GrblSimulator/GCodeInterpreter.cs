using System.Globalization;
using System.Text.RegularExpressions;

namespace GrblSimulator;

/// <summary>
/// Parses a single GCode line and executes it against the virtual machine.
/// </summary>
public class GCodeInterpreter
{
    private readonly VirtualMachine _machine;
    private readonly MotionEngine _motion;

    // Regex to extract letter-number pairs: G1 X10 Y20 F100
    private static readonly Regex WordRegex = new(
        @"([A-Za-z])([+-]?\d*\.?\d+)", RegexOptions.Compiled);

    public GCodeInterpreter(VirtualMachine machine, MotionEngine motion)
    {
        _machine = machine;
        _motion = motion;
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
                        case 92: // G92 offsets handled via X/Y/Z words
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

                case 'X':
                    targetX = value;
                    if (!hasMotion) hasMotion = _machine.IsAbsoluteMode;
                    break;
                case 'Y':
                    targetY = value;
                    if (!hasMotion) hasMotion = _machine.IsAbsoluteMode;
                    break;
                case 'Z':
                    targetZ = value;
                    if (!hasMotion) hasMotion = _machine.IsAbsoluteMode;
                    break;
                case 'F':
                    feedRate = value;
                    _machine.FeedRate = value;
                    break;
                case 'S':
                    spindleRpm = value;
                    _machine.SpindleRPM = (int)value;
                    break;
                case 'P':
                    dwellSeconds = value; // seconds for G4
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

        // Handle G4 dwell
        if (dwellSeconds.HasValue)
        {
            if (!_machine.CanExecuteMotion)
                return ("ok", 0);
            _machine.SetState(GrblState.Run);
            await _motion.DwellAsync(dwellSeconds.Value, ct);
            _machine.SetState(GrblState.Idle);
            return ("ok", 0);
        }

        // Handle motion
        if (hasMotion && (targetX.HasValue || targetY.HasValue || targetZ.HasValue))
        {
            if (!_machine.CanExecuteMotion)
                return ("ok", 0);

            var resolved = _machine.ResolveTarget(
                targetX ?? (_machine.IsAbsoluteMode ? _machine.WorkX + _machine.G92OffsetX : _machine.X),
                targetY ?? (_machine.IsAbsoluteMode ? _machine.WorkY + _machine.G92OffsetY : _machine.Y),
                targetZ ?? (_machine.IsAbsoluteMode ? _machine.WorkZ + _machine.G92OffsetZ : _machine.Z));

            double fr = feedRate ?? _machine.FeedRate;
            if (isRapid)
                fr = 0; // rapid uses config rapid rate

            _machine.SetState(GrblState.Run);
            double delay = await _motion.MoveLinearAsync(resolved.x, resolved.y, resolved.z,
                fr, isRapid, ct);
            _machine.SetState(GrblState.Idle);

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
