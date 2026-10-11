/*
 * LatheMachinePanel.cs - part of ioSender App (WPF)
 *
 * The console's machine view: the lathe, the bar in its chuck, what the cuts have left of it, where
 * the tool stands, and how far the machine's own slides reach.
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Media;
using GrblPilot.Core.Lathe;

namespace GrblPilot.App.Features.Lathe;

/// <summary>
/// Draws the machine the job is being done in — the bed, the headstock and the bar in their jaws —
/// from the scene the console builds.
/// </summary>
/// <remarks>
/// <para>
/// A plain drawing rather than a panel of controls: the sizes a cut is judged by are edited on the
/// figure beside it (<see cref="LatheDrawingPanel"/>), which is the one the operator reads a drawing
/// by, while what is here is the machine itself. Two pictures of one job, so the bar can be seen both
/// held and measured.
/// </para>
/// <para>
/// What is drawn comes from <see cref="LatheScene"/>, which the console builds from the same material
/// builder its cuts come from so the picture cannot promise a cut the program would not make. The tool
/// is where the controller last said it was, so the marker cannot disagree with the DRO.
/// </para>
/// </remarks>
public sealed class LatheMachinePanel : FrameworkElement
{
    /// <summary>The whole picture: the machine, the bar in it, and the tool on it.</summary>
    public static readonly DependencyProperty SceneProperty = DependencyProperty.Register(
        nameof(Scene), typeof(LatheScene), typeof(LatheMachinePanel),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public LatheScene? Scene
    {
        get => (LatheScene?)GetValue(SceneProperty);
        set => SetValue(SceneProperty, value);
    }

    /// <summary>
    /// The drawing has no size of its own — it fills the box the page gives it — and it keeps what it
    /// paints inside that box.
    /// </summary>
    public LatheMachinePanel() => ClipToBounds = true;

    /// <inheritdoc />
    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);

        var area = new Rect(RenderSize);

        if (area.Width <= 1 || area.Height <= 1)
            return;

        LatheRenderer.DrawPaper(context, area);

        if (Scene is not { } scene
            || !LatheRenderer.Frame.TryFrame(scene, area, dimensions: true, stretch: false,
                                             out LatheRenderer.Frame frame))
            return;

        // The machine first, so the bar covers the jaws where it is gripped, then the material, the
        // line the chosen cut aims at, and the dimensions it is judged by.
        LatheRenderer.DrawMachine(context, area, scene, frame);
        LatheRenderer.DrawMaterial(context, area, scene, frame);
        LatheRenderer.DrawTarget(context, scene, frame);
        LatheRenderer.DrawDimensionLines(context, frame, scene.Dimensions);
    }
}
