/*
 * MillingDrawingPanel.cs - part of ioSender App (WPF)
 *
 * The milling wizard's large view: the block drawn from above and from the front, with an editable box
 * on every dimension line — the operator changes a size where the drawing shows it.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GrblPilot.Core.Milling;
using GrblPilot.UI.Features.Milling;
using GrblPilot.App.Controls;

namespace GrblPilot.App.Features.Milling;

/// <summary>
/// Draws the block with its dimensions, and puts an editable box on each of them.
/// </summary>
/// <remarks>
/// <para>
/// Measuring, placing and hiding the boxes is the shared <see cref="DimensionFieldPanel{TField}"/>; what is
/// the milling wizard's own is where its picture lands and where a box belongs on it — in the plan for a
/// size of the work, in the front view for the depth.
/// </para>
/// <para>
/// A size the current operation draws no dimension for is collapsed rather than left where the last
/// operation put it, so the drawing only ever offers what it is about to cut.
/// </para>
/// </remarks>
public sealed class MillingDrawingPanel : DimensionFieldPanel<MillingFieldViewModel>
{
    /// <summary>The whole picture; the panel draws its finished step.</summary>
    public static readonly DependencyProperty PreviewProperty = DependencyProperty.Register(
        nameof(Preview), typeof(MillingPreview), typeof(MillingDrawingPanel),
        new FrameworkPropertyMetadata(null,
            FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsArrange));

    /// <summary>Which step of <see cref="Preview"/> the large view draws — the finished one.</summary>
    public static readonly DependencyProperty StageIndexProperty = DependencyProperty.Register(
        nameof(StageIndex), typeof(int), typeof(MillingDrawingPanel),
        new FrameworkPropertyMetadata(0,
            FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsArrange));

    /// <summary>The boxes to place on the dimension lines.</summary>
    public static readonly DependencyProperty FieldsProperty = DependencyProperty.Register(
        nameof(Fields), typeof(IReadOnlyList<MillingFieldViewModel>), typeof(MillingDrawingPanel),
        new FrameworkPropertyMetadata(null, OnFieldsChanged));

    /// <summary>The look of a box — worn in every state, so tapping one cannot move it.</summary>
    public static readonly DependencyProperty FieldStyleProperty = DependencyProperty.Register(
        nameof(FieldStyle), typeof(Style), typeof(MillingDrawingPanel),
        new FrameworkPropertyMetadata(null, OnFieldsChanged));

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

    public IReadOnlyList<MillingFieldViewModel>? Fields
    {
        get => (IReadOnlyList<MillingFieldViewModel>?)GetValue(FieldsProperty);
        set => SetValue(FieldsProperty, value);
    }

    public Style? FieldStyle
    {
        get => (Style?)GetValue(FieldStyleProperty);
        set => SetValue(FieldStyleProperty, value);
    }

    protected override IReadOnlyList<MillingFieldViewModel>? CurrentFields => Fields;

    protected override Style? EditorStyle => FieldStyle;

    // ── The picture ─────────────────────────────────────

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

        if (!TryFrame(area, out MillingRenderer.Frame frame))
            return;

        MillingRenderer.DrawScene(context, preview, StageIndex, frame);
        MillingRenderer.DrawDimensionLines(context, preview, frame);
    }

    // ── The boxes on the dimension lines ────────────────

    /// <inheritdoc />
    protected override void ArrangeBoxes(Rect area)
    {
        if (!TryFrame(area, out MillingRenderer.Frame frame))
        {
            ParkEveryBox();
            return;
        }

        ArrangeBoxesWith(area, (field, size) => EditorRect(frame, field, size));
    }

    /// <summary>Where the block lands on the panel, or false when there is nothing to draw.</summary>
    private bool TryFrame(Rect area, out MillingRenderer.Frame frame)
    {
        frame = default;

        return Preview is { IsValid: true } preview && preview.Stages.Count > 0
            && MillingRenderer.Frame.TryFrame(preview, area, out frame);
    }

    /// <summary>
    /// Where a box goes: on its own dimension line, the value breaking the line the way a drawing writes
    /// it — in the plan for a size of the work, in the front view for the depth.
    /// </summary>
    private static Rect EditorRect(MillingRenderer.Frame frame, MillingFieldViewModel field, Size size)
    {
        double x;
        double y;

        if (field.View == MillingView.Elevation)
        {
            x = MillingRenderer.ElevationLineX(frame, field.Station, field.Outward) - size.Width / 2.0;
            y = (frame.Z(field.From) + frame.Z(field.To)) / 2.0 - size.Height / 2.0;
        }
        else if (field.Vertical)
        {
            x = MillingRenderer.PlanLineX(frame, field.Station, field.Outward) - size.Width / 2.0;
            y = (frame.Y(field.From) + frame.Y(field.To)) / 2.0 - size.Height / 2.0;
        }
        else
        {
            x = (frame.X(field.From) + frame.X(field.To)) / 2.0 - size.Width / 2.0;
            y = MillingRenderer.PlanLineY(frame, field.Station, field.Outward) - size.Height / 2.0;
        }

        return new Rect(x, y, size.Width, size.Height);
    }
}
