/*
 * LatheMaterial.cs - part of ioSender Core library
 *
 * What is left of the bar after the cuts taken so far: the outline of its upper half and the hole it
 * leaves, which is what the console draws.
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// The material as it stands: the outside it has been brought down to, and the bore it has been
/// opened out to.
/// </summary>
/// <remarks>
/// <para>
/// The outline is the boundary of the <b>upper half</b> only — the section a turner reads a drawing
/// by — listed from the chuck end to the free end (<b>ascending Z</b>). The view mirrors the half
/// about the axis to draw the bar, which is why the two ends of the list are the two faces of the
/// work. The bore is listed the same way, and empty while the bar is solid.
/// </para>
/// <para>
/// Everything is a <b>diameter</b>, as it is throughout the lathe code, so the numbers here are the
/// numbers on the operator's drawing and on the DRO.
/// </para>
/// </remarks>
public sealed record LatheMaterial
{
    /// <summary>The bar this material was cut from, so a picture can draw the jaws around it.</summary>
    public required LatheStock Stock { get; init; }

    /// <summary>The outside, upper half, ascending Z — chuck end first, the free face last.</summary>
    public required IReadOnlyList<LatheProfilePoint> Profile { get; init; }

    /// <summary>The bore, upper half, ascending Z, or empty while the work is solid.</summary>
    public IReadOnlyList<LatheProfilePoint> Bore { get; init; } = [];

    /// <summary>No material at all — the console before a bar is added.</summary>
    public static LatheMaterial None { get; } = new() { Stock = LatheStock.None, Profile = [] };

    /// <summary>Whether there is a bar to draw and to cut.</summary>
    public bool IsUsable => Stock.IsUsable && Profile.Count >= 2;

    /// <summary>The chuck-side end of what is left (the first profile point).</summary>
    public double BackZ => Profile.Count > 0 ? Profile[0].Z : Stock.BackZ;

    /// <summary>The free end of what is left — where the last facing pass left the face.</summary>
    public double FreeZ => Profile.Count > 0 ? Profile[^1].Z : Stock.FreeZ;

    /// <summary>The widest diameter anywhere in the material, so a picture can frame it.</summary>
    public double MaxDiameter
    {
        get
        {
            double widest = 0;

            foreach (LatheProfilePoint point in Profile)
                widest = Math.Max(widest, Math.Abs(point.Diameter));

            return widest;
        }
    }

    /// <summary>The outside diameter of the work at <paramref name="z"/>, held flat outside it.</summary>
    public double DiameterAt(double z) => LatheProfileMath.At(Profile, z);

    /// <summary>The bar as it comes off the rack: a plain cylinder of the stock's size.</summary>
    public static LatheMaterial From(LatheStock stock) => stock.IsUsable
        ? new LatheMaterial
        {
            Stock = stock,
            Profile = [new(stock.BackZ, stock.Diameter), new(stock.FreeZ, stock.Diameter)],
        }
        : None;
}
