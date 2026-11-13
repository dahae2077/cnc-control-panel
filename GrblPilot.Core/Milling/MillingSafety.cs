/*
 * MillingSafety.cs - part of ioSender Core library
 *
 * The checks that stand between the console and a move.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// The checks the milling console runs before it air runs or cuts a job.
/// </summary>
/// <remarks>
/// <para>
/// Every finding is a <see cref="MillingSafetyIssue"/>: a gate, a severity, a remedy and the number the
/// console needs to say what is wrong. Nothing here talks to a controller — the caller supplies the
/// travel, the work zero and the tool's current place — so the same checks run in a unit test, in the
/// simulator and on the real machine.
/// </para>
/// <para>
/// The envelope is computed from the operation's own geometry, not by re-reading generated GCode: the
/// generator's paths are deterministic and the same pass and level schedule is shared
/// (<see cref="MillingGeometry"/>), so the box is the box the program will travel. It includes the safe
/// height above the stock.
/// </para>
/// </remarks>
public static class MillingSafety
{
    /// <summary>Runs every check for a phase and returns what is wrong.</summary>
    /// <param name="context">The job and the machine's state.</param>
    /// <param name="phase">Whether this is the air run or the cut.</param>
    public static MillingSafetyReport Evaluate(MillingSafetyContext context, MillingSafetyPhase phase)
    {
        ArgumentNullException.ThrowIfNull(context);

        var issues = new List<MillingSafetyIssue>();

        AddJobIssues(context.Job, issues);
        AddOriginIssues(context.Origin, issues);
        AddZeroIssues(context, issues);
        AddEnvelopeIssues(context, issues);
        AddToolHeightIssues(context, issues);
        AddToolChangeIssues(context, issues);
        AddAirRunIssues(context, phase, issues);
        AddSpindleIssues(context, phase, issues);

        return new MillingSafetyReport { Issues = issues };
    }

    /// <summary>The box the tool centre travels through, in work coordinates.</summary>
    /// <param name="job">The job whose operations are measured.</param>
    public static MillingEnvelope EnvelopeOf(MillingJob job)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (job.Operations.Count == 0)
        {
            return new MillingEnvelope
            {
                MinX = 0,
                MaxX = 0,
                MinY = 0,
                MaxY = 0,
                MinZ = 0,
                MaxZ = job.SafeZ,
            };
        }

        double minX = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double minY = double.PositiveInfinity;
        double maxY = double.NegativeInfinity;
        double minZ = double.PositiveInfinity;
        double maxZ = job.SafeZ;

        void Include(double x0, double x1, double y0, double y1, double z0, double z1)
        {
            minX = Math.Min(minX, x0);
            maxX = Math.Max(maxX, x1);
            minY = Math.Min(minY, y0);
            maxY = Math.Max(maxY, y1);
            minZ = Math.Min(minZ, z0);
            maxZ = Math.Max(maxZ, z1);
        }

        foreach (MillingOperationSpec spec in job.Operations)
        {
            MillingParameters p = spec.Parameters;
            double radius = spec.Tool.Radius;

            switch (spec.Operation)
            {
                case MillingOperation.Face:
                case MillingOperation.Contour:
                    Include(-radius, p.Width + radius, -radius, p.Height + radius, -p.Depth, 0);
                    break;

                case MillingOperation.RectangularPocket:
                    Include(radius, Math.Max(radius, p.Width - radius),
                            radius, Math.Max(radius, p.Height - radius), -p.Depth, 0);
                    break;

                case MillingOperation.CircularPocket:
                    double wall = Math.Max(0, p.Diameter / 2.0 - radius);
                    Include(-wall, wall, -wall, wall, -p.Depth, 0);
                    break;

                case MillingOperation.Slot:
                    Include(0, p.SlotLength, 0, 0, -p.Depth, 0);
                    break;

                case MillingOperation.Drill:
                    Include(0, 0, 0, 0, -p.Depth, 0);
                    break;
            }
        }

        return new MillingEnvelope
        {
            MinX = double.IsFinite(minX) ? minX : 0,
            MaxX = double.IsFinite(maxX) ? maxX : 0,
            MinY = double.IsFinite(minY) ? minY : 0,
            MaxY = double.IsFinite(maxY) ? maxY : 0,
            MinZ = double.IsFinite(minZ) ? minZ : 0,
            MaxZ = maxZ,
        };
    }

    // ── The checks ──────────────────────────────────────

    private static void AddJobIssues(MillingJob job, List<MillingSafetyIssue> issues)
    {
        if (!job.Stock.IsValid)
        {
            issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Job, MillingSafetyRemedy.FixJob));
            return;
        }

        if (job.Operations.Count == 0)
        {
            issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Job, MillingSafetyRemedy.FixJob));
            return;
        }

        foreach (MillingOperationSpec spec in job.Operations)
        {
            MillingParameters p = spec.Parameters;

            if (!spec.IsConsistent || !spec.Tool.IsValid
                || p.Depth <= 0 || p.StepDown <= 0 || p.StepOverPercent <= 0
                || p.FeedRate <= 0 || p.PlungeFeedRate <= 0 || !HasDimensions(spec))
            {
                issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Job, MillingSafetyRemedy.FixJob));
                continue;
            }

            if (p.Depth > job.Stock.Thickness)
            {
                issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Job,
                    MillingSafetyRemedy.ReduceDepth, amount: p.Depth - job.Stock.Thickness));
            }

            if (p.Depth > spec.Tool.FluteLength)
            {
                issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Job,
                    MillingSafetyRemedy.ReduceDepth, amount: p.Depth - spec.Tool.FluteLength));
            }

            if (spec.Operation == MillingOperation.RectangularPocket
                && (p.Width <= spec.Tool.Diameter || p.Height <= spec.Tool.Diameter))
            {
                issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Job,
                    MillingSafetyRemedy.ChangeTool));
            }

            if (spec.Operation == MillingOperation.CircularPocket && p.Diameter <= spec.Tool.Diameter)
            {
                issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Job,
                    MillingSafetyRemedy.ChangeTool));
            }
        }
    }

    /// <summary>Whether the operation carries the dimensions its pattern reads.</summary>
    private static bool HasDimensions(MillingOperationSpec spec) => spec.Operation switch
    {
        MillingOperation.Face => spec.Parameters.Width > 0 && spec.Parameters.Height > 0,
        MillingOperation.RectangularPocket => spec.Parameters.Width > 0 && spec.Parameters.Height > 0,
        MillingOperation.CircularPocket => spec.Parameters.Diameter > 0,
        MillingOperation.Slot => spec.Parameters.SlotLength > 0,
        MillingOperation.Contour => spec.Parameters.Width > 0 && spec.Parameters.Height > 0,
        MillingOperation.Drill => spec.Parameters.PeckDepth > 0,
        _ => false,
    };

    private static void AddOriginIssues(MillingOriginState origin, List<MillingSafetyIssue> issues)
    {
        if (!origin.IsSet)
        {
            issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Origin,
                MillingSafetyRemedy.SetOrigin, origin.Missing));
        }
    }

    private static void AddZeroIssues(MillingSafetyContext context, List<MillingSafetyIssue> issues)
    {
        if (!context.Origin.IsSet)
            return;

        CheckZeroAxis("X", context.WorkZero.X, context.Travel.X, issues);
        CheckZeroAxis("Y", context.WorkZero.Y, context.Travel.Y, issues);
        CheckZeroAxis("Z", context.WorkZero.Z, context.Travel.Z, issues);
    }

    private static void CheckZeroAxis(string axis, double machine, double travel,
                                      List<MillingSafetyIssue> issues)
    {
        double shortfall = machine < 0 ? -machine : machine > travel ? machine - travel : 0;

        if (shortfall > 0)
        {
            issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.ZeroPlausible,
                MillingSafetyRemedy.RezeroZ, axis, shortfall));
        }
    }

    private static void AddEnvelopeIssues(MillingSafetyContext context, List<MillingSafetyIssue> issues)
    {
        if (!context.Origin.IsSet)
            return;

        MillingEnvelope envelope = EnvelopeOf(context.Job);
        double margin = context.Travel.Margin;

        CheckHorizontal("X", envelope.MinX + context.WorkZero.X,
            envelope.MaxX + context.WorkZero.X, context.Travel.X, margin, issues);
        CheckHorizontal("Y", envelope.MinY + context.WorkZero.Y,
            envelope.MaxY + context.WorkZero.Y, context.Travel.Y, margin, issues);

        double zLow = envelope.MinZ + context.WorkZero.Z;
        double zHigh = envelope.MaxZ + context.WorkZero.Z;

        if (zLow < margin)
        {
            issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Envelope,
                MillingSafetyRemedy.ReduceDepth, "Z", margin - zLow));
        }

        if (zHigh > context.Travel.Z - margin)
        {
            issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Envelope,
                MillingSafetyRemedy.RezeroZ, "Z", zHigh - (context.Travel.Z - margin)));
        }
    }

    private static void CheckHorizontal(string axis, double min, double max, double travel,
                                        double margin, List<MillingSafetyIssue> issues)
    {
        if (min < margin)
        {
            issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Envelope,
                MillingSafetyRemedy.MoveStock, axis, margin - min));
        }

        if (max > travel - margin)
        {
            issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Envelope,
                MillingSafetyRemedy.MoveStock, axis, max - (travel - margin)));
        }
    }

    private static void AddToolHeightIssues(MillingSafetyContext context, List<MillingSafetyIssue> issues)
    {
        if (context.Current.Z < 0)
        {
            issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.ToolHeight,
                MillingSafetyRemedy.RaiseTool, "Z", -context.Current.Z));
        }
    }

    private static void AddToolChangeIssues(MillingSafetyContext context, List<MillingSafetyIssue> issues)
    {
        if (context.Job.Operations.Count == 0)
            return;

        MillingTool required = context.Job.Operations[0].Tool;

        if (context.MountedTool is not MillingTool mounted)
        {
            issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.ToolChange,
                MillingSafetyRemedy.ChangeTool));
            return;
        }

        if (mounted.Kind != required.Kind
            || Math.Abs(mounted.Diameter - required.Diameter) > MillingGeometry.Tolerance)
        {
            issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.ToolChange,
                MillingSafetyRemedy.ChangeTool));
        }
    }

    private static void AddAirRunIssues(MillingSafetyContext context, MillingSafetyPhase phase,
                                        List<MillingSafetyIssue> issues)
    {
        if (phase == MillingSafetyPhase.Cut && !context.AirRunDone)
        {
            issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.AirRun,
                MillingSafetyRemedy.RunAir));
        }
    }

    private static void AddSpindleIssues(MillingSafetyContext context, MillingSafetyPhase phase,
                                         List<MillingSafetyIssue> issues)
    {
        if (phase == MillingSafetyPhase.Cut)
        {
            bool missingRpm = context.Job.Operations.Count > 0
                && context.Job.Operations[0].Parameters.SpindleRpm <= 0;

            if (context.Job.SpindleControl == MillingSpindleControl.Manual && !context.SpindleOn)
            {
                issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Spindle,
                    MillingSafetyRemedy.ConfirmSpindle));
            }
            else if (context.Job.SpindleControl == MillingSpindleControl.Program && missingRpm)
            {
                issues.Add(MillingSafetyIssue.Blocking(MillingSafetyGate.Spindle,
                    MillingSafetyRemedy.ConfirmSpindle));
            }

            return;
        }

        if (context.Job.SpindleControl == MillingSpindleControl.Manual && context.SpindleOn)
        {
            issues.Add(MillingSafetyIssue.Warning(MillingSafetyGate.Spindle,
                MillingSafetyRemedy.TurnOffSpindle));
        }
    }
}
