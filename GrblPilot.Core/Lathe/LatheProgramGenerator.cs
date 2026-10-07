/*
 * LatheProgramGenerator.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Globalization;

namespace GrblPilot.Core.Lathe;

/// <summary>
/// Builds the GCode for a lathe operation — the simple CAM behind the lathe wizard.
/// </summary>
/// <remarks>
/// <para>
/// Everything is in millimetres (<c>G21</c>), in the XZ plane (<c>G18</c>), with X as a diameter
/// (<c>G7</c>) — the way a turner measures a part with a caliper. X0 is the spindle axis and Z0 the
/// right-hand end of the stock, so a cut is made at a negative Z and at an X that is the part's
/// diameter where the tool stands.
/// </para>
/// <para>
/// The paths are the ones an operator would follow with the handwheels. Facing cross-feeds the end at
/// successively deeper Z; turning feeds along Z at successively smaller diameters, the passes running
/// parallel to the finished line so a taper comes out with the same cone as the last pass; profiling
/// does that and then faces the shoulder standing at the far end of the cut; grooving plunges the tool
/// in by its own width until the groove is as wide as it was asked for; boring feeds inside a hole at
/// successively larger diameters and leaves along the hole rather than across the wall it just cut; and
/// threading hands the spindle synchronisation to the controller, one block per pass or one block for
/// all of them.
/// </para>
/// <para>
/// Every pass that finishes at the far end leaves the cut the way a turner does — <b>outward along X
/// at the feed</b>, which is what forms the shoulder there. A rapid out of a cut would drag the tool
/// through the bar standing behind it.
/// </para>
/// <para>
/// The program is written in three parts — a <see cref="Prologue"/> that states the frame, a
/// <see cref="Body"/> that takes the cut, and an <see cref="Epilogue"/> that parks the tool and ends
/// the program. <see cref="Generate"/> composes the three for one operation; <see cref="LatheTranspiler"/>
/// composes them for a whole sequence, which is why they are separate: a sequence states its frame
/// once and then appends a body per step.
/// </para>
/// <para>
/// The pass schedule itself (how many passes, how deep, where the groove is plunged) lives in
/// <see cref="LatheGeometry"/>, shared with the wizard's preview so the picture and the program agree.
/// </para>
/// </remarks>
public sealed class LatheProgramGenerator : ILatheProgramGenerator
{
    /// <summary>Digits kept when a value is written out; Grbl resolves finer than this.</summary>
    private const string NumberFormat = "0.###";

    /// <summary>Slack for the accumulations in the pass and level lists, in millimetres.</summary>
    private const double Tolerance = LatheGeometry.Tolerance;

    /// <inheritdoc />
    public LatheProgram Generate(LatheOperation operation, LatheParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        Cut cut = Build(operation, parameters);

        if (cut.Error != LatheError.None)
            return LatheProgram.Invalid(cut.Error);

        var lines = new List<string>();

        lines.AddRange(Prologue([$"(Lathe wizard: {Describe(operation, parameters)})"], parameters));
        lines.AddRange(SpindleStart(parameters, cut.FixedSpeed));
        lines.AddRange(cut.Lines);
        lines.AddRange(Epilogue(parameters, cut.SafeX, StartsSpindle(parameters, cut.FixedSpeed)));

        return LatheProgram.Valid(lines, cut.Passes, cut.FinalDiameter);
    }

    /// <inheritdoc />
    public LatheProgram Body(LatheOperation operation, LatheParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        Cut cut = Build(operation, parameters);

        return cut.Error != LatheError.None
            ? LatheProgram.Invalid(cut.Error)
            : LatheProgram.Valid(cut.Lines, cut.Passes, cut.FinalDiameter);
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Prologue(IReadOnlyList<string> comments, LatheParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(comments);
        ArgumentNullException.ThrowIfNull(parameters);

        return [.. comments, "G21", "G90", "G18", "G7"];
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SpindleStart(LatheParameters parameters, bool fixedSpeed = false)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        return StartsSpindle(parameters, fixedSpeed) ? [SpindleBlock(parameters, fixedSpeed)] : [];
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Epilogue(LatheParameters parameters, double safeX, bool stopSpindle = false)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        var lines = new List<string> { $"G0 X{N(safeX)}", $"G0 Z{N(parameters.Clearance)}" };

        if (stopSpindle)
            lines.Add("M5");

        lines.Add("M30");
        return lines;
    }

    /// <summary>
    /// The motion of one operation, with the diameter the tool parks at and what the cut adds up to.
    /// An operation that cannot be cut comes back with an <see cref="Cut.Error"/> and no lines.
    /// </summary>
    /// <remarks>
    /// This is the whole of a cut — the passes, where the tool leaves the work, how many passes there
    /// were and the size it aimed at — kept apart from the frame and the epilogue so the two callers
    /// (<see cref="Generate"/> and <see cref="LatheTranspiler"/>) share one copy of it.
    /// </remarks>
    private static Cut Build(LatheOperation operation, LatheParameters parameters) => operation switch
    {
        LatheOperation.Facing => Facing(parameters),
        LatheOperation.Turning => Turning(parameters),
        LatheOperation.Profiling => Profiling(parameters),
        LatheOperation.Grooving => Grooving(parameters),
        LatheOperation.Boring => Boring(parameters),
        LatheOperation.Threading => Threading(parameters),

        // An operation this build does not know: refuse rather than cut something nobody asked for.
        _ => Cut.Invalid(LatheError.InvalidDimensions),
    };

    /// <summary>What one operation's motion adds up to, before it is wrapped in a frame.</summary>
    private readonly record struct Cut(IReadOnlyList<string> Lines, double SafeX, int Passes,
                                       double FinalDiameter, LatheError Error, bool FixedSpeed)
    {
        /// <summary>A cut that cannot be made, and why.</summary>
        public static Cut Invalid(LatheError error) => new([], 0, 0, 0, error, false);
    }

    /// <summary>
    /// Face the end flat: cross-feed the tool across the end at successively deeper Z, a step-down at
    /// a time, until the face is where the operator asked for it.
    /// </summary>
    /// <remarks>
    /// The cut runs from outside the stock to the centre (X0), so the whole face is taken including
    /// the pip a tool leaves at the middle. The tool stays clear in X between passes, which is why
    /// each one starts with the Z move at the safe diameter.
    /// </remarks>
    private static Cut Facing(LatheParameters p)
    {
        if (p.StockDiameter <= 0 || p.Depth <= 0 || !LatheGeometry.IsCuttable(p))
            return Cut.Invalid(LatheError.InvalidDimensions);

        double safeX = LatheGeometry.SafeOutside(p, p.StockDiameter);
        IReadOnlyList<double> levels = LatheGeometry.Levels(p.Depth, p.StepDown);

        var lines = new List<string> { $"G0 X{N(safeX)} Z{N(p.Clearance)}" };

        foreach (double level in levels)
        {
            lines.Add($"G0 Z{N(-level)}");
            lines.Add($"G1 X0 F{N(p.FeedRate)}");
            lines.Add($"G0 X{N(safeX)}");
        }

        return new Cut(lines, safeX, levels.Count, 0, LatheError.None, false);
    }

    /// <summary>
    /// Turn the outside down to size over a length: roughing passes parallel to the finished line,
    /// then the finishing pass exactly on it.
    /// </summary>
    /// <remarks>
    /// The pass diameters come off the finished diameters by a whole step-down each (two diameters,
    /// because X is a diameter), which is what makes every pass take the same load whichever way the
    /// finished line runs — a taper is the same motion with the X word moving during the feed.
    /// </remarks>
    private static Cut Turning(LatheParameters p)
    {
        if (p.StartDiameter <= 0 || p.EndDiameter <= 0 || p.Length <= 0 || !LatheGeometry.IsCuttable(p))
            return Cut.Invalid(LatheError.InvalidDimensions);

        double smallest = Math.Min(p.StartDiameter, p.EndDiameter);
        double radial = (p.StockDiameter - smallest) / 2.0;

        if (radial <= Tolerance)
            return Cut.Invalid(LatheError.NoMaterialToRemove);

        int passes = (int)Math.Ceiling(radial / p.StepDown);
        double safeX = LatheGeometry.SafeOutside(p, p.StockDiameter);

        var lines = new List<string> { $"G0 X{N(safeX)} Z{N(p.Clearance)}" };

        for (int pass = passes - 1; pass >= 0; pass--)
        {
            double offset = 2.0 * pass * p.StepDown;

            // The approach sits on the same line as the cut, so a taper is cut at the angle the
            // operator asked for and not one shifted by the clearance.
            lines.Add($"G0 X{N(LatheGeometry.DiameterAt(p, p.Clearance) + offset)} Z{N(p.Clearance)}");
            lines.Add($"G1 X{N(LatheGeometry.DiameterAt(p, -p.Length) + offset)} Z{N(-p.Length)} F{N(p.FeedRate)}");
            lines.Add($"G1 X{N(safeX)} F{N(p.FeedRate)}");
        }

        return new Cut(lines, safeX, passes, p.EndDiameter, LatheError.None, false);
    }

    /// <summary>
    /// Turn a diameter for a length and face the shoulder left standing at the far end: the stepped
    /// shaft a bearing, a gear or a collet sits against.
    /// </summary>
    /// <remarks>
    /// Every pass ends by facing outward to the stock diameter, so the shoulder is cut to size as the
    /// roughing comes down to it rather than being left for a separate operation.
    /// </remarks>
    private static Cut Profiling(LatheParameters p)
    {
        if (p.EndDiameter <= 0 || p.Length <= 0 || !LatheGeometry.IsCuttable(p))
            return Cut.Invalid(LatheError.InvalidDimensions);

        double radial = (p.StockDiameter - p.EndDiameter) / 2.0;

        if (radial <= Tolerance)
            return Cut.Invalid(LatheError.NoMaterialToRemove);

        int passes = (int)Math.Ceiling(radial / p.StepDown);
        double safeX = LatheGeometry.SafeOutside(p, p.StockDiameter);

        var lines = new List<string> { $"G0 X{N(safeX)} Z{N(p.Clearance)}" };

        for (int pass = passes - 1; pass >= 0; pass--)
        {
            double diameter = p.EndDiameter + 2.0 * pass * p.StepDown;

            lines.Add($"G0 X{N(diameter)} Z{N(p.Clearance)}");
            lines.Add($"G1 Z{N(-p.Length)} F{N(p.FeedRate)}");
            lines.Add($"G1 X{N(p.StockDiameter)} F{N(p.FeedRate)}");
            lines.Add($"G0 X{N(safeX)}");
        }

        return new Cut(lines, safeX, passes, p.EndDiameter, LatheError.None, false);
    }

    /// <summary>
    /// Plunge the grooving tool into the work at a distance from the end — a relief groove, or a
    /// parting cut, which is the same cut taken all the way to the centre.
    /// </summary>
    /// <remarks>
    /// The tool is stepped along the groove by its own width, so a groove wider than the tool is cut
    /// by as many plunges as it takes; the last one is flush with the far wall, which is what keeps
    /// the groove the width the operator asked for.
    /// </remarks>
    private static Cut Grooving(LatheParameters p)
    {
        if (p.StockDiameter <= 0 || p.TargetDiameter < 0 || p.Length <= 0
            || p.GrooveWidth <= 0 || p.ToolWidth <= 0 || !LatheGeometry.IsCuttable(p))
            return Cut.Invalid(LatheError.InvalidDimensions);

        if (p.TargetDiameter >= p.StockDiameter - Tolerance)
            return Cut.Invalid(LatheError.NoMaterialToRemove);

        if (p.GrooveWidth < p.ToolWidth - Tolerance)
            return Cut.Invalid(LatheError.ToolDoesNotFit);

        double safeX = LatheGeometry.SafeOutside(p, p.StockDiameter);
        IReadOnlyList<double> plunges = LatheGeometry.GroovePlunges(p);

        var lines = new List<string> { $"G0 X{N(safeX)} Z{N(p.Clearance)}" };

        foreach (double z in plunges)
        {
            lines.Add($"G0 Z{N(z)}");
            lines.Add($"G1 X{N(p.TargetDiameter)} F{N(p.PlungeFeedRate)}");
            lines.Add($"G0 X{N(safeX)}");
        }

        return new Cut(lines, safeX, plunges.Count, p.TargetDiameter, LatheError.None, false);
    }

    /// <summary>
    /// Open a bore: feed along Z inside the hole that is already there, at successively larger
    /// diameters until the bore is the size asked for.
    /// </summary>
    /// <remarks>
    /// The tool leaves along the hole — inward in X — rather than back across the wall it has just
    /// cut, which is what a boring bar has to do: dragged out at the cutting diameter it springs into
    /// the wall and takes the size with it.
    /// </remarks>
    private static Cut Boring(LatheParameters p)
    {
        if (p.StartDiameter <= 0 || p.TargetDiameter <= 0 || p.Length <= 0 || !LatheGeometry.IsCuttable(p))
            return Cut.Invalid(LatheError.InvalidDimensions);

        double radial = (p.TargetDiameter - p.StartDiameter) / 2.0;

        if (radial <= Tolerance)
            return Cut.Invalid(LatheError.NoMaterialToRemove);

        int passes = (int)Math.Ceiling(radial / p.StepDown);
        double safeX = LatheGeometry.SafeOutside(p, p.TargetDiameter);
        double retract = Math.Max(0, p.StartDiameter - 2.0 * p.Clearance);

        var lines = new List<string> { $"G0 X{N(safeX)} Z{N(p.Clearance)}" };

        for (int pass = 0; pass < passes; pass++)
        {
            // The last pass is the finished bore, not the last whole multiple of the step.
            double diameter = pass + 1 == passes
                ? p.TargetDiameter
                : p.StartDiameter + 2.0 * (pass + 1) * p.StepDown;

            lines.Add($"G0 X{N(diameter)} Z{N(p.Clearance)}");
            lines.Add($"G1 Z{N(-p.Length)} F{N(p.FeedRate)}");
            lines.Add($"G0 X{N(retract)}");
            lines.Add($"G0 Z{N(p.Clearance)}");
        }

        return new Cut(lines, safeX, passes, p.TargetDiameter, LatheError.None, false);
    }

    /// <summary>
    /// Cut an external thread over a length, with the feed locked to the spindle.
    /// </summary>
    /// <remarks>
    /// The spindle is always held at one speed here, whatever the wizard's spindle setting says: a
    /// thread is cut by the spindle's rotation and the feed together, and a speed that changes with
    /// the diameter would change the pitch as it is being cut. The clearance doubles as the lead-in:
    /// the pass starts clear of the work, which is where the controller picks up the spindle index
    /// before the tool reaches the thread.
    /// </remarks>
    private static Cut Threading(LatheParameters p)
    {
        if (p.TargetDiameter <= 0 || p.Length <= 0 || p.Pitch <= 0 || p.ThreadPasses < 1
            || !LatheGeometry.IsCuttable(p))
            return Cut.Invalid(LatheError.InvalidDimensions);

        double safeX = LatheGeometry.SafeOutside(p, p.TargetDiameter);
        IReadOnlyList<double> depths = LatheGeometry.ThreadDepths(p.Pitch, p.ThreadPasses);

        var lines = new List<string> { $"G0 X{N(safeX)} Z{N(p.Clearance)}" };

        if (p.ThreadMethod == ThreadMethod.CannedCycle)
        {
            // Pitch, where the thread ends, the X the tool starts from, the first cut and the full
            // depth: the controller works the passes out from there.
            lines.Add($"G76 P{N(p.Pitch)} Z{N(-p.Length)} I{N(p.Clearance)}" +
                      $" J{N(depths[0])} K{N(depths[^1])}");
        }
        else
        {
            // One synchronised pass per block, each infeed taken off both sides of the crest.
            foreach (double depth in depths)
            {
                lines.Add($"G0 X{N(p.TargetDiameter - 2.0 * depth)}");
                lines.Add($"G33 Z{N(-p.Length)} K{N(p.Pitch)}");
                lines.Add($"G0 X{N(safeX)}");
                lines.Add($"G0 Z{N(p.Clearance)}");
            }
        }

        return new Cut(lines, safeX, p.ThreadPasses, p.TargetDiameter, LatheError.None, true);
    }

    /// <summary>The one-line description of what a cut does, for the program's opening comment.</summary>
    private static string Describe(LatheOperation operation, LatheParameters p) => operation switch
    {
        LatheOperation.Facing => $"face Ø{N(p.StockDiameter)} to depth {N(p.Depth)}",
        LatheOperation.Turning => $"turn Ø{N(p.StartDiameter)}-Ø{N(p.EndDiameter)} over {N(p.Length)}",
        LatheOperation.Profiling => $"profile Ø{N(p.EndDiameter)} over {N(p.Length)}",
        LatheOperation.Grooving => $"groove Ø{N(p.TargetDiameter)} wide {N(p.GrooveWidth)} at {N(p.Length)}",
        LatheOperation.Boring => $"bore Ø{N(p.StartDiameter)}-Ø{N(p.TargetDiameter)} deep {N(p.Length)}",
        _ => $"thread M{N(p.TargetDiameter)}x{N(p.Pitch)} over {N(p.Length)}",
    };

    /// <summary>Whether the program turns the spindle on, so it is the one that has to stop it.</summary>
    private static bool StartsSpindle(LatheParameters p, bool fixedSpeed) =>
        (p.SpindleMode == SpindleSpeedMode.FixedSpeed || fixedSpeed)
            ? p.SpindleRpm > 0
            : p.SurfaceSpeed > 0;

    /// <summary>
    /// The block that starts the spindle: one speed in rpm, or the surface speed with the ceiling it
    /// is not allowed past.
    /// </summary>
    private static string SpindleBlock(LatheParameters p, bool fixedSpeed)
    {
        if (p.SpindleMode == SpindleSpeedMode.ConstantSurface && !fixedSpeed)
        {
            return p.MaxRpm > 0
                ? $"G96 M3 S{N(p.SurfaceSpeed)} D{N(p.MaxRpm)}"
                : $"G96 M3 S{N(p.SurfaceSpeed)}";
        }

        return $"M3 S{N(p.SpindleRpm)}";
    }

    /// <summary>
    /// A value as it is written into the program: invariant, so the program never picks up the
    /// operator's decimal comma, and never "-0".
    /// </summary>
    private static string N(double value) =>
        (value == 0 ? 0 : value).ToString(NumberFormat, CultureInfo.InvariantCulture);
}
