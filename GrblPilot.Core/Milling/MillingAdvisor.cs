/*
 * MillingAdvisor.cs - part of ioSender Core library
 *
 * Turns a material, a cutter and an operation into the numbers the console reads back.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// The wizard's recommendation: a material table row scaled to the cutter actually in the spindle.
/// </summary>
/// <remarks>
/// <para>
/// The table is written for a 6 mm end mill. A smaller cutter turns faster and feeds slower, a larger one
/// the other way round; the scaling is linear in the diameter, which is conservative enough for a first
/// cut and easy for an operator to understand. The spindle speed is scaled the other way — the same
/// surface speed on a smaller diameter is more revolutions — and clamped to the range a small router
/// spindle actually has.
/// </para>
/// <para>
/// The advisor never silently changes a value the operator entered. It returns the advice and the
/// reasons it cannot be used (<see cref="MillingAdvice.Issues"/>); applying it is a separate, explicit
/// act (<see cref="MillingAdvice.ApplyTo"/>).
/// </para>
/// </remarks>
public sealed class MillingAdvisor
{
    /// <summary>The lowest spindle speed the advisor will suggest, in rpm.</summary>
    private const double MinimumRpm = 1000;

    /// <summary>The highest spindle speed the advisor will suggest, in rpm.</summary>
    private const double MaximumRpm = 24000;

    private readonly IMillingLibrary _library;

    /// <summary>Builds the advisor on the tables it reads.</summary>
    /// <param name="library">The material and tool tables — the app registers the shipped one.</param>
    public MillingAdvisor(IMillingLibrary library) =>
        _library = library ?? throw new ArgumentNullException(nameof(library));

    /// <summary>
    /// Works out a starting set of cut numbers for one operation.
    /// </summary>
    /// <param name="operation">The pattern being cut — a drill and a V-bit are advised differently.</param>
    /// <param name="material">The material the operator named.</param>
    /// <param name="tool">The cutter in the spindle.</param>
    /// <param name="parameters">The dimensions and the depth the operator has entered.</param>
    public MillingAdvice Recommend(MillingOperation operation, MillingMaterial material,
                                   MillingTool tool, MillingParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(parameters);

        if (!tool.IsValid)
            throw new ArgumentOutOfRangeException(nameof(tool), tool,
                "A tool needs a positive diameter and flute length.");

        MillingFeedPreset preset = _library.For(material);
        double scale = tool.Diameter / preset.ToolDiameter;

        double spindleRpm = Math.Clamp(Math.Round(preset.SpindleRpm / scale, 0), MinimumRpm, MaximumRpm);
        double feedRate = Math.Max(50, Math.Round(preset.FeedRate * scale, 0));
        double plungeFeedRate = Math.Max(30, Math.Round(preset.PlungeFeedRate * scale, 0));
        double stepDown = Math.Clamp(Math.Round(preset.StepDown * scale, 3), 0.1, tool.Diameter * 0.5);
        double peckDepth = Math.Clamp(Math.Round(tool.Diameter * 0.5, 2), 0.5, 2);

        if (tool.Kind == MillingToolKind.Drill)
        {
            feedRate = Math.Max(30, Math.Round(feedRate * 0.6, 0));
            stepDown = peckDepth;
        }
        else if (tool.Kind == MillingToolKind.VBit)
        {
            feedRate = Math.Max(30, Math.Round(feedRate * 0.7, 0));
            stepDown = Math.Max(0.1, Math.Round(stepDown * 0.5, 3));
        }

        var issues = new List<MillingSafetyIssue>();

        if (parameters.Depth <= 0)
        {
            issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Job,
                MillingSafetyRemedy.ReduceDepth));
        }

        if (parameters.Depth > tool.FluteLength)
        {
            issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Job,
                MillingSafetyRemedy.ReduceDepth, amount: parameters.Depth - tool.FluteLength));
        }

        if (operation == MillingOperation.RectangularPocket
            && (parameters.Width <= tool.Diameter || parameters.Height <= tool.Diameter))
        {
            issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Job,
                MillingSafetyRemedy.ChangeTool));
        }

        if (operation == MillingOperation.CircularPocket && parameters.Diameter <= tool.Diameter)
        {
            issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Job,
                MillingSafetyRemedy.ChangeTool));
        }

        int passes = parameters.Depth > 0
            ? MillingGeometry.Levels(parameters.Depth, stepDown).Count
            : 0;

        return new MillingAdvice
        {
            Tool = tool,
            Preset = preset,
            StepDown = stepDown,
            FeedRate = feedRate,
            PlungeFeedRate = plungeFeedRate,
            SpindleRpm = spindleRpm,
            StepOverPercent = preset.StepOverPercent,
            PeckDepth = peckDepth,
            Passes = passes,
            Issues = issues,
        };
    }
}
