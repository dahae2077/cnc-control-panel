/*
 * MillingProfileView.cs - part of ioSender App (WPF)
 *
 * Draws one step of the milling wizard's picture, to read: the block from above with that step's
 * toolpath on it, and the same block from the front with the material it has taken off. The step cards
 * use it.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Media;
using GrblPilot.Core.Milling;

namespace GrblPilot.Wpf.App.Features.Milling;

/// <summary>
/// One step of the cut, drawn to read: both views of the block, the toolpaths and the cut as they stand
/// after that step.
/// </summary>
/// <remarks>
/// The read-only half of the wizard's drawing — what each card of the step manual draws. The large view
/// is <see cref="MillingDrawingPanel"/>, which draws the same picture and adds an editable box on every
/// dimension line; both go through <see cref="MillingRenderer"/>, so the series and the big view cannot
/// drift apart.
/// </remarks>
public sealed class MillingProfileView : FrameworkElement
{
    /// <summary>The whole picture; the control draws one of its steps.</summary>
    public static readonly DependencyProperty PreviewProperty = DependencyProperty.Register(
        nameof(Preview), typeof(MillingPreview), typeof(MillingProfileView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Which step of <see cref="Preview"/> to draw.</summary>
    public static readonly DependencyProperty StageIndexProperty = DependencyProperty.Register(
        nameof(StageIndex), typeof(int), typeof(MillingProfileView),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Whether to fill the box across instead of keeping the block's own proportions.</summary>
    public static readonly DependencyProperty StretchProperty = DependencyProperty.Register(
        nameof(Stretch), typeof(bool), typeof(MillingProfileView),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public MillingPreview? Preview
    {
        get => (MillingPreview?)GetValue(PreviewProperty);
        set => SetValue(PreviewProperty, value);
    }

    public int StageIndex
    {
        get => (int)GetValue(StageIndexProperty);
        set => SetValue(StageIndexProperty, value);
    }

    public bool Stretch
    {
        get => (bool)GetValue(StretchProperty);
        set => SetValue(StretchProperty, value);
    }

    public MillingProfileView() => ClipToBounds = true;

    /// <inheritdoc />
    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);

        var area = new Rect(RenderSize);

        if (area.Width <= 1 || area.Height <= 1)
            return;

        MillingRenderer.DrawPaper(context, area);

        if (Preview is not { IsValid: true } preview || preview.Stages.Count == 0)
            return;

        if (MillingRenderer.Frame.TryFrame(preview, area, out MillingRenderer.Frame frame, Stretch))
            MillingRenderer.DrawScene(context, preview, StageIndex, frame);
    }
}
