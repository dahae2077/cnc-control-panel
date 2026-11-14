/*
 * MillingJobEntry.cs - part of ioSender UI library
 *
 * One row of the milling screen's operation list: which operation it is, what cuts it, how deep, and
 * the buttons that reorder, retune and reopen it.
 *
 * v0.03 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// One operation the job has been told to cut, as the list beside the job's picture shows it.
/// </summary>
/// <remarks>
/// The row carries its own place in the cutting order because that is what its buttons send back: the
/// list is rebuilt whole on every change, so an index kept aside would go stale the moment an operation
/// above it is taken out. The identifiers travel with the row for the same reason — a scenario presses
/// the row it means, and the row it means is the one at that place now.
/// </remarks>
public sealed record MillingJobEntry
{
    /// <summary>The row's place in the cutting order, from zero.</summary>
    public required int Index { get; init; }

    /// <summary>The number the operator counts the row by, from one.</summary>
    public int Number => Index + 1;

    /// <summary>What the operation is, with the cutter and the depth in one line.</summary>
    public required string Text { get; init; }

    /// <summary>Whether this is the row the drawing is holding for a change — it says so on the row.</summary>
    public bool IsEditing { get; init; }

    /// <summary>Whether this row's numbers are open for an edit in place.</summary>
    public bool IsInlineEditing { get; init; }

    /// <summary>Whether there is a row above this one to swap with.</summary>
    public bool CanMoveUp { get; init; }

    /// <summary>Whether there is a row below this one to swap with.</summary>
    public bool CanMoveDown { get; init; }

    /// <summary>The button that puts the operation back on the drawing, for a change of pattern or size.</summary>
    public string OpenId => $"milling.job.open.{Index}";

    /// <summary>The button that opens the row's own numbers for an edit in place.</summary>
    public string InlineId => $"milling.job.inline.{Index}";

    /// <summary>The button that moves the row one place earlier in the cutting order.</summary>
    public string UpId => $"milling.job.up.{Index}";

    /// <summary>The button that moves the row one place later in the cutting order.</summary>
    public string DownId => $"milling.job.down.{Index}";

    /// <summary>The remove button's automation id, so a scenario presses the row it means.</summary>
    public string RemoveId => $"milling.job.remove.{Index}";

    /// <summary>The depth box of the row's own edit.</summary>
    public string InlineDepthId => $"milling.job.inlineDepth.{Index}";

    /// <summary>The step-down box of the row's own edit.</summary>
    public string InlineStepDownId => $"milling.job.inlineStepDown.{Index}";

    /// <summary>The feed box of the row's own edit.</summary>
    public string InlineFeedId => $"milling.job.inlineFeed.{Index}";

    /// <summary>The button that takes the row's edited numbers into the job.</summary>
    public string InlineApplyId => $"milling.job.inlineApply.{Index}";

    /// <summary>The button that throws the row's edited numbers away.</summary>
    public string InlineCancelId => $"milling.job.inlineCancel.{Index}";
}
