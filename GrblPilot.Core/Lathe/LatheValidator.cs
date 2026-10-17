/*
 * LatheValidator.cs - part of ioSender Core library
 *
 * A sequence read against the bar it is cut from and the stroke the machine reports.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <inheritdoc />
/// <remarks>
/// <para>
/// Every step is reduced to the one thing a check cares about: how far it reaches — X as a diameter,
/// Z as a distance into the bar (a negative number, because Z0 is the free end). A step that reaches
/// deeper than the bar sticks out runs into the chuck, and one that reaches further than the slide
/// travels runs out of stroke. Steps that cut nothing (spindle, wait, note) reach nowhere and are
/// passed over.
/// </para>
/// <para>
/// The stroke is used only when the controller has reported one: an unknown stroke is not a warning,
/// because "we have not heard" is not "it will not fit".
/// </para>
/// </remarks>
public sealed class LatheValidator : ILatheValidator
{
    /// <inheritdoc />
    public IReadOnlyList<LatheWarning> Check(LatheSequence sequence, LatheTravel travel)
    {
        ArgumentNullException.ThrowIfNull(sequence);

        var warnings = new List<LatheWarning>();
        LatheParameters settings = sequence.Settings;
        var stock = new LatheStock(settings.StockDiameter, settings.StockLength);

        if (!stock.IsUsable)
            warnings.Add(new LatheWarning { Kind = LatheWarningKind.NoStock });

        if (settings.SpindleMode == SpindleSpeedMode.ConstantSurface && settings.MaxRpm <= 0)
            warnings.Add(new LatheWarning { Kind = LatheWarningKind.NoSpindleCeiling });

        for (int index = 0; index < sequence.Steps.Count; index++)
            CheckStep(sequence.Steps[index], index, settings, stock, travel, warnings);

        return warnings;
    }

    /// <summary>Checks one step's reach, adding what does not fit.</summary>
    private static void CheckStep(LatheStep step, int index, LatheParameters settings, LatheStock stock,
                                  LatheTravel travel, List<LatheWarning> warnings)
    {
        (double? x, double? z) = Reach(step, settings);

        if (x is double diameter && travel.Cross > 0 && diameter > travel.Cross)
            warnings.Add(Outside(LatheWarningKind.StrokeExceeded, index, 'X', diameter, travel.Cross));

        if (z is not double depth)
            return;

        if (stock.IsUsable && depth < stock.BackZ)
            warnings.Add(Outside(LatheWarningKind.ChuckCollision, index, 'Z', depth, stock.BackZ));

        if (travel.Bed > 0 && Math.Abs(depth) > travel.Bed)
            warnings.Add(Outside(LatheWarningKind.StrokeExceeded, index, 'Z', depth, travel.Bed));
    }

    /// <summary>How far a step reaches: X as a diameter, Z as a distance into the bar.</summary>
    private static (double? X, double? Z) Reach(LatheStep step, LatheParameters settings) => step.Type switch
    {
        LatheStepType.Rapid or LatheStepType.Feed => (step.X, step.Z),
        LatheStepType.Facing => (settings.StockDiameter, -step.Depth),
        LatheStepType.Turning => (Math.Max(step.StartDiameter, step.EndDiameter), -step.Length),
        LatheStepType.Profiling => (Math.Max(step.TargetDiameter, settings.StockDiameter), -step.Length),
        LatheStepType.Grooving => (Math.Max(step.TargetDiameter, settings.StockDiameter), -step.Length),
        LatheStepType.Boring => (step.TargetDiameter, -step.Length),
        LatheStepType.Threading => (step.TargetDiameter, -step.Length),
        _ => (null, null),
    };

    /// <summary>A warning about one number being outside another.</summary>
    private static LatheWarning Outside(LatheWarningKind kind, int index, char axis, double value,
                                        double limit) => new()
    {
        Kind = kind, StepIndex = index, Axis = axis, Value = value, Limit = limit,
    };
}
