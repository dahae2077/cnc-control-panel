/*
 * MillingConsoleMenu.cs - part of ioSender UI library
 *
 * The console's question and the big words under it, as a function of where the conversation is.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Milling;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// What is asked at each prompt, and which answers are on offer there.
/// </summary>
/// <remarks>
/// Kept out of the ViewModel because it is a pure question of state: given the prompt and what has been
/// answered, the words are decided and nothing is sent. That is also what keeps a wrong answer
/// impossible — <see cref="MillingConsoleViewModel.AnswerAsync"/> only takes a key this list offered.
/// </remarks>
internal static class MillingConsoleMenu
{
    /// <summary>The question pending at a prompt, in the operator's words.</summary>
    /// <param name="prompt">Where the conversation is.</param>
    /// <param name="workflow">What has been answered so far.</param>
    /// <param name="airRunDone">Whether the job has already been traced above the stock.</param>
    /// <param name="airRunHeight">Clearance the air run is made at, in millimetres.</param>
    /// <param name="readBack">The recommendation as the narrator said it, for ⑤.</param>
    public static string Question(MillingPrompt prompt, MillingWorkflow workflow, bool airRunDone,
                                  double airRunHeight, string readBack) => prompt switch
    {
        MillingPrompt.Stock => MillingConsoleSpeech.StockQuestion,
        MillingPrompt.Tool => MillingConsoleSpeech.ToolQuestion,
        MillingPrompt.Origin => MillingConsoleSpeech.OriginQuestion,
        MillingPrompt.OriginZ => MillingConsoleSpeech.OriginZQuestion,
        MillingPrompt.Shape => MillingConsoleSpeech.ShapeQuestion,
        MillingPrompt.ShapeReview => MillingConsoleSpeech.ShapeReadBack(workflow.Shape!.Value, workflow.Parameters!),
        MillingPrompt.Material => MillingConsoleSpeech.MaterialQuestion,
        MillingPrompt.Advice => readBack,
        MillingPrompt.AirRun => airRunDone
            ? MillingConsoleSpeech.AirRunSkipQuestion(airRunHeight)
            : MillingConsoleSpeech.AirRunQuestion(airRunHeight),
        MillingPrompt.CutConfirm => MillingConsoleSpeech.CutQuestion,
        MillingPrompt.Finish => MillingConsoleSpeech.FinishQuestion,
        _ => MillingConsoleSpeech.DoneWord,
    };

    /// <summary>The answers on offer at a prompt, the recommended one first.</summary>
    /// <param name="prompt">Where the conversation is.</param>
    /// <param name="workflow">What has been answered so far.</param>
    /// <param name="library">The cutters and materials the console offers.</param>
    /// <param name="airRunDone">Whether the job has already been traced above the stock.</param>
    /// <param name="spindleConfirmed">Whether the operator has said the spindle is running.</param>
    public static IReadOnlyList<MillingChoice> Choices(MillingPrompt prompt, MillingWorkflow workflow,
                                                      IMillingLibrary library, bool airRunDone,
                                                      bool spindleConfirmed) => prompt switch
    {
        MillingPrompt.Stock =>
        [
            new("stock:recommended", MillingConsoleSpeech.StockRecommended),
            new("stock:last", MillingConsoleSpeech.StockLast),
            new("stock:custom", MillingConsoleSpeech.StockCustom),
        ],

        MillingPrompt.Tool => library.Tools
            .Select((tool, index) => new MillingChoice(
                $"tool:{tool.Kind}:{MillingConsoleSpeech.N(tool.Diameter)}",
                MillingConsoleSpeech.ToolName(tool, index == 0)))
            .ToList(),

        MillingPrompt.Origin =>
        [
            new("origin:xy", MillingConsoleSpeech.OriginXy),
            new("jog:10", MillingConsoleSpeech.JogCoarse),
            new("jog:1", MillingConsoleSpeech.JogFine),
        ],

        MillingPrompt.OriginZ =>
        [
            new("origin:z", MillingConsoleSpeech.OriginZ),
            new("jog:10", MillingConsoleSpeech.JogCoarse),
            new("jog:1", MillingConsoleSpeech.JogFine),
        ],

        MillingPrompt.Shape =>
        [
            new("shape:Face", MillingConsoleSpeech.ShapeName(MillingOperation.Face)),
            new("shape:RectangularPocket", MillingConsoleSpeech.ShapeName(MillingOperation.RectangularPocket)),
            new("shape:CircularPocket", MillingConsoleSpeech.ShapeName(MillingOperation.CircularPocket)),
            new("shape:Slot", MillingConsoleSpeech.ShapeName(MillingOperation.Slot)),
            new("shape:Contour", MillingConsoleSpeech.ShapeName(MillingOperation.Contour)),
            new("shape:Drill", MillingConsoleSpeech.ShapeName(MillingOperation.Drill)),
        ],

        MillingPrompt.ShapeReview =>
        [
            new("shape:yes", MillingConsoleSpeech.Yes),
            new("shape:edit", MillingConsoleSpeech.Edit),
        ],

        MillingPrompt.Material => library.Presets
            .Select(preset => new MillingChoice(
                $"material:{preset.Material}",
                MillingConsoleSpeech.MaterialName(preset.Material)))
            .ToList(),

        MillingPrompt.Advice =>
        [
            new("advice:apply", MillingConsoleSpeech.Apply),
            new("advice:slower", MillingConsoleSpeech.Slower),
            new("advice:custom", MillingConsoleSpeech.Custom),
        ],

        MillingPrompt.AirRun => airRunDone
            ?
            [
                new("air-run:start", MillingConsoleSpeech.AirRunStart),
                new("air-run:skip", MillingConsoleSpeech.AirRunSkip),
            ]
            : [new("air-run:start", MillingConsoleSpeech.AirRunStart)],

        MillingPrompt.CutConfirm => CutChoices(workflow, spindleConfirmed),

        MillingPrompt.Finish =>
        [
            new("finish:more", MillingConsoleSpeech.More),
            new("finish:again", MillingConsoleSpeech.Again),
            new("finish:done", MillingConsoleSpeech.Done),
        ],

        _ => [],
    };

    /// <summary>The start, and the spindle confirmation a manual spindle needs before it can be taken.</summary>
    private static IReadOnlyList<MillingChoice> CutChoices(MillingWorkflow workflow, bool spindleConfirmed)
    {
        var choices = new List<MillingChoice> { new("cut:start", MillingConsoleSpeech.CutStart) };

        if (workflow.SpindleControl == MillingSpindleControl.Manual && !spindleConfirmed)
            choices.Add(new MillingChoice("spindle:on", MillingConsoleSpeech.SpindleOn));

        choices.Add(new MillingChoice("cut:cancel", MillingConsoleSpeech.Cancel));
        return choices;
    }

    /// <summary>The answers a run in flight offers: hold it, carry on, or stop it.</summary>
    /// <param name="state">What the machine is doing.</param>
    public static IReadOnlyList<MillingChoice> RunChoices(MillingConsoleState state) => state switch
    {
        MillingConsoleState.AirRun => [new("cut:stop", MillingConsoleSpeech.Stop)],
        MillingConsoleState.Cutting =>
        [
            new("cut:pause", MillingConsoleSpeech.Pause),
            new("cut:stop", MillingConsoleSpeech.Stop),
        ],
        MillingConsoleState.Paused =>
        [
            new("cut:resume", MillingConsoleSpeech.Resume),
            new("cut:stop", MillingConsoleSpeech.Stop),
        ],
        _ => [],
    };
}
