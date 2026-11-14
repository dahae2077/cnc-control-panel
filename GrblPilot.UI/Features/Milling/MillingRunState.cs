/*
 * MillingRunState.cs - part of ioSender UI library
 *
 * What the milling screen's one run is doing: nothing, tracing the job above the stock, held, or refused.
 *
 * v0.02 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// What the air run is doing.
/// </summary>
/// <remarks>
/// One state for one run: the screen runs the job above the stock and hands the cut to the main screen's
/// cycle start, so there is no second run to tell apart.
/// </remarks>
public enum MillingRunState
{
    /// <summary>Nothing is moving; the operator is setting the job up.</summary>
    Waiting,

    /// <summary>The job's paths are being traced above the stock.</summary>
    AirRun,

    /// <summary>The feed is held where the machine stands.</summary>
    Paused,

    /// <summary>The run was refused or did not finish — the note on screen says why.</summary>
    Error,
}
