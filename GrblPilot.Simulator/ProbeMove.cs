namespace GrblPilot.Simulator;

/// <summary>
/// A parsed <c>G38.x</c> probe move: the axis it travels along, how far, and how fast.
/// </summary>
/// <remarks>
/// A probe is not an ordinary motion block — the controller stops it the moment the probe signals, so
/// the commanded end point is a <b>limit</b> rather than a destination
/// (<c>agent/specs/grbl-protocol.md</c> §9.1).
/// </remarks>
/// <param name="Away">
/// <c>true</c> for <c>G38.4</c>/<c>G38.5</c> — travel until contact is <b>lost</b> (backing off a
/// surface); <c>false</c> for <c>G38.2</c>/<c>G38.3</c> — travel until contact is <b>made</b>.
/// </param>
/// <param name="Axis">The axis that moves: X, Y or Z.</param>
/// <param name="Target">The commanded end point, in the machine's current units and distance mode.</param>
/// <param name="Feed">Probe feed rate (mm/min); 0 means the machine's last programmed rate.</param>
/// <param name="AlarmOnFailure">
/// <c>true</c> for <c>.2</c>/<c>.4</c> — a probe that never signals is an <c>ALARM:4</c>/<c>ALARM:5</c>
/// and the machine locks out; <c>false</c> for <c>.3</c>/<c>.5</c> — the failure is reported in the
/// probe report and the machine carries on.
/// </param>
/// <param name="AbsoluteDistance">
/// The distance mode the same line set (<c>G90</c>/<c>G91</c>), or <c>null</c> when it set none. The
/// mode is modal, so a probe line carrying one changes the machine and leaves it changed — which is why
/// a sender puts <c>G90</c> back afterwards.
/// </param>
/// <param name="Metric">The units the same line set (<c>G20</c>/<c>G21</c>), or <c>null</c> for none.</param>
public sealed record ProbeMove(
    bool Away,
    char Axis,
    double Target,
    double Feed,
    bool AlarmOnFailure,
    bool? AbsoluteDistance = null,
    bool? Metric = null)
{
    /// <summary>A probe needs an axis to travel along; without one (or with an unknown letter) the line is an error.</summary>
    public bool IsValid => Axis is 'X' or 'Y' or 'Z';
}
