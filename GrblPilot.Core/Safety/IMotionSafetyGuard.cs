/*
 * IMotionSafetyGuard.cs - part of ioSender Core library
 *
 * The contract that keeps automated tests from driving a real machine into its own frame: a
 * fixed envelope around the position the test started from, and a refusal for everything else.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Protocol;

namespace GrblPilot.Core.Safety;

/// <summary>
/// Guards motion on a physical machine. While armed, every move must stay inside
/// ±<see cref="MaxTravelMm"/> of the armed origin on X/Y/Z, and raw motion GCode is refused.
/// </summary>
public interface IMotionSafetyGuard
{
    /// <summary>Per-axis travel the guard allows in either direction from the origin, in mm.</summary>
    double MaxTravelMm { get; }

    /// <summary>True once <see cref="Arm"/> has captured the position the tests start from.</summary>
    bool IsArmed { get; }

    /// <summary>The position captured by <see cref="Arm"/>.</summary>
    Point6D? Origin { get; }

    /// <summary>The latest position reported by the controller.</summary>
    Point6D? LastPosition { get; }

    /// <summary>
    /// True once the current position has been taken as the work zero (<see cref="MarkWorkZero"/>).
    /// No jog is allowed before that: a test that starts from an unknown offset can drive the
    /// machine into its own frame on the first rapid.
    /// </summary>
    bool IsWorkZeroSet { get; }

    /// <summary>The work position the run took as zero, or null before it was taken.</summary>
    Point6D? WorkZero { get; }

    /// <summary>Capture the position every later move is measured against. Requires a known position.</summary>
    void Arm(Point6D origin);

    /// <summary>
    /// Record that the controller has taken <paramref name="work"/> as the work zero (a G-code
    /// <c>G10 L20</c> block). From here on jogging is allowed; before it, <see cref="EnsureAllowed"/>
    /// refuses every move.
    /// </summary>
    void MarkWorkZero(Point6D work);

    /// <summary>Stop guarding (the link is closed or the session is over).</summary>
    void Disarm();

    /// <summary>
    /// Record where the machine actually is. Throws when the reported position is already outside
    /// the envelope — an unguarded move happened, and the test must stop rather than continue.
    /// </summary>
    void RecordPosition(Point6D position);

    /// <summary>
    /// Throws <see cref="MotionSafetyException"/> unless the jog is on X/Y/Z, within
    /// <see cref="MaxTravelMm"/> on its own, and leaves the axis inside the armed envelope.
    /// </summary>
    void EnsureAllowed(JogCommand command);

    /// <summary>
    /// Throws unless a raw GCode line may be sent while armed. Motion words (G0/G1/G2/G3/G28/G30/
    /// G38/G53/G90/G91/G10, <c>$J=</c>, <c>$H</c>) are refused so a test cannot bypass the jog guard.
    /// </summary>
    void EnsureSentLineAllowed(string line);
}
