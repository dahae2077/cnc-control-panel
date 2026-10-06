/*
 * LathePreviewBuilder.cs - part of ioSender Core library
 *
 * Draws what a lathe operation does: the material it starts from, the part it finishes, and each step
 * in between — the picture behind the wizard's preview column.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// Builds the wizard's picture of a lathe operation from the same parameters the program is built from.
/// </summary>
/// <remarks>
/// <para>
/// The step schedule is <see cref="LatheGeometry"/>'s, the same one the generator writes GCode with, so
/// the picture cannot promise a cut the program will not make. Every operation is the outline of the
/// material <b>after</b> each pass — which is what makes a series of them read as a manual rather than
/// as a single drawing.
/// </para>
/// <para>
/// The material is given as the boundary of its upper half only (the section a turner reads a drawing
/// by), plus the bore when the cut leaves one. The view mirrors the half about the axis to draw the bar.
/// The drawn bar extends <see cref="Hold"/> behind the cut towards the chuck, so the part sits on
/// something rather than floating.
/// </para>
/// <para>
/// Every dimension names the parameter it measures (<see cref="LatheDimension.Field"/>), which is what
/// lets the page put an input on the dimension line rather than beside the drawing.
/// </para>
/// </remarks>
public sealed class LathePreviewBuilder : ILathePreviewBuilder
{
    /// <summary>How many samples a turned line is drawn with, so a clamped stretch reads straight.</summary>
    private const int LineSamples = 12;

    /// <inheritdoc />
    public LathePreview Build(LatheOperation operation, LatheParameters parameters)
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

            _ => LathePreview.Invalid(parameters.StockDiameter),
        };
    }

    // ── Facing ──────────────────────────────────────────

    /// <summary>Each facing pass takes the end face back one step, so the bar just gets shorter.</summary>
    private static LathePreview Facing(LatheParameters p)
    {
        if (p.StockDiameter <= 0 || p.Depth <= 0 || !LatheGeometry.IsCuttable(p))
            return LathePreview.Invalid(p.StockDiameter);

        IReadOnlyList<double> levels = LatheGeometry.Levels(p.Depth, p.StepDown);
        double zBack = -Hold(p);
        var stages = new List<LathePreviewStage> { Stock(zBack, p.StockDiameter) };
        double front = 0;

        foreach (double level in levels)
        {
            front = -level;
            stages.Add(Stage(LatheStageKind.Facing,
                [new(zBack, p.StockDiameter), new(front, p.StockDiameter)],
                tool: new LatheTool { Z = front, Diameter = 0 },
                keyZ: level));
        }

        return new LathePreview
        {
            StockDiameter = p.StockDiameter,
            ZBack = zBack,
            ZRight = 0,
            Finished = [new(zBack, p.StockDiameter), new(front, p.StockDiameter)],
            Stages = stages,
            Dimensions =
            [
                Diameter(LatheField.StockDiameter, p.StockDiameter, zBack),
                Length(LatheField.Depth, p.Depth, 0, front),
            ],
            IsValid = true,
        };
    }

    // ── Turning ─────────────────────────────────────────

    /// <summary>
    /// Each turning pass runs parallel to the finished line, one whole step-down (two diameters) above
    /// the one before it, so the series shows the outside coming down to size a pass at a time.
    /// </summary>
    private static LathePreview Turning(LatheParameters p)
    {
        if (p.StartDiameter <= 0 || p.EndDiameter <= 0 || p.Length <= 0 || !LatheGeometry.IsCuttable(p))
            return LathePreview.Invalid(p.StockDiameter);

        double smallest = Math.Min(p.StartDiameter, p.EndDiameter);
        double radial = (p.StockDiameter - smallest) / 2.0;

        if (radial <= LatheGeometry.Tolerance)
            return LathePreview.Invalid(p.StockDiameter);

        int passes = (int)Math.Ceiling(radial / p.StepDown);
        double zBack = -(p.Length + Hold(p));
        var stages = new List<LathePreviewStage> { Stock(zBack, p.StockDiameter) };

        for (int pass = passes - 1; pass >= 0; pass--)
        {
            double offset = 2.0 * pass * p.StepDown;
            double near = Math.Min(p.StartDiameter + offset, p.StockDiameter);
            double far = Math.Min(p.EndDiameter + offset, p.StockDiameter);

            stages.Add(Stage(
                pass == 0 ? LatheStageKind.Finishing : LatheStageKind.Roughing,
                TurnedProfile(p, zBack, offset),
                tool: new LatheTool { Z = -p.Length, Diameter = far },
                keyDiameter: near,
                keyZ: -p.Length));
        }

        var dimensions = new List<LatheDimension>
        {
            Diameter(LatheField.StockDiameter, p.StockDiameter, zBack),
            Length(LatheField.Length, p.Length, 0, -p.Length),
        };

        // A taper has a size at each end; a straight cut has one and naming it twice would be noise.
        if (Math.Abs(p.StartDiameter - p.EndDiameter) > LatheGeometry.Tolerance)
            dimensions.Add(Diameter(LatheField.StartDiameter, p.StartDiameter, 0));

        dimensions.Add(Diameter(LatheField.EndDiameter, p.EndDiameter, -p.Length));

        return new LathePreview
        {
            StockDiameter = p.StockDiameter,
            ZBack = zBack,
            ZRight = 0,
            Finished = TurnedProfile(p, zBack, 0),
            Stages = stages,
            Dimensions = dimensions,
            IsValid = true,
        };
    }

    // ── Profiling ───────────────────────────────────────

    /// <summary>
    /// Like turning, but to one diameter — the steps come down to it and the wall left standing at the
    /// far end is the shoulder a bearing sits against.
    /// </summary>
    private static LathePreview Profiling(LatheParameters p)
    {
        if (p.EndDiameter <= 0 || p.Length <= 0 || !LatheGeometry.IsCuttable(p))
            return LathePreview.Invalid(p.StockDiameter);

        double radial = (p.StockDiameter - p.EndDiameter) / 2.0;

        if (radial <= LatheGeometry.Tolerance)
            return LathePreview.Invalid(p.StockDiameter);

        int passes = (int)Math.Ceiling(radial / p.StepDown);
        double zBack = -(p.Length + Hold(p));
        var stages = new List<LathePreviewStage> { Stock(zBack, p.StockDiameter) };

        for (int pass = passes - 1; pass >= 0; pass--)
        {
            double offset = 2.0 * pass * p.StepDown;
            double diameter = Math.Min(p.StockDiameter, p.EndDiameter + offset);

            stages.Add(Stage(
                pass == 0 ? LatheStageKind.Finishing : LatheStageKind.Roughing,
                TurnedProfile(p, zBack, offset, straight: p.EndDiameter),
                tool: new LatheTool { Z = -p.Length, Diameter = diameter },
                keyDiameter: diameter));
        }

        return new LathePreview
        {
            StockDiameter = p.StockDiameter,
            ZBack = zBack,
            ZRight = 0,
            Finished = TurnedProfile(p, zBack, 0, straight: p.EndDiameter),
            Stages = stages,
            Dimensions =
            [
                Diameter(LatheField.StockDiameter, p.StockDiameter, zBack),
                Length(LatheField.Length, p.Length, 0, -p.Length),
                Diameter(LatheField.EndDiameter, p.EndDiameter, 0),
            ],
            IsValid = true,
        };
    }

    // ── Grooving ────────────────────────────────────────

    /// <summary>
    /// A grooving pass plunges the tool by its own width, so the groove appears a band at a time until
    /// it is as wide as it was asked for — and takes the work off entirely when the core reaches zero.
    /// </summary>
    private static LathePreview Grooving(LatheParameters p)
    {
        if (p.StockDiameter <= 0 || p.TargetDiameter < 0 || p.Length <= 0
            || p.GrooveWidth <= 0 || p.ToolWidth <= 0 || !LatheGeometry.IsCuttable(p))
            return LathePreview.Invalid(p.StockDiameter);

        if (p.TargetDiameter >= p.StockDiameter - LatheGeometry.Tolerance)
            return LathePreview.Invalid(p.StockDiameter);

        if (p.GrooveWidth < p.ToolWidth - LatheGeometry.Tolerance)
            return LathePreview.Invalid(p.StockDiameter);

        IReadOnlyList<double> plunges = LatheGeometry.GroovePlunges(p);
        double zBack = -(p.Length + p.GrooveWidth + Hold(p));
        bool parting = p.TargetDiameter <= LatheGeometry.Tolerance;
        var stages = new List<LathePreviewStage> { Stock(zBack, p.StockDiameter) };

        for (int cut = 0; cut < plunges.Count; cut++)
        {
            var bands = new List<(double Far, double Near)>();

            for (int band = 0; band <= cut; band++)
                bands.Add((plunges[band] - p.ToolWidth / 2.0, plunges[band] + p.ToolWidth / 2.0));

            stages.Add(Stage(
                parting ? LatheStageKind.Parting : LatheStageKind.Grooving,
                GroovedProfile(zBack, p.StockDiameter, bands, p.TargetDiameter),
                tool: new LatheTool { Z = plunges[cut], Diameter = p.TargetDiameter },
                keyDiameter: p.TargetDiameter,
                keyZ: Math.Abs(plunges[cut])));
        }

        return new LathePreview
        {
            StockDiameter = p.StockDiameter,
            ZBack = zBack,
            ZRight = 0,
            Finished = GroovedProfile(zBack, p.StockDiameter,
                [(plunges[^1] - p.ToolWidth / 2.0, plunges[0] + p.ToolWidth / 2.0)], p.TargetDiameter, whole: true),
            Stages = stages,
            Dimensions =
            [
                Diameter(LatheField.StockDiameter, p.StockDiameter, zBack),
                Diameter(LatheField.TargetDiameter, p.TargetDiameter, -(p.Length + p.GrooveWidth)),
                Length(LatheField.GrooveWidth, p.GrooveWidth, -p.Length, -(p.Length + p.GrooveWidth)),
            ],
            IsValid = true,
        };
    }

    // ── Boring ──────────────────────────────────────────

    /// <summary>
    /// A boring pass opens the hole out by one step; the bore is drawn as the hole it leaves, growing
    /// to the finished size at the last pass.
    /// </summary>
    private static LathePreview Boring(LatheParameters p)
    {
        if (p.StartDiameter <= 0 || p.TargetDiameter <= 0 || p.Length <= 0 || !LatheGeometry.IsCuttable(p))
            return LathePreview.Invalid(p.StockDiameter);

        double radial = (p.TargetDiameter - p.StartDiameter) / 2.0;

        if (radial <= LatheGeometry.Tolerance)
            return LathePreview.Invalid(p.StockDiameter);

        int passes = (int)Math.Ceiling(radial / p.StepDown);
        double zBack = -(p.Length + Hold(p));

        IReadOnlyList<LatheProfilePoint> outside = [new(zBack, p.StockDiameter), new(0, p.StockDiameter)];
        var stages = new List<LathePreviewStage>
        {
            Stage(LatheStageKind.Stock, outside,
                bore: [new(0, p.StartDiameter), new(-p.Length, p.StartDiameter)],
                keyDiameter: p.StartDiameter),
        };

        for (int pass = 0; pass < passes; pass++)
        {
            double diameter = pass + 1 == passes
                ? p.TargetDiameter
                : p.StartDiameter + 2.0 * (pass + 1) * p.StepDown;

            stages.Add(Stage(LatheStageKind.Boring, outside,
                bore: [new(0, diameter), new(-p.Length, diameter)],
                tool: new LatheTool { Z = -p.Length, Diameter = diameter },
                keyDiameter: diameter));
        }

        return new LathePreview
        {
            StockDiameter = p.StockDiameter,
            ZBack = zBack,
            ZRight = 0,
            Finished = outside,
            Stages = stages,
            Dimensions =
            [
                Diameter(LatheField.TargetDiameter, p.TargetDiameter, 0),
                Length(LatheField.Length, p.Length, 0, -p.Length),
            ],
            IsValid = true,
        };
    }

    // ── Threading ───────────────────────────────────────

    /// <summary>
    /// Each threading pass cuts the thread one infeed deeper, so the thread's V grows towards its full
    /// depth — the passes the controller would take, one after another.
    /// </summary>
    private static LathePreview Threading(LatheParameters p)
    {
        if (p.TargetDiameter <= 0 || p.Length <= 0 || p.Pitch <= 0 || p.ThreadPasses < 1
            || !LatheGeometry.IsCuttable(p))
            return LathePreview.Invalid(p.StockDiameter);

        IReadOnlyList<double> depths = LatheGeometry.ThreadDepths(p.Pitch, p.ThreadPasses);
        double zBack = -(p.Length + Hold(p));
        var stages = new List<LathePreviewStage> { Stock(zBack, p.StockDiameter) };

        foreach (double depth in depths)
        {
            stages.Add(Stage(LatheStageKind.Threading,
                ThreadProfile(zBack, p.StockDiameter, p.Length, p.TargetDiameter, p.Pitch, depth),
                tool: new LatheTool { Z = 0, Diameter = p.TargetDiameter },
                keyZ: depth));
        }

        return new LathePreview
        {
            StockDiameter = p.StockDiameter,
            ZBack = zBack,
            ZRight = 0,
            Finished = ThreadProfile(zBack, p.StockDiameter, p.Length, p.TargetDiameter, p.Pitch,
                LatheGeometry.ThreadHeight(p.Pitch)),
            Stages = stages,
            Dimensions =
            [
                Diameter(LatheField.TargetDiameter, p.TargetDiameter, 0),
                Length(LatheField.Length, p.Length, 0, -p.Length),
            ],
            IsValid = true,
        };
    }

    // ── The shapes the profile is sampled into ──────────

    /// <summary>
    /// The material over the cut, sampled along Z so a stretch that would stand above the stock (a pass
    /// that cuts no material there) reads as straight rather than as a spike.
    /// </summary>
    /// <param name="straight">A diameter to turn to instead of the finished line's own (profiling).</param>
    private static List<LatheProfilePoint> TurnedProfile(LatheParameters p, double zBack, double offset,
                                                         double? straight = null)
    {
        var points = new List<LatheProfilePoint>(LineSamples + 4)
        {
            new(zBack, p.StockDiameter),
            new(-p.Length, p.StockDiameter),
        };

        for (int sample = 0; sample <= LineSamples; sample++)
        {
            double z = -p.Length + p.Length * sample / LineSamples;
            double line = straight ?? LatheGeometry.DiameterAt(p, z);

            points.Add(new(z, Math.Min(p.StockDiameter, line + offset)));
        }

        return points;
    }

    /// <summary>
    /// The material with a groove cut into it: stock everywhere except the bands the tool has plunged
    /// through, which come down to the groove's core.
    /// </summary>
    private static List<LatheProfilePoint> GroovedProfile(double zBack, double stock,
        IEnumerable<(double Far, double Near)> bands, double core, bool whole = false)
    {
        var points = new List<LatheProfilePoint> { new(zBack, stock) };

        if (whole)
        {
            // The finished groove is the whole span the plunges covered, floors and walls included.
            (double Far, double Near) span = bands.First();

            points.Add(new(span.Far, stock));
            points.Add(new(span.Far, core));
            points.Add(new(span.Near, core));
            points.Add(new(span.Near, stock));
            points.Add(new(0, stock));
            return points;
        }

        foreach ((double far, double near) in bands.OrderBy(band => band.Far))
        {
            points.Add(new(far, stock));
            points.Add(new(far, core));
            points.Add(new(near, core));
            points.Add(new(near, stock));
        }

        points.Add(new(0, stock));
        return points;
    }

    /// <summary>The bar with the thread's V cut along it, at the given infeed depth.</summary>
    private static List<LatheProfilePoint> ThreadProfile(double zBack, double stock, double length,
                                                         double diameter, double pitch, double depth)
    {
        double root = Math.Max(0, diameter - 2.0 * depth);
        var points = new List<LatheProfilePoint>
        {
            new(zBack, stock),
            new(-length, stock),
            new(-length, diameter),
        };

        bool atRoot = true;

        for (double z = -length + pitch / 2.0; z < -LatheGeometry.Tolerance; z += pitch / 2.0)
        {
            points.Add(new(z, atRoot ? root : diameter));
            atRoot = !atRoot;
        }

        points.Add(new(0, diameter));
        return points;
    }

    // ── The shape every picture is made of ──────────────

    /// <summary>How far the bar is drawn behind the cut, towards the chuck, in millimetres.</summary>
    private static double Hold(LatheParameters p) => Math.Max(6, p.StockDiameter * 0.75);

    /// <summary>A diameter across the part, standing at <paramref name="z"/>.</summary>
    private static LatheDimension Diameter(LatheField field, double value, double z) => new()
    {
        Field = field,
        Value = value,
        Vertical = true,
        Z = z,
        Prefix = "Ø",
    };

    /// <summary>A length along the part, from <paramref name="z"/> to <paramref name="to"/>.</summary>
    private static LatheDimension Length(LatheField field, double value, double z, double to) => new()
    {
        Field = field,
        Value = value,
        Vertical = false,
        Z = z,
        To = to,
    };

    /// <summary>A step of the cut.</summary>
    private static LathePreviewStage Stage(LatheStageKind kind, IReadOnlyList<LatheProfilePoint> profile,
        IReadOnlyList<LatheProfilePoint>? bore = null, LatheTool? tool = null, int passes = 1,
        double? keyDiameter = null, double? keyZ = null) => new()
    {
        Kind = kind,
        Profile = profile,
        Bore = bore ?? [],
        Tool = tool,
        Passes = passes,
        KeyDiameter = keyDiameter,
        KeyZ = keyZ,
    };

    /// <summary>The bar as it is set up, before anything is cut.</summary>
    private static LathePreviewStage Stock(double zBack, double diameter) =>
        Stage(LatheStageKind.Stock, [new(zBack, diameter), new(0, diameter)], keyDiameter: diameter);
}
