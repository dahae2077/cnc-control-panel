/*
 * LatheTranspiler.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Globalization;

namespace GrblPilot.Core.Lathe;

/// <summary>
/// The console's transpiler: turns the steps the operator pressed into one GCode program.
/// </summary>
/// <remarks>
/// <para>
/// A sequence is one program, not a stack of them, so the frame is stated once
/// (<see cref="ILatheProgramGenerator.Prologue"/>) and each step appends its own motion. Cuts reuse
/// the wizard's own CAM (<see cref="ILatheProgramGenerator.Body"/>), so a step cuts exactly what the
/// wizard would have cut for the same sizes — the console and the wizard share one copy of the
/// schedules.
/// </para>
/// <para>
/// The spindle is the one thing that cannot come from a single opening block: a thread has to hold
/// one speed whatever the sequence's spindle setting is. So a cut that needs the spindle starts it
/// itself, and the block is written only when it <b>changes</b> — a run of turning steps at one speed
/// is one <c>M3</c>, not one each.
/// </para>
/// <para>
/// The program opens with the same comment block the script does (<see cref="LathePreface"/>), and
/// every step reports the lines it wrote (<see cref="LatheStepSpan"/>) — so a step that expands into
/// several passes is still one line in the script and one block here, and the two views can be lined
/// up (<see cref="LatheProgramMap"/>).
/// </para>
/// <para>
/// A step whose sizes cannot be cut (a groove narrower than the tool, a finished size outside the
/// stock) makes the whole program invalid with that step's reason, rather than writing a half
/// program that would run: the console shows the reason and refuses to load it.
/// </para>
/// </remarks>
public sealed class LatheTranspiler : ILatheTranspiler
{
    /// <summary>Digits kept when a value is written out; Grbl resolves finer than this.</summary>
    private const string NumberFormat = "0.###";

    private readonly ILatheProgramGenerator _generator;

    /// <summary>Builds a transpiler on the CAM that cuts each step.</summary>
    public LatheTranspiler(ILatheProgramGenerator generator) =>
        _generator = generator ?? throw new ArgumentNullException(nameof(generator));

    /// <inheritdoc />
    public LatheProgram Transpile(LatheSequence sequence)
    {
        ArgumentNullException.ThrowIfNull(sequence);

        if (sequence.IsEmpty)
            return LatheProgram.Valid([], 0, 0);

        LatheParameters settings = sequence.Settings;
        var lines = new List<string>();

        lines.AddRange(_generator.Prologue(LathePreface.GCode(sequence.Steps.Count), settings));

        // The spindle block in force, so a run of cuts at one speed writes one M3.
        string? spindle = null;
        var spans = new List<LatheStepSpan>(sequence.Steps.Count);
        int passes = 0;
        double finalDiameter = 0;

        foreach (LatheStep step in sequence.Steps)
        {
            int start = lines.Count;
            LatheError error = Append(lines, step, settings, ref spindle, ref passes, ref finalDiameter);

            if (error != LatheError.None)
                return LatheProgram.Invalid(error);

            spans.Add(new LatheStepSpan(start, lines.Count - start));
        }

        double safeX = LatheGeometry.SafeOutside(settings, settings.StockDiameter);
        lines.AddRange(_generator.Epilogue(settings, safeX, stopSpindle: spindle is not null));

        return LatheProgram.Valid(lines, passes, finalDiameter, spans);
    }

    /// <summary>
    /// Writes one step's contribution, or reports why it cannot be cut. The spindle in force is
    /// carried across steps so the same speed is not started twice.
    /// </summary>
    private LatheError Append(List<string> lines, LatheStep step, LatheParameters settings,
                              ref string? spindle, ref int cuts, ref double finalDiameter)
    {
        switch (step.Type)
        {
            case LatheStepType.Comment:
                lines.Add(Comment(step.Text));
                return LatheError.None;

            case LatheStepType.SpindleOn:
                StartSpindle(lines, SpindleBlock(settings, step), ref spindle);
                return LatheError.None;

            case LatheStepType.SpindleOff:
                lines.Add("M5");
                spindle = null;
                return LatheError.None;

            case LatheStepType.Dwell:
                lines.Add($"G4 P{N(step.DwellSeconds)}");
                return LatheError.None;

            case LatheStepType.Rapid:
                lines.Add($"G0{Axes(step)}");
                return LatheError.None;

            case LatheStepType.ToolChange:
                AppendToolChange(lines, step, settings, ref spindle);
                return LatheError.None;

            case LatheStepType.Feed:
                lines.Add($"G1{Axes(step)} F{N(settings.FeedRate)}");
                return LatheError.None;

            default:
                return AppendCut(lines, step, settings, ref spindle, ref cuts, ref finalDiameter);
        }
    }

    /// <summary>Writes a cut: the spindle it needs, then the motion the wizard's CAM makes for it.</summary>
    private LatheError AppendCut(List<string> lines, LatheStep step, LatheParameters settings,
                                 ref string? spindle, ref int cuts, ref double finalDiameter)
    {
        LatheOperation operation = step.Operation!.Value;
        LatheParameters parameters = Merge(settings, step);

        // A thread holds one speed whatever the sequence's spindle mode says: the feed is locked to
        // the spindle, so a speed that followed the diameter would change the pitch mid-cut.
        bool fixedSpeed = operation == LatheOperation.Threading;

        IReadOnlyList<string> start = _generator.SpindleStart(parameters, fixedSpeed);

        if (start.Count > 0)
            StartSpindle(lines, start[0], ref spindle);

        LatheProgram body = _generator.Body(operation, parameters);

        if (!body.IsValid)
            return body.Error;

        lines.AddRange(body.Lines);

        cuts += body.Passes;
        finalDiameter = body.FinalDiameter;
        return LatheError.None;
    }

    /// <summary>Overlays a step's own sizes onto the settings every step shares.</summary>
    private static LatheParameters Merge(LatheParameters s, LatheStep step) => step.Type switch
    {
        LatheStepType.Facing => s with { Depth = step.Depth },
        LatheStepType.Turning => s with
        {
            StartDiameter = step.StartDiameter, EndDiameter = step.EndDiameter, Length = step.Length,
        },
        LatheStepType.Profiling => s with { EndDiameter = step.TargetDiameter, Length = step.Length },
        LatheStepType.Grooving => s with
        {
            TargetDiameter = step.TargetDiameter, Length = step.Length, GrooveWidth = step.GrooveWidth,
        },
        LatheStepType.Boring => s with
        {
            StartDiameter = step.StartDiameter, TargetDiameter = step.TargetDiameter,
            Length = step.Length,
        },
        LatheStepType.Threading => s with
        {
            TargetDiameter = step.TargetDiameter, Pitch = step.Pitch, Length = step.Length,
            ThreadPasses = step.ThreadPasses,
        },
        _ => s,
    };

    /// <summary>
    /// A tool change: the cross slide clear of the work first, then the tool, then its length offset.
    /// The spindle counts as stopped afterwards — <c>M6</c> stops it — so the next cut starts its own.
    /// </summary>
    private static void AppendToolChange(List<string> lines, LatheStep step, LatheParameters settings,
                                         ref string? spindle)
    {
        double safeX = LatheGeometry.SafeOutside(settings, settings.StockDiameter);

        lines.Add($"G0 X{N(safeX)}");
        lines.Add($"T{step.ToolNumber} M6");
        lines.Add($"G43 H{step.ToolNumber}");
        spindle = null;
    }

    /// <summary>Writes a spindle block unless the same one is already in force.</summary>
    private static void StartSpindle(List<string> lines, string block, ref string? spindle)
    {
        if (block == spindle)
            return;

        lines.Add(block);
        spindle = block;
    }

    /// <summary>The block a spindle step asks for: its own speed, or the sequence's.</summary>
    private static string SpindleBlock(LatheParameters settings, LatheStep step)
    {
        double rpm = step.SpindleRpm > 0 ? step.SpindleRpm : settings.SpindleRpm;
        return $"{(step.Clockwise ? "M3" : "M4")} S{N(rpm)}";
    }

    /// <summary>The axis words a move names — only the axes it actually sets.</summary>
    private static string Axes(LatheStep step)
    {
        var words = new List<string>(2);

        if (step.X is double x)
            words.Add($"X{N(x)}");

        if (step.Z is double z)
            words.Add($"Z{N(z)}");

        return words.Count == 0 ? string.Empty : " " + string.Join(' ', words);
    }

    /// <summary>A comment the controller will accept: no brackets inside, and never empty.</summary>
    private static string Comment(string? text)
    {
        string cleaned = (text ?? string.Empty).Replace('(', ' ').Replace(')', ' ').Replace('\n', ' ')
            .Replace('\r', ' ').Trim();

        return cleaned.Length == 0 ? "(note)" : $"({cleaned})";
    }

    /// <summary>
    /// A value as it is written into the program: invariant, so the program never picks up the
    /// operator's decimal comma, and never "-0".
    /// </summary>
    private static string N(double value) =>
        (value == 0 ? 0 : value).ToString(NumberFormat, CultureInfo.InvariantCulture);
}
