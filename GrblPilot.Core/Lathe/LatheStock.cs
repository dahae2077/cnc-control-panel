/*
 * LatheStock.cs - part of ioSender Core library
 *
 * One piece of material as it is set up in the chuck: a diameter and a length. Everything the lathe
 * console draws and cuts starts from this.
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// The bar the operator has chucked: how big it is, and how far it sticks out.
/// </summary>
/// <remarks>
/// <para>
/// A lathe job is one piece of material — there is no nest of parts and no stock to clear around a
/// shape. That is why the material is an object of its own here rather than one more number among the
/// cut's sizes: the console is empty until the operator adds one, and every cut afterwards is taken
/// off <em>this</em> bar.
/// </para>
/// <para>
/// The frame is the program's own: <b>Z0 is the free (right-hand) end</b> of the bar and Z runs
/// negative into the chuck towards <see cref="BackZ"/>; X is a <b>diameter</b> (<c>G7</c>) measured
/// from the spindle axis. The length is how far the bar sticks out of the jaws, which is what the
/// program has to fit in.
/// </para>
/// </remarks>
public readonly record struct LatheStock(double Diameter, double Length)
{
    /// <summary>No material has been set up.</summary>
    public static LatheStock None => default;

    /// <summary>Whether this is a bar that can be drawn and cut.</summary>
    public bool IsUsable => Diameter > 0 && Length > 0;

    /// <summary>The chuck-side end of the bar — the left of the picture, <c>-Length</c>.</summary>
    public double BackZ => -Length;

    /// <summary>The free end of the bar — the set-up face, work <c>Z0</c>.</summary>
    public double FreeZ => 0;
}
