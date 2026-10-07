/*
 * LatheTravel.cs - part of ioSender Core library
 *
 * How far a lathe's slides can go, as the controller reports it.
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// The machine's stroke: what the cross slide can reach in X (a diameter) and what the bed can carry
/// the carriage over in Z.
/// </summary>
/// <remarks>
/// <para>
/// Read once per link from the controller's own settings (<c>$130</c> for the cross slide and
/// <c>$132</c> for the bed), through <see cref="GrblPilot.Core.Machine.IMachineState.MaxTravel"/> —
/// the lathe's Z is the bed and its X is the cross slide, which is the same frame the program is
/// written in. Knowing it is what lets the console draw the operator's own machine instead of a
/// generic one: the bed is as long as the bed is, and the carriage tool post is as far off the axis
/// as the cross slide can carry it.
/// </para>
/// <para>
/// Zero means the controller has not said: nothing is drawn to a stroke, and the picture falls back
/// to framing the material alone.
/// </para>
/// </remarks>
public readonly record struct LatheTravel(double Cross, double Bed)
{
    /// <summary>The stroke is not known yet.</summary>
    public static LatheTravel None => default;

    /// <summary>Whether the controller has told us how far the slides go.</summary>
    public bool IsKnown => Cross > 0 || Bed > 0;
}
