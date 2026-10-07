/*
 * ProbeDirections.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

using System.Globalization;

namespace GrblPilot.Core.Probing;

/// <summary>
/// The six <see cref="ProbeDirection"/>s as an axis letter, a sign, the code the pad shows, and back.
/// </summary>
public static class ProbeDirections
{
    /// <summary>Every direction, in the order the pad lays them out.</summary>
    public static readonly IReadOnlyList<ProbeDirection> All =
    [
        ProbeDirection.XPlus, ProbeDirection.XMinus,
        ProbeDirection.YPlus, ProbeDirection.YMinus,
        ProbeDirection.ZPlus, ProbeDirection.ZMinus,
    ];

    /// <summary>The axis the probe travels along.</summary>
    public static char Axis(this ProbeDirection direction) => direction switch
    {
        ProbeDirection.XPlus or ProbeDirection.XMinus => 'X',
        ProbeDirection.YPlus or ProbeDirection.YMinus => 'Y',
        _ => 'Z',
    };

    /// <summary>Which way along that axis: +1 or −1.</summary>
    public static int Sign(this ProbeDirection direction) =>
        direction is ProbeDirection.XPlus or ProbeDirection.YPlus or ProbeDirection.ZPlus ? 1 : -1;

    /// <summary>The two-character code the pad labels the direction with — <c>+X</c>, <c>-Z</c>, ….</summary>
    public static string Code(this ProbeDirection direction) =>
        (Sign(direction) > 0 ? "+" : "-") + Axis(direction);

    /// <summary>The code back to a direction, or <c>null</c> when it is not one of the six.</summary>
    public static ProbeDirection? FromCode(string? code)
    {
        if (code is null)
            return null;

        foreach (ProbeDirection direction in All)
        {
            if (string.Equals(direction.Code(), code, StringComparison.OrdinalIgnoreCase))
                return direction;
        }

        return null;
    }

    /// <summary>
    /// The axis word a probe line carries — <c>Z-10</c> for a 10 mm travel along <c>-Z</c>. The value is
    /// the signed travel, so this is also how a positive distance becomes a direction.
    /// </summary>
    public static string AxisWord(this ProbeDirection direction, double distance) =>
        Axis(direction).ToString() +
        (direction.Sign() * Math.Abs(distance)).ToString("0.###", CultureInfo.InvariantCulture);
}
