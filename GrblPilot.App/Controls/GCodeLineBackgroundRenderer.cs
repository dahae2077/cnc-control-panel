/*
 * GCodeLineBackgroundRenderer.cs - part of GrblPilot App (WPF)
 *
 * AvalonEdit background renderer for:
 *  - the executing line highlight while a job runs,
 *  - the selected/active line highlight,
 *  - validation diagnostic backgrounds and squiggly underlines.
 */

using System.Windows;
using System.Windows.Media;
using GrblPilot.Core.GCode.Editing;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace GrblPilot.App.Controls;

/// <summary>
/// Draws executing-line highlights, error line tints, and squiggly underlines inside AvalonEdit.
/// </summary>
public sealed class GCodeLineBackgroundRenderer : IBackgroundRenderer
{
    private readonly TextEditor _editor;
    private readonly Brush _errorBackgroundBrush;
    private readonly Pen _errorSquigglyPen;
    private readonly Pen _warningSquigglyPen;
    private readonly Brush _executingRunningBrush;
    private readonly Brush _executingIdleBrush;
    private readonly Brush _executingBarRunningBrush;
    private readonly Brush _executingBarIdleBrush;
    private readonly Brush _activeLineBrush;
    private readonly Brush _activeLineBarBrush;
    private readonly Brush _breakpointLineBrush;
    private readonly Brush _breakpointBarBrush;

    private IReadOnlyList<GCodeDiagnostic> _diagnostics = [];
    private Dictionary<int, List<GCodeDiagnostic>> _diagnosticsByLine = new();
    private HashSet<int> _breakpoints = [];

    public KnownLayer Layer => KnownLayer.Background;

    /// <summary>1-based line the machine has reached (0 when nothing has run).</summary>
    public int ExecutedLine { get; set; }

    /// <summary>True while the controller is actively running a job.</summary>
    public bool IsJobRunning { get; set; }

    /// <summary>1-based line currently selected in read-only mode (0 when none).</summary>
    public int ActiveLine { get; set; }

    public GCodeLineBackgroundRenderer(TextEditor editor)
    {
        _editor = editor;

        _errorBackgroundBrush = CreateFrozenBrush(Color.FromArgb(0x28, 0xEF, 0x44, 0x44));
        _errorSquigglyPen = CreateFrozenPen(Color.FromRgb(0xF8, 0x71, 0x71), 1.4);
        _warningSquigglyPen = CreateFrozenPen(Color.FromRgb(0xFB, 0xBF, 0x24), 1.4);

        _executingRunningBrush = CreateFrozenBrush(Color.FromArgb(0x36, 0x10, 0xB9, 0x81));
        _executingIdleBrush = CreateFrozenBrush(Color.FromArgb(0x24, 0x63, 0x66, 0xF1));
        _executingBarRunningBrush = CreateFrozenBrush(Color.FromRgb(0x34, 0xD3, 0x99));
        _executingBarIdleBrush = CreateFrozenBrush(Color.FromRgb(0x81, 0x8C, 0xF8));

        _activeLineBrush = CreateFrozenBrush(Color.FromArgb(0x2E, 0x81, 0x8C, 0xF8));
        _activeLineBarBrush = CreateFrozenBrush(Color.FromRgb(0x81, 0x8C, 0xF8));

        _breakpointLineBrush = CreateFrozenBrush(Color.FromArgb(0x28, 0xF4, 0x3F, 0x5E));
        _breakpointBarBrush = CreateFrozenBrush(Color.FromRgb(0xF4, 0x3F, 0x5E));
    }

    public void SetBreakpoints(IReadOnlyCollection<int>? lines)
    {
        _breakpoints = lines is { Count: > 0 } ? [.. lines] : [];
    }

    public void SetDiagnostics(IReadOnlyList<GCodeDiagnostic>? diagnostics)
    {
        _diagnostics = diagnostics ?? [];
        var map = new Dictionary<int, List<GCodeDiagnostic>>();
        foreach (GCodeDiagnostic d in _diagnostics)
        {
            if (!map.TryGetValue(d.Line, out List<GCodeDiagnostic>? list))
            {
                list = new List<GCodeDiagnostic>(2);
                map[d.Line] = list;
            }
            list.Add(d);
        }
        _diagnosticsByLine = map;
    }

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        if (_editor.Document is null || !textView.VisualLinesValid)
            return;

        double viewWidth = textView.ActualWidth;
        if (viewWidth <= 0)
            return;

        foreach (VisualLine visualLine in textView.VisualLines)
        {
            int lineNumber = visualLine.FirstDocumentLine.LineNumber;
            double top = visualLine.VisualTop - textView.ScrollOffset.Y;
            double height = visualLine.Height;
            var rowRect = new Rect(0, top, viewWidth, height);

            // 1. Executing line highlight (takes priority over generic active row).
            if (ExecutedLine > 0 && lineNumber == ExecutedLine)
            {
                Brush fill = IsJobRunning ? _executingRunningBrush : _executingIdleBrush;
                drawingContext.DrawRectangle(fill, null, rowRect);
            }
            else if (ActiveLine > 0 && lineNumber == ActiveLine)
            {
                drawingContext.DrawRectangle(_activeLineBrush, null, rowRect);
            }

            // 1b. Breakpoint row highlight & left accent bar.
            if (_breakpoints.Contains(lineNumber))
            {
                drawingContext.DrawRectangle(_breakpointLineBrush, null, rowRect);
                drawingContext.DrawRectangle(_breakpointBarBrush, null, new Rect(0, top, 4, height));
            }

            // 2. Diagnostic tint and squiggly underlines.
            if (!_diagnosticsByLine.TryGetValue(lineNumber, out List<GCodeDiagnostic>? lineDiagnostics))
                continue;

            drawingContext.DrawRectangle(_errorBackgroundBrush, null, rowRect);

            DocumentLine docLine = visualLine.FirstDocumentLine;
            foreach (GCodeDiagnostic diagnostic in lineDiagnostics)
            {
                int startCol = Math.Clamp(diagnostic.StartColumn, 0, docLine.Length);
                int length = Math.Clamp(diagnostic.Length, 1, Math.Max(1, docLine.Length - startCol));
                int startOffset = docLine.Offset + startCol;
                int endOffset = Math.Min(docLine.EndOffset, startOffset + length);

                var segment = new TextSegment
                {
                    StartOffset = startOffset,
                    EndOffset = Math.Max(startOffset, endOffset)
                };

                Pen pen = diagnostic.Severity == GCodeDiagnosticSeverity.Warning
                    ? _warningSquigglyPen
                    : _errorSquigglyPen;

                foreach (Rect rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, segment))
                {
                    double x1 = rect.Left;
                    double x2 = Math.Max(x1 + 8, rect.Right);
                    double y = rect.Bottom - 1.5;
                    DrawSquiggle(drawingContext, pen, x1, x2, y);
                }
            }
        }
    }

    private static void DrawSquiggle(DrawingContext dc, Pen pen, double x1, double x2, double y)
    {
        const double step = 3.0;
        const double amplitude = 1.6;

        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(x1, y), false, false);
            bool up = true;
            for (double x = x1 + step; x <= x2; x += step)
            {
                ctx.LineTo(new Point(x, up ? y - amplitude : y + amplitude), true, false);
                up = !up;
            }
        }
        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Pen CreateFrozenPen(Color color, double thickness)
    {
        var pen = new Pen(CreateFrozenBrush(color), thickness);
        pen.Freeze();
        return pen;
    }
}
