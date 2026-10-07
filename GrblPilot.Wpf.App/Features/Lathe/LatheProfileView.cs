/*
 * LatheProfileView.cs - part of ioSender App (WPF)
 *
 * Draws one step of the lathe wizard's picture, to read: the material of that pass, the size it is
 * heading for, and the tool. The step cards use it.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Media;
using GrblPilot.Core.Lathe;

namespace GrblPilot.Wpf.App.Features.Lathe;

/// <summary>
/// One step of the cut, drawn to read: the bar seen from the side and mirrored about its axis, with the
/// material that pass leaves, the finished size dashed over it, and the tool.
/// </summary>
/// <remarks>
/// The read-only half of the wizard's picture — what each card of the step manual draws. The large view
/// is <see cref="LatheDrawingPanel"/>, which draws the same picture and adds an editable box on every
/// dimension line; both go through <see cref="LatheRenderer"/>, so the series and the big view cannot
/// drift apart.
/// </remarks>
public sealed class LatheProfileView : FrameworkElement
{
    /// <summary>The whole picture; the control draws one of its steps.</summary>
    public static readonly DependencyProperty PreviewProperty = DependencyProperty.Register(
        nameof(Preview), typeof(LathePreview), typeof(LatheProfileView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Which step of <see cref="Preview"/> to draw.</summary>
    public static readonly DependencyProperty StageIndexProperty = DependencyProperty.Register(
        nameof(StageIndex), typeof(int), typeof(LatheProfileView),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Whether to fill the box on both axes instead of keeping the part's own proportions.</summary>
    public static readonly DependencyProperty StretchProperty = DependencyProperty.Register(
        nameof(Stretch), typeof(bool), typeof(LatheProfileView),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public LathePreview? Preview
    {
        get => (LathePreview?)GetValue(PreviewProperty);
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

    public LatheProfileView() => ClipToBounds = true;

    /// <inheritdoc />
    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);

        var area = new Rect(RenderSize);

        if (area.Width <= 1 || area.Height <= 1)
            return;

        LatheRenderer.DrawPaper(context, area);

        if (Preview is not { IsValid: true } preview || preview.Stages.Count == 0)
            return;

        LathePreviewStage stage = preview.Stages[Math.Clamp(StageIndex, 0, preview.Stages.Count - 1)];

        if (LatheRenderer.Frame.TryFrame(preview, area, dimensions: false, Stretch, out LatheRenderer.Frame frame))
            LatheRenderer.DrawScene(context, area, preview, stage, frame);
    }
}
