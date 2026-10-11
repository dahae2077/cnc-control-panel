/*
 * LatheParameters.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// What a lathe operation is asked to cut, in millimetres.
/// </summary>
/// <remarks>
/// <para>
/// One record for every operation rather than one per operation: the operator sets the tool, the
/// feeds and the steps up the same way whichever cut is chosen, and an operation simply reads the
/// fields it needs. The generator is what decides which is which, so a field that does not apply
/// cannot silently change a program.
/// </para>
/// <para>
/// Every diameter here is a <b>diameter</b>, not a radius: the wizard programs X in diameter mode
/// (<c>G7</c>) because that is the number a turner reads off a caliper. Z0 is the right-hand end of
/// the stock and the spindle axis is X0, so a cut is made at a negative Z. The step-down is a
/// <b>radial</b> depth of cut — how far the tool moves into the work at one go — which is the number
/// a machinist sets, and it becomes two diameters off the size per pass.
/// </para>
/// <para>
/// Which fields each operation reads: facing reads <see cref="StockDiameter"/>, <see cref="Depth"/>
/// and the step; turning reads <see cref="StockDiameter"/>, <see cref="StartDiameter"/>,
/// <see cref="EndDiameter"/> and <see cref="Length"/>; profiling reads
/// <see cref="StockDiameter"/>, <see cref="EndDiameter"/> and <see cref="Length"/>; grooving reads
/// <see cref="StockDiameter"/>, <see cref="TargetDiameter"/>, <see cref="Length"/>,
/// <see cref="GrooveWidth"/> and <see cref="ToolWidth"/>; boring reads
/// <see cref="StartDiameter"/> (the hole that is already there), <see cref="TargetDiameter"/> and
/// <see cref="Length"/>; threading reads <see cref="TargetDiameter"/> (the thread's nominal size),
/// <see cref="Pitch"/>, <see cref="Length"/> and <see cref="ThreadPasses"/>. The spindle and the
/// feeds are read by all of them.
/// </para>
/// </remarks>
public sealed record LatheParameters
{
    // ── the material ────────────────────────────────────

    /// <summary>Outside diameter of the stock as it is set up, in millimetres.</summary>
    public double StockDiameter { get; init; } = 40;

    /// <summary>
    /// How far the stock sticks out of the jaws, in millimetres — the length of the bar the console
    /// draws in the chuck.
    /// </summary>
    /// <remarks>
    /// The generator never reads this: a program is written from <c>Z0</c> against whatever bar the
    /// operator chucked, so nothing it turns depends on the bar's length. It is here because the
    /// console's picture is of the <em>machine</em>, and a bar has to have a back end to be held in
    /// the chuck — and because the script has to carry it, or a job saved and opened again would
    /// draw a different bar.
    /// </remarks>
    public double StockLength { get; init; } = 60;

    // ── the finished sizes ──────────────────────────────

    /// <summary>
    /// Diameter at the right-hand end of the cut (<c>Z0</c>): the size turning brings the end down to,
    /// and — for boring — the hole that is already drilled.
    /// </summary>
    public double StartDiameter { get; init; } = 20;

    /// <summary>
    /// Diameter at the far end of the cut (<c>Z-Length</c>): the size turning brings that end down to,
    /// and the outside diameter profiling turns the step to. Equal to <see cref="StartDiameter"/> for a
    /// straight cut; different from it for a taper.
    /// </summary>
    public double EndDiameter { get; init; } = 20;

    /// <summary>
    /// The diameter the cut aims at where one number says it: the groove's core (and 0 parts the work
    /// off), the finished bore, and the nominal outside diameter of a thread.
    /// </summary>
    public double TargetDiameter { get; init; } = 30;

    // ── how far the cut reaches ─────────────────────────

    /// <summary>How far the cut reaches along Z, from the right-hand end of the stock, in millimetres.</summary>
    public double Length { get; init; } = 20;

    /// <summary>How much to take off the end face when facing, in millimetres.</summary>
    public double Depth { get; init; } = 1;

    // ── the tool ────────────────────────────────────────

    /// <summary>Width of the grooving tool, in millimetres.</summary>
    public double ToolWidth { get; init; } = 3;

    /// <summary>How much of the groove runs from the near wall to the far wall, in millimetres.</summary>
    public double GrooveWidth { get; init; } = 3;

    /// <summary>Thread pitch, in millimetres.</summary>
    public double Pitch { get; init; } = 1.5;

    /// <summary>How many passes to cut the thread in. The canned cycle works its own out.</summary>
    public int ThreadPasses { get; init; } = 4;

    /// <summary>How much to take off the radius in one pass, in millimetres.</summary>
    public double StepDown { get; init; } = 1;

    // ── feeds and clearance ─────────────────────────────

    /// <summary>Cutting feed, in millimetres per minute.</summary>
    public double FeedRate { get; init; } = 200;

    /// <summary>Feed used while entering the material (a plunge), in millimetres per minute.</summary>
    public double PlungeFeedRate { get; init; } = 50;

    /// <summary>How far the tool clears the work in X (as a radius) and in Z, in millimetres.</summary>
    public double Clearance { get; init; } = 2;

    // ── the spindle ─────────────────────────────────────

    /// <summary>Whether the spindle holds one speed or follows the surface speed.</summary>
    public SpindleSpeedMode SpindleMode { get; init; } = SpindleSpeedMode.FixedSpeed;

    /// <summary>
    /// Speed the spindle holds in <see cref="SpindleSpeedMode.FixedSpeed"/>, in rpm. Zero leaves the
    /// spindle alone: the operator may be running it from the panel, and a program that stops it at
    /// the end would be a surprise. Threading always uses it, whatever the mode.
    /// </summary>
    public double SpindleRpm { get; init; } = 800;

    /// <summary>
    /// Cutting speed the spindle follows in <see cref="SpindleSpeedMode.ConstantSurface"/>, in metres
    /// per minute.
    /// </summary>
    public double SurfaceSpeed { get; init; } = 120;

    /// <summary>
    /// Ceiling for the speed the surface speed asks for, in rpm. A small diameter asks for a high
    /// speed, and without a ceiling the chuck can be spun past what it — or the work holding — is
    /// good for. Zero leaves the ceiling out of the program.
    /// </summary>
    public double MaxRpm { get; init; } = 2000;

    /// <summary>Which block the threading program is written with.</summary>
    public ThreadMethod ThreadMethod { get; init; } = ThreadMethod.CannedCycle;
}
