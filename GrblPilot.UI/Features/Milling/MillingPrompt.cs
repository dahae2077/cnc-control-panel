/*
 * MillingPrompt.cs - part of ioSender UI library
 *
 * The question the console is waiting on — the exact one, inside a step.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The one question the console has pending, and which answer keys it will take.
/// </summary>
/// <remarks>
/// A step can ask more than one thing — ③ asks for X/Y, then Z, then reports the check move — and a step
/// can be over while the machine is still working (<see cref="Cutting"/>). The prompt is the state the
/// answer keys are read against, so an answer meant for one question can never be taken by another.
/// </remarks>
public enum MillingPrompt
{
    /// <summary>① How big is the stock?</summary>
    Stock,

    /// <summary>② Which cutter is in the spindle?</summary>
    Tool,

    /// <summary>③ Put the tool on the corner and press "여기를 X0 Y0로".</summary>
    Origin,

    /// <summary>③ Put the tool on the top face and press "Z0 잡기".</summary>
    OriginZ,

    /// <summary>④ What shall we cut?</summary>
    Shape,

    /// <summary>④ Is that size right?</summary>
    ShapeReview,

    /// <summary>⑤ What material is it?</summary>
    Material,

    /// <summary>⑤ Here are the numbers — take them, slower, or your own.</summary>
    Advice,

    /// <summary>⑥ Trace the job above the stock?</summary>
    AirRun,

    /// <summary>⑦ Safety checks confirmed — start?</summary>
    CutConfirm,

    /// <summary>⑦ The program is in flight.</summary>
    Cutting,

    /// <summary>⑦ The operator held the feed.</summary>
    Paused,

    /// <summary>⑧ Measure it — what next?</summary>
    Finish,

    /// <summary>⑧ The operator is done.</summary>
    Done,
}
