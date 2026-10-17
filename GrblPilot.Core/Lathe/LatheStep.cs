/*
 * LatheStep.cs - part of ioSender Core library
 *
 * One entry of a lathe sequence: a move, a cut, or something said between them.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// One step of a lathe sequence — the button the operator pressed, written down.
/// </summary>
/// <remarks>
/// <para>
/// One record for every kind of step rather than one type per kind: only the fields the step's own
/// <see cref="Type"/> reads are ever looked at (the transpiler is what decides which is which), so a
/// field that does not apply cannot silently change a program. That mirrors <see cref="LatheParameters"/>,
/// which is one record for the same reason.
/// </para>
/// <para>
/// A <b>move</b> carries the target in <see cref="X"/> and <see cref="Z"/>, both optional: a move that
/// names only X changes the diameter without moving along Z, which is what a facing pass does. A
/// <b>cut</b> carries the sizes its operation reads (see <see cref="LatheParameters"/>) and takes the
/// feeds, the clearance and the spindle from the sequence's own settings.
/// </para>
/// </remarks>
public sealed record LatheStep
{
    /// <summary>What the step does.</summary>
    public required LatheStepType Type { get; init; }

    // ── Moves ───────────────────────────────────────────

    /// <summary>Target diameter for a move, or <c>null</c> to leave X where it is (no X word).</summary>
    public double? X { get; init; }

    /// <summary>Target Z for a move, or <c>null</c> to leave Z where it is (no Z word).</summary>
    public double? Z { get; init; }

    // ── The sizes a cut reads ───────────────────────────

    /// <summary>Diameter at the near end (turning), or the bore already there (boring).</summary>
    public double StartDiameter { get; init; }

    /// <summary>Diameter at the far end — different from the start makes a taper (turning).</summary>
    public double EndDiameter { get; init; }

    /// <summary>The size the cut aims at where one number says it (profiling, grooving, boring, thread).</summary>
    public double TargetDiameter { get; init; }

    /// <summary>How far the cut reaches along Z.</summary>
    public double Length { get; init; }

    /// <summary>How much to take off the end face (facing).</summary>
    public double Depth { get; init; }

    /// <summary>How wide the groove is (grooving).</summary>
    public double GrooveWidth { get; init; }

    /// <summary>Thread pitch in millimetres (threading).</summary>
    public double Pitch { get; init; }

    /// <summary>How many passes to cut the thread in (threading).</summary>
    public int ThreadPasses { get; init; }

    // ── Between the cuts ────────────────────────────────

    /// <summary>The tool to change to, as the operator numbers the turret or the post (tool change).</summary>
    public int ToolNumber { get; init; }

    // ── Between the cuts ────────────────────────────────

    /// <summary>Spindle speed for a spindle start, in rpm. Zero follows the sequence's own speed.</summary>
    public double SpindleRpm { get; init; }

    /// <summary>Whether a spindle start turns the work clockwise (M3) rather than anticlockwise (M4).</summary>
    public bool Clockwise { get; init; } = true;

    /// <summary>How long to wait, in seconds (dwell).</summary>
    public double DwellSeconds { get; init; }

    /// <summary>The operator's own words (a comment).</summary>
    public string? Text { get; init; }

    // ── What the step is ────────────────────────────────

    /// <summary>Whether the step is a positioning move rather than a cut.</summary>
    public bool IsMove => Type is LatheStepType.Rapid or LatheStepType.Feed;

    /// <summary>
    /// The cut this step makes, or <c>null</c> when it is not a cut. The one place the two tables are
    /// tied together, so the transpiler never keeps a second list of the operations.
    /// </summary>
    public LatheOperation? Operation => Type switch
    {
        LatheStepType.Facing => LatheOperation.Facing,
        LatheStepType.Turning => LatheOperation.Turning,
        LatheStepType.Profiling => LatheOperation.Profiling,
        LatheStepType.Grooving => LatheOperation.Grooving,
        LatheStepType.Boring => LatheOperation.Boring,
        LatheStepType.Threading => LatheOperation.Threading,
        _ => null,
    };

    /// <summary>
    /// The settings every step shares with this step's own sizes laid over them — what the cut is made
    /// with, and what it is made <em>to</em>. The one place the two records are tied together, so a
    /// caller that reads a step's sizes reads the same ones here.
    /// </summary>
    public LatheParameters Over(LatheParameters settings) => Type switch
    {
        LatheStepType.Facing => settings with { Depth = Depth },
        LatheStepType.Turning => settings with
        {
            StartDiameter = StartDiameter, EndDiameter = EndDiameter, Length = Length,
        },
        LatheStepType.Profiling => settings with { EndDiameter = TargetDiameter, Length = Length },
        LatheStepType.Grooving => settings with
        {
            TargetDiameter = TargetDiameter, Length = Length, GrooveWidth = GrooveWidth,
        },
        LatheStepType.Boring => settings with
        {
            StartDiameter = StartDiameter, TargetDiameter = TargetDiameter, Length = Length,
        },
        LatheStepType.Threading => settings with
        {
            TargetDiameter = TargetDiameter, Pitch = Pitch, Length = Length,
            ThreadPasses = ThreadPasses,
        },
        _ => settings,
    };

    /// <summary>A rapid move to the given target.</summary>
    public static LatheStep Rapid(double? x, double? z) =>
        new() { Type = LatheStepType.Rapid, X = x, Z = z };

    /// <summary>A move at the cutting feed to the given target.</summary>
    public static LatheStep Feed(double? x, double? z) =>
        new() { Type = LatheStepType.Feed, X = x, Z = z };

    /// <summary>Face the end back by <paramref name="depth"/> millimetres.</summary>
    public static LatheStep Facing(double depth) =>
        new() { Type = LatheStepType.Facing, Depth = depth };

    /// <summary>Turn from <paramref name="startDiameter"/> to <paramref name="endDiameter"/> over a length.</summary>
    public static LatheStep Turning(double startDiameter, double endDiameter, double length) =>
        new()
        {
            Type = LatheStepType.Turning,
            StartDiameter = startDiameter, EndDiameter = endDiameter, Length = length,
        };

    /// <summary>Turn a diameter for a length and face the shoulder left standing.</summary>
    public static LatheStep Profiling(double diameter, double length) =>
        new() { Type = LatheStepType.Profiling, TargetDiameter = diameter, Length = length };

    /// <summary>Plunge a groove of the given width, its near wall at <paramref name="length"/>.</summary>
    public static LatheStep Grooving(double targetDiameter, double length, double grooveWidth) =>
        new()
        {
            Type = LatheStepType.Grooving,
            TargetDiameter = targetDiameter, Length = length, GrooveWidth = grooveWidth,
        };

    /// <summary>Open the hole from <paramref name="startDiameter"/> to <paramref name="targetDiameter"/>.</summary>
    public static LatheStep Boring(double startDiameter, double targetDiameter, double length) =>
        new()
        {
            Type = LatheStepType.Boring,
            StartDiameter = startDiameter, TargetDiameter = targetDiameter, Length = length,
        };

    /// <summary>Cut a thread of the given nominal diameter and pitch over a length.</summary>
    public static LatheStep Threading(double diameter, double pitch, double length, int passes) =>
        new()
        {
            Type = LatheStepType.Threading,
            TargetDiameter = diameter, Pitch = pitch, Length = length, ThreadPasses = passes,
        };

    /// <summary>Change to the given tool, with its length offset applied.</summary>
    public static LatheStep ToolChange(int tool) =>
        new() { Type = LatheStepType.ToolChange, ToolNumber = tool };

    /// <summary>Start the spindle; a speed of zero follows the sequence's own.</summary>
    public static LatheStep SpindleOn(double rpm = 0, bool clockwise = true) =>
        new() { Type = LatheStepType.SpindleOn, SpindleRpm = rpm, Clockwise = clockwise };

    /// <summary>Stop the spindle.</summary>
    public static LatheStep SpindleOff() => new() { Type = LatheStepType.SpindleOff };

    /// <summary>Wait where the tool is.</summary>
    public static LatheStep Dwell(double seconds) =>
        new() { Type = LatheStepType.Dwell, DwellSeconds = seconds };

    /// <summary>Write a note into the program.</summary>
    public static LatheStep Comment(string text) =>
        new() { Type = LatheStepType.Comment, Text = text };
}
