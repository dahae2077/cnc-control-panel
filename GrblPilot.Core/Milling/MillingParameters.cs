/*
 * MillingParameters.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// What a milling operation is asked to cut, in millimetres.
/// </summary>
/// <remarks>
/// <para>
/// One record for every operation rather than one per operation: the operator sets up the tool, the
/// feeds and the depth the same way whichever pattern is chosen, and an operation simply reads the
/// fields it needs. The generator is what decides which is which, so a field that does not apply cannot
/// silently change a program.
/// </para>
/// <para>
/// Which fields each operation reads: facing and a rectangular pocket read <see cref="Width"/> and
/// <see cref="Height"/>; a round pocket reads <see cref="Diameter"/>; a slot reads
/// <see cref="SlotLength"/> (its width is the tool); a contour reads <see cref="Width"/> and
/// <see cref="Height"/> (the part it runs round the outside of); a drilling reads
/// <see cref="PeckDepth"/> and cuts a hole the size of the tool. The depth, the steps, the tool and the
/// feeds are read by all of them.
/// </para>
/// <para>
/// X0 Y0 is the operator's own zero and Z0 the top of the stock. The stepover is given as a percentage
/// of the tool diameter because that is how it is chosen in practice (a fraction of the cutter's
/// width), while the step-down is an absolute depth.
/// </para>
/// </remarks>
public sealed record MillingParameters
{
    /// <summary>Width of the area (facing, rectangular pocket) or the part (contour) along X, in millimetres.</summary>
    public double Width { get; init; } = 100;

    /// <summary>Height of the area (facing, rectangular pocket) or the part (contour) along Y, in millimetres.</summary>
    public double Height { get; init; } = 50;

    /// <summary>Diameter of the hole (round pocket), in millimetres.</summary>
    public double Diameter { get; init; } = 20;

    /// <summary>How long the slot runs along X from the zero, in millimetres.</summary>
    public double SlotLength { get; init; } = 30;

    /// <summary>How deep to cut, in millimetres below the stock's top.</summary>
    public double Depth { get; init; } = 2;

    /// <summary>
    /// How deep one peck goes before the tool comes back out to clear its chips (drilling), in
    /// millimetres. Only drilling reads it.
    /// </summary>
    public double PeckDepth { get; init; } = 2;

    /// <summary>Diameter of the cutter in the spindle, in millimetres.</summary>
    public double ToolDiameter { get; init; } = 6;

    /// <summary>How much to take off in one depth level, in millimetres.</summary>
    public double StepDown { get; init; } = 1;

    /// <summary>Stepover between passes, as a percentage of <see cref="ToolDiameter"/>.</summary>
    public double StepOverPercent { get; init; } = 50;

    /// <summary>Cutting feed, in millimetres per minute.</summary>
    public double FeedRate { get; init; } = 300;

    /// <summary>Feed used while entering the material (plunge, ramp), in millimetres per minute.</summary>
    public double PlungeFeedRate { get; init; } = 100;

    /// <summary>Height the tool clears at between passes, above the stock's top.</summary>
    public double SafeZ { get; init; } = 5;

    /// <summary>
    /// Spindle speed to turn on with the program, in rpm. Zero leaves the spindle alone: the operator
    /// may be running it from the panel, and a program that stops it at the end would be a surprise.
    /// </summary>
    public double SpindleRpm { get; init; }

    /// <summary>Radius of the cutter, in millimetres.</summary>
    public double ToolRadius => ToolDiameter / 2.0;

    /// <summary>Stepover in millimetres, taken from <see cref="StepOverPercent"/>.</summary>
    public double StepOver => ToolDiameter * StepOverPercent / 100.0;
}
