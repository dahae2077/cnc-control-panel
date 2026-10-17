/*
 * LatheStepType.cs - part of ioSender Core library
 *
 * What one entry of a lathe sequence asks the machine to do.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// The kinds of step a lathe sequence is made of — the moves and the cuts an operator would make with
/// the handwheels, listed in the order they are made.
/// </summary>
/// <remarks>
/// <para>
/// The set is the wizard's operations plus what an operator does between them: a positioning move
/// (rapid or at the feed), the spindle, a pause for a chuck to spin down, and a note to themselves.
/// A sequence of these is the interactive equivalent of working the machine by hand — each step is
/// one press of a button, and the whole list is the program.
/// </para>
/// <para>
/// The machining steps carry the same meaning as <see cref="LatheOperation"/> — a facing step faces,
/// a turning step turns. Which is which lives in <see cref="LatheStep.Operation"/>, so nothing else
/// has to keep a second table of the two in step.
/// </para>
/// </remarks>
public enum LatheStepType
{
    // ── Moves ───────────────────────────────────────────

    /// <summary>Move at the rapid rate to the given X and Z: getting the tool into place.</summary>
    Rapid,

    /// <summary>Move at the cutting feed to the given X and Z: a cut taken as a positioning move.</summary>
    Feed,

    // ── The cuts ────────────────────────────────────────

    /// <summary>Face the end flat — <see cref="LatheOperation.Facing"/>.</summary>
    Facing,

    /// <summary>Turn the outside down to size over a length — <see cref="LatheOperation.Turning"/>.</summary>
    Turning,

    /// <summary>Turn a diameter and face the shoulder that is left — <see cref="LatheOperation.Profiling"/>.</summary>
    Profiling,

    /// <summary>Plunge a groove, or part the work off — <see cref="LatheOperation.Grooving"/>.</summary>
    Grooving,

    /// <summary>Open a bore — <see cref="LatheOperation.Boring"/>.</summary>
    Boring,

    /// <summary>Cut an external thread — <see cref="LatheOperation.Threading"/>.</summary>
    Threading,

    // ── Between the cuts ────────────────────────────────

    /// <summary>
    /// Change to another tool: <c>T… M6</c>, with its length offset applied. The steps after it cut
    /// with that tool, which is what lets one job rough, finish and thread without the operator
    /// stopping to set the machine up by hand.
    /// </summary>
    ToolChange,

    /// <summary>Start the spindle, at the sequence's speed or the step's own.</summary>
    SpindleOn,

    /// <summary>Stop the spindle.</summary>
    SpindleOff,

    /// <summary>Wait where the tool is, for the given seconds.</summary>
    Dwell,

    /// <summary>A note in the operator's own words: written into the program as a comment.</summary>
    Comment,
}
