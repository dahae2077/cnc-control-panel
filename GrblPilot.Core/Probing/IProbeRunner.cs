/*
 * IProbeRunner.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Probing;

/// <summary>
/// Runs one probe and reports where it stopped.
/// </summary>
/// <remarks>
/// <para>
/// A probe is a single command, not a program: it goes down the link on its own line and is answered by
/// a <c>[PRB:…]</c> report (or by an alarm), the way the jog and MDI panels send theirs. What the job
/// runner owns is a program of lines, and a probe is not one.
/// </para>
/// <para>
/// The call does not come back until the probe has an answer — the move is over, the controller refused
/// the line, the operator cancelled, or the wait timed out. It never waits for ever: a controller that
/// says nothing at all is not a reason for the panel to stop answering.
/// </para>
/// </remarks>
public interface IProbeRunner
{
    /// <summary>Run <paramref name="request"/> and report how it ended.</summary>
    Task<ProbeResult> RunAsync(ProbeRequest request, CancellationToken ct = default);
}
