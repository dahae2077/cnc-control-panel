/*
 * MillingRunOutcome.cs - part of ioSender UI library
 *
 * How a run ended: the air run, the cut, or one of them stopping short.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The end of a run, as the console has to hear it to ask the next question.
/// </summary>
/// <remarks>
/// Which phase it was is part of the outcome because the next question differs: a traced job moves on to
/// the cut, a cut moves on to measuring, and a run that stopped short goes back to the question that
/// started it.
/// </remarks>
public enum MillingRunOutcome
{
    /// <summary>The job was traced above the stock, start to finish.</summary>
    AirRunDone,

    /// <summary>The cut ran to the end of its program.</summary>
    CutDone,

    /// <summary>The air run ended early — the controller errored, alarmed or went quiet.</summary>
    AirRunFailed,

    /// <summary>The cut ended early.</summary>
    CutFailed,

    /// <summary>The operator stopped the air run.</summary>
    AirRunStopped,

    /// <summary>The operator stopped the cut.</summary>
    CutStopped,
}
