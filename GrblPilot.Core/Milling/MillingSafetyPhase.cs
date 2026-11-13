/*
 * MillingSafetyPhase.cs - part of ioSender Core library
 *
 * Which half of the workflow the safety checks are being run for.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// The phase a safety check is for.
/// </summary>
/// <remarks>
/// The air run is the one time the machine may move with the spindle off and the work untouched; the cut
/// is the one time it may not. The same job therefore passes different checks, which is why the phase is
/// an argument rather than a flag on the job.
/// </remarks>
public enum MillingSafetyPhase
{
    /// <summary>The program is about to be run above the stock, without cutting.</summary>
    AirRun,

    /// <summary>The program is about to cut.</summary>
    Cut,
}
