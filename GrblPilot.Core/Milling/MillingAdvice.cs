/*
 * MillingAdvice.cs - part of ioSender Core library
 *
 * What the wizard recommends for one operation, and how to put it into the parameters.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// A starting set of cut numbers for one operation, with the reasons it may not be usable.
/// </summary>
/// <remarks>
/// The advice is returned rather than written into <see cref="MillingParameters"/> so the operator can
/// see it first: the console says "한 번에 0.5mm씩 4번, 이송 300 … 이대로 할까요?" and applies it only
/// when the answer is yes. <see cref="ApplyTo"/> is that yes.
/// </remarks>
public sealed record MillingAdvice
{
    /// <summary>The cutter the advice was worked out for.</summary>
    public required MillingTool Tool { get; init; }

    /// <summary>The material row the advice started from.</summary>
    public required MillingFeedPreset Preset { get; init; }

    /// <summary>How much to take off in one depth level, in millimetres.</summary>
    public required double StepDown { get; init; }

    /// <summary>Cutting feed, in millimetres per minute.</summary>
    public required double FeedRate { get; init; }

    /// <summary>Feed used while entering the material, in millimetres per minute.</summary>
    public required double PlungeFeedRate { get; init; }

    /// <summary>Spindle speed the material row suggests, in rpm.</summary>
    public required double SpindleRpm { get; init; }

    /// <summary>Stepover between passes, as a percentage of the tool diameter.</summary>
    public required double StepOverPercent { get; init; }

    /// <summary>How deep one peck goes when drilling, in millimetres.</summary>
    public required double PeckDepth { get; init; }

    /// <summary>How many depth levels the advised step-down would cut.</summary>
    public required int Passes { get; init; }

    /// <summary>What makes the advice unusable, if anything.</summary>
    public IReadOnlyList<MillingSafetyIssue> Issues { get; init; } = [];

    /// <summary>Whether the advice can be applied without changing a blocking value.</summary>
    public bool IsUsable => Issues.All(issue => issue.Severity != MillingSafetySeverity.Blocking);

    /// <summary>
    /// Writes the advice into the parameters — the console's "이대로" button.
    /// </summary>
    /// <param name="parameters">What the operator has entered so far; the depth is kept.</param>
    /// <param name="spindle">
    /// Whether the program may turn the spindle on. Manual (the default) leaves
    /// <see cref="MillingParameters.SpindleRpm"/> at zero, because the operator starts the spindle by
    /// hand and a program that stopped it at the end would be a surprise.
    /// </param>
    public MillingParameters ApplyTo(MillingParameters parameters,
                                     MillingSpindleControl spindle = MillingSpindleControl.Manual)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        return parameters with
        {
            ToolDiameter = Tool.Diameter,
            StepDown = StepDown,
            FeedRate = FeedRate,
            PlungeFeedRate = PlungeFeedRate,
            StepOverPercent = StepOverPercent,
            PeckDepth = PeckDepth,
            SpindleRpm = spindle == MillingSpindleControl.Program ? SpindleRpm : 0,
        };
    }
}
