/*
 * ProbeRequest.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Probing;

/// <summary>
/// One probe the operator asked for: which way, how far at most, and how fast.
/// </summary>
/// <param name="Direction">The axis and the way along it.</param>
/// <param name="Distance">
/// How far to travel, in mm, as a <b>positive</b> length — the direction carries the sign. It is the
/// travel limit, not a destination: a probe that touches first stops there.
/// </param>
/// <param name="FeedRate">Probe feed in mm/min — slow, because the tool is being driven into the work.</param>
/// <param name="Kind">Whether the probe is looking for contact or for the loss of it.</param>
public sealed record ProbeRequest(
    ProbeDirection Direction,
    double Distance,
    double FeedRate,
    ProbeKind Kind = ProbeKind.Toward)
{
    /// <summary>Whether this can be sent at all: a probe with no travel or no feed would sit there.</summary>
    public bool IsValid => Distance > 0d && FeedRate > 0d;
}
