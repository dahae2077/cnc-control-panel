/*
 * ControllerToolEntry.cs - part of ioSender Core library
 *
 * One entry of the tool table a controller keeps, in protocol-neutral terms. grblHAL reports its
 * table as [TLB:…] lines on the $# response; this is what they mean to the app.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Protocol;

/// <summary>
/// One entry of the controller's own tool table — what its <c>$#</c> response lists.
/// </summary>
/// <remarks>
/// The table is the controller's storage, not the app's file: a length written with <c>G10 L1</c>
/// lives there across a reset. The Z axis of <see cref="Offset"/> is the tool length — the number a
/// program's <c>G43</c> applies out of the table.
/// </remarks>
public sealed class ControllerToolEntry
{
    /// <summary>Tool number the entry is filed under.</summary>
    public int ToolNumber { get; set; }

    /// <summary>Tool offset, in millimetres, with the Z axis holding the tool length.</summary>
    public Point3D Offset { get; set; }

    /// <summary>Tool diameter in millimetres; 0 when the controller keeps none.</summary>
    public double Diameter { get; set; }

    /// <summary>The controller's own label for the tool; empty when it carries none.</summary>
    public string Description { get; set; } = string.Empty;
}
