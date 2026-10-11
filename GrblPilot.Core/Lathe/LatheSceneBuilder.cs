/*
 * LatheSceneBuilder.cs - part of ioSender Core library
 *
 * Puts the machine view's picture together: cut the bar with the steps that have been taken, draw the
 * line the chosen action aims at, and hand over the tool and the machine's stroke.
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// The console's picture, assembled from the material builder and the wizard's own preview.
/// </summary>
/// <remarks>
/// <para>
/// The line the chosen action aims at comes from the <b>material builder</b>, not from the preview's
/// own finished outline: the action is taken off the bar that is actually in the chuck, so an action
/// that would remove nothing (a diameter already turned past it) draws no line rather than promising
/// a cut that cannot be made.
/// </para>
/// <para>
/// The dimensions come from the preview builder, which is the only thing that knows which sizes an
/// operation is <em>judged</em> by — the console puts an editable box on each of them.
/// </para>
/// </remarks>
public sealed class LatheSceneBuilder : ILatheSceneBuilder
{
    private readonly ILatheMaterialBuilder _material;
    private readonly ILathePreviewBuilder _preview;

    public LatheSceneBuilder(ILatheMaterialBuilder material, ILathePreviewBuilder preview)
    {
        _material = material ?? throw new ArgumentNullException(nameof(material));
        _preview = preview ?? throw new ArgumentNullException(nameof(preview));
    }

    /// <inheritdoc />
    public LatheScene Build(LatheStock stock, IReadOnlyList<LatheStep> taken, LatheOperation? action,
                            LatheParameters parameters, LatheTool? tool, LatheTravel travel)
    {
        ArgumentNullException.ThrowIfNull(taken);
        ArgumentNullException.ThrowIfNull(parameters);

        LatheMaterial material = From(stock, taken, parameters);

        if (action is not LatheOperation cut || !material.IsUsable)
        {
            return new LatheScene { Material = material, Tool = tool, Travel = travel };
        }

        LatheMaterial target = _material.Apply(material, cut, parameters);
        LathePreview preview = _preview.Build(cut, parameters);

        return new LatheScene
        {
            Material = material,
            Target = target.IsUsable && !Same(material, target) ? target.Profile : [],
            Dimensions = preview.IsValid ? Placed(preview.Dimensions, material) : [],
            Tool = tool,
            Travel = travel,
        };
    }

    /// <summary>
    /// The action's measurements, with the bar's own diameter moved to the back of the bar that is
    /// actually in the chuck.
    /// </summary>
    /// <remarks>
    /// The preview measures the stock at the back of the strip it draws, which is the cut's own length
    /// plus an allowance for holding the work — not the operator's bar. Every other measurement is a
    /// station on the work itself (Z0, the far end of the cut, the walls of a groove), so those are left
    /// where the preview puts them.
    /// </remarks>
    private static IReadOnlyList<LatheDimension> Placed(IReadOnlyList<LatheDimension> dimensions,
                                                       LatheMaterial material)
    {
        var placed = new List<LatheDimension>(dimensions.Count);

        foreach (LatheDimension dimension in dimensions)
        {
            placed.Add(dimension.Field == LatheField.StockDiameter
                ? dimension with { Z = material.BackZ }
                : dimension);
        }

        return placed;
    }

    /// <summary>The bar after every step that has been taken off it.</summary>
    private LatheMaterial From(LatheStock stock, IReadOnlyList<LatheStep> taken, LatheParameters s)
    {
        LatheMaterial material = _material.From(stock);

        if (!material.IsUsable)
            return material;

        foreach (LatheStep step in taken)
            material = _material.Apply(material, step, s);

        return material;
    }

    /// <summary>Whether a cut left the bar exactly as it was — nothing to promise, nothing to draw.</summary>
    private static bool Same(LatheMaterial before, LatheMaterial after) =>
        before.FreeZ == after.FreeZ
        && before.BackZ == after.BackZ
        && before.Profile.Count == after.Profile.Count
        && !before.Profile.Where((point, index) => point != after.Profile[index]).Any();
}
