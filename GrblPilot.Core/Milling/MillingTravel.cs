/*
 * MillingTravel.cs - part of ioSender Core library
 *
 * How far the machine can move on each axis.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// The machine's travel, in millimetres, with the clearance kept from each end.
/// </summary>
/// <remarks>
/// The values are the controller's maximum travel settings ($130–$132) read by the app. The margin is
/// kept at both ends so a program that reaches its own edge still stops short of a limit switch; it is
/// five millimetres by default, the same clearance the wizard uses for safe Z.
/// </remarks>
public sealed record MillingTravel
{
    /// <summary>Travel along X, in millimetres.</summary>
    public required double X { get; init; }

    /// <summary>Travel along Y, in millimetres.</summary>
    public required double Y { get; init; }

    /// <summary>Travel along Z, in millimetres.</summary>
    public required double Z { get; init; }

    /// <summary>Clearance kept from each end of every axis, in millimetres.</summary>
    public double Margin { get; init; } = 5;
}
