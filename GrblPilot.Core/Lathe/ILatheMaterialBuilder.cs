/*
 * ILatheMaterialBuilder.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// Cuts material away: what a bar looks like after an operation has been taken off it.
/// </summary>
/// <remarks>
/// Pure, like the program generator it stands beside: the same bar and the same operation always
/// leave the same material, so the picture cannot show a cut the program would not make. The console
/// is what decides <em>when</em> a cut is taken — a step that has run, not a step that was typed.
/// </remarks>
public interface ILatheMaterialBuilder
{
    /// <summary>The bar as it is chucked: a plain cylinder of the stock's size.</summary>
    /// <param name="stock">The material that was set up.</param>
    LatheMaterial From(LatheStock stock);

    /// <summary>Makes one step's cut, or hands the material back when the step cuts nothing.</summary>
    /// <param name="material">What is left of the bar.</param>
    /// <param name="step">The step that was taken — a move, the spindle or a note leaves it alone.</param>
    /// <param name="settings">The sizes, feeds and spindle every step shares.</param>
    LatheMaterial Apply(LatheMaterial material, LatheStep step, LatheParameters settings);

    /// <summary>Makes one operation's cut, with the sizes the operation reads.</summary>
    /// <param name="material">What is left of the bar.</param>
    /// <param name="operation">The cut to take.</param>
    /// <param name="parameters">The sizes to take it with, in millimetres.</param>
    LatheMaterial Apply(LatheMaterial material, LatheOperation operation, LatheParameters parameters);
}
