/*
 * MillingSafetyGate.cs - part of ioSender Core library
 *
 * The reasons the milling console refuses to move.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// Which safety check a refusal came from.
/// </summary>
/// <remarks>
/// The gate is what the console names in its sentence ("아직 원점을 잡지 않았습니다"), so each value
/// corresponds to one thing the operator can go and fix. <see cref="Job"/> is the catch-all for a job that
/// is not internally consistent — no operations, a depth through the stock, a tool that does not fit.
/// </remarks>
public enum MillingSafetyGate
{
    /// <summary>The job itself is incomplete or inconsistent.</summary>
    Job,

    /// <summary>X0, Y0 or Z0 is missing.</summary>
    Origin,

    /// <summary>A move would leave the machine's travel.</summary>
    Envelope,

    /// <summary>The tool starts below the stock's top.</summary>
    ToolHeight,

    /// <summary>The work zero is outside the machine's travel.</summary>
    ZeroPlausible,

    /// <summary>The job has not been air run yet.</summary>
    AirRun,

    /// <summary>The spindle is not in the state the job needs.</summary>
    Spindle,

    /// <summary>The mounted tool is not the one the job starts with.</summary>
    ToolChange,
}
