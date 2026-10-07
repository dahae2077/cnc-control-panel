/*
 * WorkZeroCommand.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

using System.Globalization;

namespace GrblPilot.Core.Probing;

/// <summary>
/// The line that turns a probed point into a work zero.
/// </summary>
/// <remarks>
/// <para>
/// <c>G10 L20 P&lt;n&gt; &lt;axis&gt;&lt;value&gt;</c> says "the machine standing here reads as this".
/// After a touch-off the tool is standing on the probed surface, so the value is what that surface
/// should read: the plate's thickness for a touch plate under the tool, the stylus' radius for an edge
/// finder against a face, zero for a surface that <em>is</em> the work zero.
/// </para>
/// <para>
/// <c>P0</c> is the coordinate system the operator is working in — the sender does not get to pick one
/// behind their back.
/// </para>
/// </remarks>
public static class WorkZeroCommand
{
    /// <summary>The active work coordinate system, which is what a probe's result belongs to.</summary>
    public const int ActiveCoordinateSystem = 0;

    /// <summary>
    /// The line to send — for example <c>G10 L20 P0 Z10</c> after probing <c>-Z</c> through a 10 mm
    /// plate, leaving the work's top face reading zero.
    /// </summary>
    public static string Build(ProbeDirection direction, double reading,
                               int coordinateSystem = ActiveCoordinateSystem) =>
        string.Create(CultureInfo.InvariantCulture,
            $"G10 L20 P{coordinateSystem} {direction.Axis()}{reading:0.####}");
}
