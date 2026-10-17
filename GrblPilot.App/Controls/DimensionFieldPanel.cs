/*
 * DimensionFieldPanel.cs - part of ioSender App (WPF)
 *
 * The part the lathe and milling wizards share: a panel whose children are editable boxes pinned to
 * dimension lines — measured at a fixed room, arranged where the drawing put them, and hidden when the
 * current operation draws no such dimension.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using GrblPilot.UI.Controls;

namespace GrblPilot.App.Controls;

/// <summary>
/// Draws a wizard's large view and puts an editable box on each dimension line it draws.
/// </summary>
/// <remarks>
/// <para>
/// A panel rather than a plain drawing because the boxes have to sit <b>on</b> the drawing: this is the
/// one place that knows both the pixels and the millimetres, so it is what can put a box at the spot its
/// dimension line reached. Each box is an ordinary two-way binding on the value, so the editing rules
/// (commit on Enter or on the box being left — <see cref="CommitOnEnter"/>) are the box's business and
/// not the wizard's.
/// </para>
/// <para>
/// What a wizard has to say itself is only where its boxes land (<see cref="ArrangeBoxes"/>): its renderer's
/// frame is its own business, so it never appears here. Everything else — measuring, placing, hiding, the
/// look of a box — is the same for both wizards, so it lives here once.
/// </para>
/// </remarks>
/// <typeparam name="TField">The wizard's own field view model: one editable number.</typeparam>
public abstract class DimensionFieldPanel<TField> : Panel
    where TField : class, IDimensionField
{
    private const double EditorMaxWidth = 200;

    /// <summary>Room to measure a box in: its label and a fixed-height field, plus the callout's padding.</summary>
    private const double EditorMaxHeight = 40;

    private const double Edge = 2.0;

    private static readonly Brush EditorBackground = Frozen(Color.FromRgb(0x2B, 0x38, 0x46));
    private static readonly Brush EditorBorder = Frozen(Color.FromRgb(0x5F, 0xA8, 0xF0));
    private static readonly Brush EditorLabel = Frozen(Color.FromRgb(0xA8, 0xC6, 0xEC));

    /// <summary>The boxes the drawing carries are observed so the panel re-lays out when one moves.</summary>
    private readonly List<TField> _observed = [];

    protected DimensionFieldPanel() => ClipToBounds = true;

    /// <summary>The boxes to place on the dimension lines.</summary>
    protected abstract IReadOnlyList<TField>? CurrentFields { get; }

    /// <summary>The look of a box — worn in every state, so tapping one cannot move it.</summary>
    protected abstract Style? EditorStyle { get; }

    /// <summary>Place every box on the drawing, or park them all when there is no drawing to place on.</summary>
    protected abstract void ArrangeBoxes(Rect area);

    /// <summary>Metadata callback for the fields and the style: either one rebuilds the boxes.</summary>
    protected static void OnFieldsChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is DimensionFieldPanel<TField> panel)
            panel.RebuildEditors();
    }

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
        ArrangeBoxes(new Rect(finalSize));
        return finalSize;
    }

    /// <summary>
    /// Arranges every box where <paramref name="place"/> puts it, and parks the ones it puts nowhere —
    /// a box whose dimension this operation does not draw, or one whose field has no place on this frame.
    /// </summary>
    protected void ArrangeBoxesWith(Rect area, Func<TField, Size, Rect?> place)
    {
        foreach (UIElement child in Children)
        {
            if (child is not FrameworkElement editor
                || editor.DataContext is not TField field || !field.IsPlaced
                || place(field, editor.DesiredSize) is not { } rect)
            {
                Park(child);
                continue;
            }

            editor.Arrange(Clamp(rect, area));
        }
    }

    /// <summary>
    /// Nothing on the drawing this time: a box takes no room rather than sitting somewhere stale.
    /// </summary>
    protected void ParkEveryBox()
    {
        foreach (UIElement child in Children)
            Park(child);
    }

    /// <summary>
    /// A zero rect, not <see cref="Rect.Empty"/> — arranging against an empty size throws, and the throw
    /// takes the whole page's layout down with it (measured).
    /// </summary>
    private static void Park(UIElement child) => child.Arrange(new Rect(0, 0, 0, 0));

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
    private void RebuildEditors()
    {
        foreach (TField field in _observed)
            field.PropertyChanged -= OnFieldChanged;

        _observed.Clear();
        Children.Clear();

        if (CurrentFields is not { } fields)
            return;

        foreach (TField field in fields)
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
    /// Show only the boxes whose dimension the current operation draws. Collapsed, not merely arranged
    /// to nothing: a box carries its own fixed width, so a zero-sized slot would still leave it 56px
    /// wide and "on screen" (measured).
    /// </summary>
    private void ApplyVisibility()
    {
        foreach (UIElement child in Children)
        {
            if (child is FrameworkElement editor && editor.DataContext is TField field)
                editor.Visibility = field.IsPlaced ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>A box whose dimension moved needs re-placing; its value changes need nothing from here.</summary>
    private void OnFieldChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(IDimensionField.IsPlaced))
            return;

        ApplyVisibility();
        InvalidateArrange();
    }

    /// <summary>
    /// One box: what it measures, then the number. The number is the only editable part, and it is
    /// committed when the operator says so — Enter, or leaving the box. Its whole look comes from
    /// <see cref="EditorStyle"/> rather than from here, so the box cannot end up one size when it is at
    /// rest and another when it has been tapped.
    /// </summary>
    private FrameworkElement EditorFor(TField field)
    {
        var label = new TextBlock
        {
            Text = field.Name,
            Foreground = EditorLabel,
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
        };

        var box = new TextBox { Style = EditorStyle };

        box.SetBinding(TextBox.TextProperty, new Binding(nameof(IDimensionField.Value))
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
