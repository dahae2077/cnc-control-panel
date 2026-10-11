/*
 * ILatheSceneBuilder.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// Builds the lathe console's machine view: the bar, the cuts taken off it, the line the chosen
/// action aims at, and the machine around it.
/// </summary>
/// <remarks>
/// Pure, like the generator and the material builder it is built on: the same stock and the same steps
/// always draw the same picture, so the console's promise — what is on screen is what will run — holds
/// for the machine view exactly as it did for the wizard's drawing.
/// </remarks>
public interface ILatheSceneBuilder
{
    /// <summary>Builds the picture of one moment of a lathe job.</summary>
    /// <param name="stock">The bar as it is chucked, or <see cref="LatheStock.None"/> before one is added.</param>
    /// <param name="taken">The steps that have already been taken off the bar, in the order they were.</param>
    /// <param name="action">The cut the palette is set to, or null when it cuts nothing.</param>
    /// <param name="parameters">The sizes, feeds and spindle the steps share, in millimetres.</param>
    /// <param name="tool">Where the controller says the tool stands, or null before it has said.</param>
    /// <param name="travel">How far the machine's slides go, or <see cref="LatheTravel.None"/>.</param>
    LatheScene Build(LatheStock stock, IReadOnlyList<LatheStep> taken, LatheOperation? action,
                     LatheParameters parameters, LatheTool? tool, LatheTravel travel);
}
