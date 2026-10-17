/*
 * LatheDrawingPanel.cs - part of ioSender App (WPF)
 *
 * The wizard's large view: the finished part drawn to read, with an editable box on every dimension
 * line — the operator changes a size where the drawing shows it.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GrblPilot.Core.Lathe;
using GrblPilot.UI.Features.Lathe;
using GrblPilot.App.Controls;

namespace GrblPilot.App.Features.Lathe;

/// <summary>
/// Draws the finished part with its dimensions, and puts an editable box on each of them.
/// </summary>
/// <remarks>
/// <para>
/// Measuring, placing and hiding the boxes is the shared <see cref="DimensionFieldPanel{TField}"/>; what is
/// the lathe's own is where its picture lands and where a box belongs on it — across the part for a
/// diameter, under it for a length.
/// </para>
/// <para>
/// A box's look and size come from <see cref="FieldStyle"/>, and that is deliberate: a box built from
/// local values (its own colours, no fixed height) kept them only while nothing was happening to it, so
/// tapping one handed it to the theme's focused state — new colours, a new size — and the box moved
/// under the operator's finger. A style that holds in every state is what keeps a box where the drawing
/// put it.
/// </para>
/// <para>
/// A size the current operation draws no dimension for is collapsed rather than left where the last
/// operation put it, so the drawing only ever offers what it is about to cut.
/// </para>
/// </remarks>
public sealed class LatheDrawingPanel : DimensionFieldPanel<LatheFieldViewModel>
{
    /// <summary>The whole picture; the panel draws its finished step.</summary>
    public static readonly DependencyProperty PreviewProperty = DependencyProperty.Register(
        nameof(Preview), typeof(LathePreview), typeof(LatheDrawingPanel),
        new FrameworkPropertyMetadata(null,
            FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsArrange));

    /// <summary>Which step of <see cref="Preview"/> the large view draws — the finished one.</summary>
    public static readonly DependencyProperty StageIndexProperty = DependencyProperty.Register(
        nameof(StageIndex), typeof(int), typeof(LatheDrawingPanel),
        new FrameworkPropertyMetadata(0,
            FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsArrange));

    /// <summary>Whether to fill the box instead of keeping the part's own proportions.</summary>
    public static readonly DependencyProperty StretchProperty = DependencyProperty.Register(
        nameof(Stretch), typeof(bool), typeof(LatheDrawingPanel),
        new FrameworkPropertyMetadata(false,
            FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsArrange));

    /// <summary>The boxes to place on the dimension lines.</summary>
    public static readonly DependencyProperty FieldsProperty = DependencyProperty.Register(
        nameof(Fields), typeof(IReadOnlyList<LatheFieldViewModel>), typeof(LatheDrawingPanel),
        new FrameworkPropertyMetadata(null, OnFieldsChanged));

    /// <summary>The look of a box — worn in every state, so tapping one cannot move it.</summary>
    public static readonly DependencyProperty FieldStyleProperty = DependencyProperty.Register(
        nameof(FieldStyle), typeof(Style), typeof(LatheDrawingPanel),
        new FrameworkPropertyMetadata(null, OnFieldsChanged));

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

    public IReadOnlyList<LatheFieldViewModel>? Fields
    {
        get => (IReadOnlyList<LatheFieldViewModel>?)GetValue(FieldsProperty);
        set => SetValue(FieldsProperty, value);
    }

    public Style? FieldStyle
    {
        get => (Style?)GetValue(FieldStyleProperty);
        set => SetValue(FieldStyleProperty, value);
    }

    protected override IReadOnlyList<LatheFieldViewModel>? CurrentFields => Fields;

    protected override Style? EditorStyle => FieldStyle;

    // ── The picture ─────────────────────────────────────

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

        if (!TryFrame(area, out LatheRenderer.Frame frame))
            return;

        LatheRenderer.DrawScene(context, area, preview, stage, frame);
        LatheRenderer.DrawDimensionLines(context, frame, preview.Dimensions);
    }

    // ── The boxes on the dimension lines ────────────────

    /// <inheritdoc />
    protected override void ArrangeBoxes(Rect area)
    {
        if (!TryFrame(area, out LatheRenderer.Frame frame))
        {
            ParkEveryBox();
            return;
        }

        ArrangeBoxesWith(area, (field, size) => EditorRect(frame, field, size));
    }

    /// <summary>Where the part lands on the panel, or false when there is nothing to draw.</summary>
    private bool TryFrame(Rect area, out LatheRenderer.Frame frame)
    {
        frame = default;

        return Preview is { IsValid: true } preview && preview.Stages.Count > 0
            && LatheRenderer.Frame.TryFrame(preview, area, dimensions: true, Stretch, out frame);
    }

    /// <summary>
    /// Where a box goes: on its own dimension line, the value breaking the line the way a drawing writes
    /// it — across the part for a diameter, under it for a length.
    /// </summary>
    private static Rect EditorRect(LatheRenderer.Frame frame, LatheFieldViewModel field, Size size)
    {
        double x;
        double y;

        if (field.Vertical)
        {
            x = LatheRenderer.DiameterLineX(frame, field.Z) - size.Width / 2.0;
            y = frame.Y(0) - size.Height / 2.0;
        }
        else
        {
            x = (frame.X(field.Z) + frame.X(field.To)) / 2.0 - size.Width / 2.0;
            y = LatheRenderer.LengthLineY(frame) - size.Height / 2.0;
        }

        return new Rect(x, y, size.Width, size.Height);
    }
}
