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
/// </remarks>
public sealed class LatheProgramGenerator : ILatheProgramGenerator
{
    /// <summary>Digits kept when a value is written out; Grbl resolves finer than this.</summary>
    private const string NumberFormat = "0.###";

    /// <summary>Slack for the accumulations in the pass and level lists, in millimetres.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>
    /// Radial height of a 60° ISO external thread as a fraction of its pitch — the standard
    /// <c>0.6134·P</c>, measured from the crest to the root.
    /// </summary>
    private const double ThreadHeightFactor = 0.6134;

    /// <inheritdoc />
    public LatheProgram Generate(LatheOperation operation, LatheParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        return operation switch
        {
            LatheOperation.Facing => Facing(parameters),
            LatheOperation.Turning => Turning(parameters),
            LatheOperation.Profiling => Profiling(parameters),
            LatheOperation.Grooving => Grooving(parameters),
            LatheOperation.Boring => Boring(parameters),
            LatheOperation.Threading => Threading(parameters),

            // An operation this build does not know: refuse rather than cut something nobody asked for.
            _ => LatheProgram.Invalid(LatheError.InvalidDimensions),
        };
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
    private static LatheProgram Facing(LatheParameters p)
    {
        if (p.StockDiameter <= 0 || p.Depth <= 0 || !IsCuttable(p))
            return LatheProgram.Invalid(LatheError.InvalidDimensions);

        double safeX = SafeOutside(p, p.StockDiameter);
        IReadOnlyList<double> levels = Levels(p.Depth, p.StepDown);

        var lines = new List<string>();
        WriteHeader(lines, p, $"face Ø{N(p.StockDiameter)} to depth {N(p.Depth)}");
        lines.Add($"G0 X{N(safeX)} Z{N(p.Clearance)}");

        foreach (double level in levels)
        {
            lines.Add($"G0 Z{N(-level)}");
            lines.Add($"G1 X0 F{N(p.FeedRate)}");
            lines.Add($"G0 X{N(safeX)}");
        }

        WriteFooter(lines, p, safeX);
        return LatheProgram.Valid(lines, levels.Count, 0);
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
    private static LatheProgram Turning(LatheParameters p)
    {
        if (p.StartDiameter <= 0 || p.EndDiameter <= 0 || p.Length <= 0 || !IsCuttable(p))
            return LatheProgram.Invalid(LatheError.InvalidDimensions);

        double smallest = Math.Min(p.StartDiameter, p.EndDiameter);
        double radial = (p.StockDiameter - smallest) / 2.0;

        if (radial <= Tolerance)
            return LatheProgram.Invalid(LatheError.NoMaterialToRemove);

        int passes = (int)Math.Ceiling(radial / p.StepDown);
        double safeX = SafeOutside(p, p.StockDiameter);

        var lines = new List<string>();
        WriteHeader(lines, p, $"turn Ø{N(p.StartDiameter)}-Ø{N(p.EndDiameter)} over {N(p.Length)}");
        lines.Add($"G0 X{N(safeX)} Z{N(p.Clearance)}");

        for (int pass = passes - 1; pass >= 0; pass--)
        {
            double offset = 2.0 * pass * p.StepDown;

            // The approach sits on the same line as the cut, so a taper is cut at the angle the
            // operator asked for and not one shifted by the clearance.
            lines.Add($"G0 X{N(DiameterAt(p, p.Clearance) + offset)} Z{N(p.Clearance)}");
            lines.Add($"G1 X{N(DiameterAt(p, -p.Length) + offset)} Z{N(-p.Length)} F{N(p.FeedRate)}");
            lines.Add($"G1 X{N(safeX)} F{N(p.FeedRate)}");
        }

        WriteFooter(lines, p, safeX);
        return LatheProgram.Valid(lines, passes, p.EndDiameter);
    }

    /// <summary>
    /// Turn a diameter for a length and face the shoulder left standing at the far end: the stepped
    /// shaft a bearing, a gear or a collet sits against.
    /// </summary>
    /// <remarks>
    /// Every pass ends by facing outward to the stock diameter, so the shoulder is cut to size as the
    /// roughing comes down to it rather than being left for a separate operation.
    /// </remarks>
    private static LatheProgram Profiling(LatheParameters p)
    {
        if (p.EndDiameter <= 0 || p.Length <= 0 || !IsCuttable(p))
            return LatheProgram.Invalid(LatheError.InvalidDimensions);

        double radial = (p.StockDiameter - p.EndDiameter) / 2.0;

        if (radial <= Tolerance)
            return LatheProgram.Invalid(LatheError.NoMaterialToRemove);

        int passes = (int)Math.Ceiling(radial / p.StepDown);
        double safeX = SafeOutside(p, p.StockDiameter);

        var lines = new List<string>();
        WriteHeader(lines, p, $"profile Ø{N(p.EndDiameter)} over {N(p.Length)}");
        lines.Add($"G0 X{N(safeX)} Z{N(p.Clearance)}");

        for (int pass = passes - 1; pass >= 0; pass--)
        {
            double diameter = p.EndDiameter + 2.0 * pass * p.StepDown;

            lines.Add($"G0 X{N(diameter)} Z{N(p.Clearance)}");
            lines.Add($"G1 Z{N(-p.Length)} F{N(p.FeedRate)}");
            lines.Add($"G1 X{N(p.StockDiameter)} F{N(p.FeedRate)}");
            lines.Add($"G0 X{N(safeX)}");
        }

        WriteFooter(lines, p, safeX);
        return LatheProgram.Valid(lines, passes, p.EndDiameter);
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
    private static LatheProgram Grooving(LatheParameters p)
    {
        if (p.StockDiameter <= 0 || p.TargetDiameter < 0 || p.Length <= 0
            || p.GrooveWidth <= 0 || p.ToolWidth <= 0 || !IsCuttable(p))
            return LatheProgram.Invalid(LatheError.InvalidDimensions);

        if (p.TargetDiameter >= p.StockDiameter - Tolerance)
            return LatheProgram.Invalid(LatheError.NoMaterialToRemove);

        if (p.GrooveWidth < p.ToolWidth - Tolerance)
            return LatheProgram.Invalid(LatheError.ToolDoesNotFit);

        double safeX = SafeOutside(p, p.StockDiameter);
        IReadOnlyList<double> plunges = GroovePlunges(p);

        var lines = new List<string>();
        WriteHeader(lines, p, $"groove Ø{N(p.TargetDiameter)} wide {N(p.GrooveWidth)} at {N(p.Length)}");
        lines.Add($"G0 X{N(safeX)} Z{N(p.Clearance)}");

        foreach (double z in plunges)
        {
            lines.Add($"G0 Z{N(z)}");
            lines.Add($"G1 X{N(p.TargetDiameter)} F{N(p.PlungeFeedRate)}");
            lines.Add($"G0 X{N(safeX)}");
        }

        WriteFooter(lines, p, safeX);
        return LatheProgram.Valid(lines, plunges.Count, p.TargetDiameter);
    }

    /// <summary>
    /// Where the grooving tool is plunged: one entry per tool width along the groove, each centred on
    /// its band and the last one flush with the far wall.
    /// </summary>
    private static IReadOnlyList<double> GroovePlunges(LatheParameters p)
    {
        double first = p.Length + p.ToolWidth / 2.0;
        double last = p.Length + p.GrooveWidth - p.ToolWidth / 2.0;
        var plunges = new List<double>();

        for (double centre = first; centre < last - Tolerance; centre += p.ToolWidth)
            plunges.Add(-centre);

        plunges.Add(-last);
        return plunges;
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
    private static LatheProgram Boring(LatheParameters p)
    {
        if (p.StartDiameter <= 0 || p.TargetDiameter <= 0 || p.Length <= 0 || !IsCuttable(p))
            return LatheProgram.Invalid(LatheError.InvalidDimensions);

        double radial = (p.TargetDiameter - p.StartDiameter) / 2.0;

        if (radial <= Tolerance)
            return LatheProgram.Invalid(LatheError.NoMaterialToRemove);

        int passes = (int)Math.Ceiling(radial / p.StepDown);
        double safeX = SafeOutside(p, p.TargetDiameter);
        double retract = Math.Max(0, p.StartDiameter - 2.0 * p.Clearance);

        var lines = new List<string>();
        WriteHeader(lines, p, $"bore Ø{N(p.StartDiameter)}-Ø{N(p.TargetDiameter)} deep {N(p.Length)}");
        lines.Add($"G0 X{N(safeX)} Z{N(p.Clearance)}");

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

        WriteFooter(lines, p, safeX);
        return LatheProgram.Valid(lines, passes, p.TargetDiameter);
    }

    /// <summary>
    /// Cut an external thread over a length, with the feed locked to the spindle.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The spindle is always held at one speed here, whatever the wizard's spindle setting says: a
    /// thread is cut by the spindle's rotation and the feed together, and a speed that changes with
    /// the diameter would change the pitch as it is being cut.
    /// </para>
    /// <para>
    /// The clearance doubles as the lead-in: the pass starts clear of the work, which is where the
    /// controller picks up the spindle index before the tool reaches the thread.
    /// </para>
    /// </remarks>
    private static LatheProgram Threading(LatheParameters p)
    {
        if (p.TargetDiameter <= 0 || p.Length <= 0 || p.Pitch <= 0 || p.ThreadPasses < 1
            || !IsCuttable(p))
            return LatheProgram.Invalid(LatheError.InvalidDimensions);

        double safeX = SafeOutside(p, p.TargetDiameter);
        IReadOnlyList<double> depths = ThreadDepths(p.Pitch, p.ThreadPasses);

        var lines = new List<string>();
        WriteHeader(lines, p, $"thread M{N(p.TargetDiameter)}x{N(p.Pitch)} over {N(p.Length)}",
                    fixedSpeed: true);
        lines.Add($"G0 X{N(safeX)} Z{N(p.Clearance)}");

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

        WriteFooter(lines, p, safeX, fixedSpeed: true);
        return LatheProgram.Valid(lines, p.ThreadPasses, p.TargetDiameter);
    }

    /// <summary>
    /// Whether the values the operator entered can be cut: every tool, feed, step and clearance has
    /// to be positive (a zero would be a silent no-op), and the spindle numbers cannot be negative.
    /// </summary>
    private static bool IsCuttable(LatheParameters p) =>
        p.FeedRate > 0
        && p.PlungeFeedRate > 0
        && p.StepDown > 0
        && p.Clearance > 0
        && p.SpindleRpm >= 0
        && p.SurfaceSpeed >= 0
        && p.MaxRpm >= 0;

    /// <summary>The X the tool is safe at, clear of work of <paramref name="diameter"/>.</summary>
    private static double SafeOutside(LatheParameters p, double diameter) => diameter + 2.0 * p.Clearance;

    /// <summary>
    /// The diameter the <b>finished</b> cut has at <paramref name="z"/>: the start diameter at Z0, the
    /// end diameter at Z-Length, and the straight line between them in between.
    /// </summary>
    /// <remarks>
    /// Evaluated at the clearance as well as at the two ends, so the approach to a taper sits on the
    /// same line as the cut rather than on one shifted by the clearance.
    /// </remarks>
    private static double DiameterAt(LatheParameters p, double z) =>
        p.StartDiameter + (p.EndDiameter - p.StartDiameter) * (-z / p.Length);

    /// <summary>
    /// The block every program opens with: the units, plane and diameter mode it works in, and the
    /// spindle if the operator asked for one.
    /// </summary>
    private static void WriteHeader(List<string> lines, LatheParameters p, string description,
                                    bool fixedSpeed = false)
    {
        lines.Add($"(Lathe wizard: {description})");
        lines.Add("G21");
        lines.Add("G90");
        lines.Add("G18");
        lines.Add("G7");

        if (StartsSpindle(p, fixedSpeed))
            lines.Add(SpindleBlock(p, fixedSpeed));
    }

    /// <summary>The block every program ends with: the tool clear of the work and the program over.</summary>
    private static void WriteFooter(List<string> lines, LatheParameters p, double safeX,
                                    bool fixedSpeed = false)
    {
        lines.Add($"G0 X{N(safeX)}");
        lines.Add($"G0 Z{N(p.Clearance)}");

        if (StartsSpindle(p, fixedSpeed))
            lines.Add("M5");

        lines.Add("M30");
    }

    /// <summary>Whether the program turns the spindle on, so it is the one that has to stop it.</summary>
    private static bool StartsSpindle(LatheParameters p, bool fixedSpeed) =>
        p.SpindleMode == SpindleSpeedMode.FixedSpeed || fixedSpeed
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
    /// The depths to cut at, from one step down to <paramref name="depth"/> inclusive.
    /// </summary>
    /// <remarks>
    /// The last level is the full depth, not the last multiple of the step: a step that does not
    /// divide the depth evenly leaves a thin final pass instead of coming up short of it.
    /// </remarks>
    private static IReadOnlyList<double> Levels(double depth, double stepDown)
    {
        var levels = new List<double>();

        for (double z = stepDown; z < depth - Tolerance; z += stepDown)
            levels.Add(Math.Round(z, 6));

        levels.Add(depth);
        return levels;
    }

    /// <summary>The radial height of a 60° ISO external thread for <paramref name="pitch"/>.</summary>
    private static double ThreadHeight(double pitch) => ThreadHeightFactor * pitch;

    /// <summary>
    /// The cumulative radial infeed of each threading pass, from the first cut to the full thread
    /// height.
    /// </summary>
    /// <remarks>
    /// The passes keep the area each one cuts about equal — the classic square-root schedule, where
    /// pass <c>i</c> cuts to <c>h·√(i/n)</c> — so it is not the first pass that takes the deepest cut
    /// and breaks the tip off.
    /// </remarks>
    private static IReadOnlyList<double> ThreadDepths(double pitch, int passes)
    {
        double height = ThreadHeight(pitch);
        var depths = new List<double>(passes);

        for (int pass = 1; pass <= passes; pass++)
            depths.Add(pass == passes ? height : height * Math.Sqrt((double)pass / passes));

        return depths;
    }

    /// <summary>
    /// A value as it is written into the program: invariant, so the program never picks up the
    /// operator's decimal comma, and never "-0".
    /// </summary>
    private static string N(double value) =>
        (value == 0 ? 0 : value).ToString(NumberFormat, CultureInfo.InvariantCulture);
}
