/*
 * MillingDrawingPanel.cs - part of ioSender App (WPF)
 *
 * The milling wizard's large view: the block drawn from above and from the front, with an editable box
 * on every dimension line — the operator changes a size where the drawing shows it.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using GrblPilot.Core.Milling;
using GrblPilot.UI.Features.Milling;
using GrblPilot.Wpf.App.Controls;

namespace GrblPilot.Wpf.App.Features.Milling;

/// <summary>
/// Draws the block with its dimensions, and puts an editable box on each of them.
/// </summary>
/// <remarks>
/// <para>
/// A panel rather than a plain drawing because the boxes have to sit <b>on</b> the drawing: this is the
/// one place that knows both the pixels and the millimetres, so it is what can put a box at the spot its
/// dimension line reached — in the plan for a size, in the front view for the depth. Each box is an
/// ordinary two-way binding on the value, so the editing rules (commit on Enter or on the box being left
/// — <see cref="CommitOnEnter"/>) are the box's business and not the wizard's.
/// </para>
/// <para>
/// A size the current operation draws no dimension for is collapsed rather than left where the last
/// operation put it, so the drawing only ever offers what it is about to cut.
/// </para>
/// </remarks>
public sealed class MillingDrawingPanel : Panel
{
    private const double EditorMaxWidth = 200;

    /// <summary>Room to measure a box in: its label and a fixed-height field, plus the callout's padding.</summary>
    private const double EditorMaxHeight = 40;

    private const double Edge = 2.0;

    private static readonly Brush EditorBackground = Frozen(Color.FromRgb(0x2B, 0x38, 0x46));
    private static readonly Brush EditorBorder = Frozen(Color.FromRgb(0x5F, 0xA8, 0xF0));
    private static readonly Brush EditorLabel = Frozen(Color.FromRgb(0xA8, 0xC6, 0xEC));

    /// <summary>The boxes the drawing carries are observed so the panel re-lays out when one moves.</summary>
    private readonly List<MillingFieldViewModel> _observed = [];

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

    public MillingDrawingPanel() => ClipToBounds = true;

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

        if (!MillingRenderer.Frame.TryFrame(preview, area, out MillingRenderer.Frame frame))
            return;

        MillingRenderer.DrawScene(context, preview, StageIndex, frame);
        MillingRenderer.DrawDimensionLines(context, preview, frame);
    }

    // ── The boxes on the dimension lines ────────────────

    /// <summary>The drawing has no natural size: it fills whatever the page gives it.</summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in Children)
            child.Measure(new Size(EditorMaxWidth, EditorMaxHeight));

        return new Size(0, 0);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var area = new Rect(finalSize);
        var framed = false;
        MillingRenderer.Frame frame = default;

        if (Preview is { IsValid: true } preview && preview.Stages.Count > 0
            && MillingRenderer.Frame.TryFrame(preview, area, out frame))
        {
            framed = true;
        }

        foreach (UIElement child in Children)
        {
            if (!framed || child is not FrameworkElement editor
                || editor.DataContext is not MillingFieldViewModel field || !field.IsPlaced)
            {
                // Nothing on the drawing for it: it takes no room rather than sitting somewhere stale.
                // A zero rect, not Rect.Empty: arranging against an empty Size throws.
                child.Arrange(new Rect(0, 0, 0, 0));
                continue;
            }

            editor.Arrange(Clamp(EditorRect(frame, field, editor.DesiredSize), area));
        }

        return finalSize;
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

    /// <summary>Keeps a box inside the drawing, whatever its dimension line ran off to.</summary>
    private static Rect Clamp(Rect rect, Rect area)
    {
        double x = Math.Min(Math.Max(rect.X, area.Left + Edge),
                            Math.Max(area.Right - Edge - rect.Width, area.Left + Edge));
        double y = Math.Min(Math.Max(rect.Y, area.Top + Edge),
                            Math.Max(area.Bottom - Edge - rect.Height, area.Top + Edge));

        return new Rect(x, y, rect.Width, rect.Height);
    }

    /// <summary>Build the boxes the fields ask for: one box per size the drawing can edit.</summary>
    private static void OnFieldsChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is MillingDrawingPanel panel)
            panel.RebuildEditors();
    }

    private void RebuildEditors()
    {
        foreach (MillingFieldViewModel field in _observed)
            field.PropertyChanged -= OnFieldChanged;

        _observed.Clear();
        Children.Clear();

        if (Fields is not { } fields)
            return;

        foreach (MillingFieldViewModel field in fields)
        {
            FrameworkElement editor = EditorFor(field);
            editor.DataContext = field;

            Children.Add(editor);
            field.PropertyChanged += OnFieldChanged;
            _observed.Add(field);
        }

        ApplyVisibility();
        InvalidateMeasure();
    }

    /// <summary>
    /// Show only the boxes whose dimension the current operation draws. Collapsed, not merely arranged to
    /// nothing: a box carries its own fixed width, so a zero-sized slot would still leave it 56px wide and
    /// "on screen".
    /// </summary>
    private void ApplyVisibility()
    {
        foreach (UIElement child in Children)
        {
            if (child is FrameworkElement editor && editor.DataContext is MillingFieldViewModel field)
                editor.Visibility = field.IsPlaced ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>A box whose dimension moved needs re-placing; its value changes need nothing from here.</summary>
    private void OnFieldChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MillingFieldViewModel.IsPlaced))
            return;

        ApplyVisibility();
        InvalidateArrange();
    }

    /// <summary>
    /// One box: what it measures, then the number. The number is the only editable part, and it is
    /// committed when the operator says so — Enter, or leaving the box. Its whole look comes from
    /// <see cref="FieldStyle"/> rather than from here, so the box cannot end up one size when it is at
    /// rest and another when it has been tapped.
    /// </summary>
    private FrameworkElement EditorFor(MillingFieldViewModel field)
    {
        var label = new TextBlock
        {
            Text = field.Name,
            Foreground = EditorLabel,
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
        };

        var box = new TextBox { Style = FieldStyle };

        box.SetBinding(TextBox.TextProperty, new Binding(nameof(MillingFieldViewModel.Value))
        {
            Source = field,
            Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = UpdateSourceTrigger.LostFocus,
        });

        CommitOnEnter.SetEnabled(box, true);
        AutomationProperties.SetAutomationId(box, field.AutomationId);
        AutomationProperties.SetName(box, field.Name);

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(label);
        row.Children.Add(box);

        return new Border
        {
            Background = EditorBackground,
            BorderBrush = EditorBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(5, 2, 5, 2),
            Child = row,
        };
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
