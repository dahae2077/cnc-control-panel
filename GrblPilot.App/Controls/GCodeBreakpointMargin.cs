/*
 * GCodeBreakpointMargin.cs - part of GrblPilot App (WPF)
 *
 * AvalonEdit left gutter margin that draws red dots on lines marked as breakpoints
 * and allows direct touch/click toggling.
 */

using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;

namespace GrblPilot.App.Controls;

public sealed class GCodeBreakpointMargin : AbstractMargin
{
    private const double MarginWidth = 22.0;
    private const double DotRadius = 5.5;

    private readonly Brush _dotBrush;
    private readonly Pen _dotRingPen;
    private readonly Action<int> _onToggleLine;
    private HashSet<int> _breakpoints = [];

    public GCodeBreakpointMargin(Action<int> onToggleLine)
    {
        _onToggleLine = onToggleLine;

        var fill = new SolidColorBrush(Color.FromRgb(0xF4, 0x3F, 0x5E));
        fill.Freeze();
        _dotBrush = fill;

        var ring = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xE4, 0xE6));
        ring.Freeze();
        _dotRingPen = new Pen(ring, 1.0);
        _dotRingPen.Freeze();

        Cursor = Cursors.Hand;
    }

    public void SetBreakpoints(IReadOnlyCollection<int>? lines)
    {
        _breakpoints = lines is { Count: > 0 } ? [.. lines] : [];
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => new(MarginWidth, 0);

    protected override void OnTextViewChanged(TextView? oldTextView, TextView? newTextView)
    {
        if (oldTextView is not null)
            oldTextView.VisualLinesChanged -= OnVisualLinesChanged;

        base.OnTextViewChanged(oldTextView, newTextView);

        if (newTextView is not null)
            newTextView.VisualLinesChanged += OnVisualLinesChanged;

        InvalidateVisual();
    }

    private void OnVisualLinesChanged(object? sender, EventArgs e) => InvalidateVisual();

    protected override void OnRender(DrawingContext drawingContext)
    {
        TextView? textView = TextView;
        if (textView is null || !textView.VisualLinesValid)
            return;

        // Ensure hit-testing works across the entire margin area even with no breakpoints set.
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));

        if (_breakpoints.Count == 0)
            return;

        double centerX = ActualWidth / 2.0;
        foreach (VisualLine line in textView.VisualLines)
        {
            int lineNumber = line.FirstDocumentLine.LineNumber;
            if (!_breakpoints.Contains(lineNumber))
                continue;

            double centerY = line.VisualTop - textView.ScrollOffset.Y + (line.Height / 2.0);
            drawingContext.DrawEllipse(_dotBrush, _dotRingPen, new Point(centerX, centerY), DotRadius, DotRadius);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);

        TextView? textView = TextView;
        if (textView is null || !textView.VisualLinesValid)
            return;

        Point pos = e.GetPosition(textView);
        VisualLine? line = textView.GetVisualLineFromVisualTop(pos.Y + textView.ScrollOffset.Y);
        if (line is null)
            return;

        _onToggleLine(line.FirstDocumentLine.LineNumber);
        e.Handled = true;
    }
}
