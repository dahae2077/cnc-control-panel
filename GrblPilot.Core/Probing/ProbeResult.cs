/*
 * ProbeResult.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Grbl;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Probing;

/// <summary>
/// What a probe did: how it ended, and — when it ended in contact — where the machine was standing.
/// </summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Position">
/// The probed point, in machine coordinates, as the controller reported it. Zero for every outcome but
/// <see cref="ProbeOutcome.Contact"/> and <see cref="ProbeOutcome.NoContact"/> (which reports where the
/// move ran out).
/// </param>
/// <param name="Detail">
/// What the controller actually said, for the log and for a sentence the operator can read — a
/// <c>error:9</c>, an <c>ALARM:5</c>, or why the wait ended.
/// </param>
public sealed record ProbeResult(ProbeOutcome Outcome, Point6D Position, string? Detail = null)
{
    /// <summary>Whether the probe touched — the only outcome a work offset can be set from.</summary>
    public bool Success => Outcome == ProbeOutcome.Contact;

    /// <summary>
    /// Read a <c>[PRB:…]</c> report. The controller sends the same report for a probe that found nothing
    /// (with <c>:0</c>), so the position is kept either way.
    /// </summary>
    public static ProbeResult FromReport(string report)
    {
        if (!GrblStateParser.ParseProbeStatus(report, out Point6D position, out bool success))
            return new ProbeResult(ProbeOutcome.Aborted, new Point6D(), report);

        return new ProbeResult(success ? ProbeOutcome.Contact : ProbeOutcome.NoContact, position, report);
    }

    /// <summary>
    /// The alarm a failed probe raises: <c>ALARM:4</c> (fail initial) and <c>ALARM:5</c> (fail contact)
    /// are the two the machine answers a probe with. Any other alarm is not this probe's doing — a Hard
    /// Limit, say — so it ends the wait without claiming the probe touched something.
    /// </summary>
    public static ProbeResult FromAlarmCode(int code) => code switch
    {
        4 => new ProbeResult(ProbeOutcome.AlreadyTripped, new Point6D(), $"ALARM:{code}"),
        5 => new ProbeResult(ProbeOutcome.NoContact, new Point6D(), $"ALARM:{code}"),
        _ => new ProbeResult(ProbeOutcome.Aborted, new Point6D(), $"ALARM:{code}"),
    };

    /// <summary>The controller refused the line.</summary>
    public static ProbeResult Rejected(int error) =>
        new(ProbeOutcome.Rejected, new Point6D(), $"error:{error}");

    /// <summary>The probe never finished: it was cancelled, the controller reset, or nothing came back.</summary>
    public static ProbeResult Aborted(string detail) =>
        new(ProbeOutcome.Aborted, new Point6D(), detail);
}
