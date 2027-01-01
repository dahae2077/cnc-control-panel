/*
 * GCodeSyntaxColorizer.cs - part of GrblPilot App (WPF)
 *
 * AvalonEdit syntax highlighter backed by the Core lossless GCodeSyntaxHighlighter.
 * Reuses the exact same theme brush keys as MdiInput so MDI and the NC editor match.
 */

using System.Windows;
using System.Windows.Media;
using GrblPilot.Core.GCode.Editing;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace GrblPilot.App.Controls;

/// <summary>
/// Colors each visible AvalonEdit line using <see cref="GCodeSyntaxHighlighter"/> and the app's
/// dynamic theme brushes.
/// </summary>
public sealed class GCodeSyntaxColorizer : DocumentColorizingTransformer
{
    private readonly FrameworkElement _resourceOwner;
    private readonly Dictionary<GCodeSyntaxKind, Brush> _brushCache = new();
    private Brush? _dimBrush;

    /// <summary>1-based line the machine has reached (0 when idle/nothing executed).</summary>
    public int ExecutedLine { get; set; }

    /// <summary>True while a job is running so past lines are dimmed.</summary>
    public bool DimExecutedLines { get; set; }

    public GCodeSyntaxColorizer(FrameworkElement resourceOwner)
    {
        _resourceOwner = resourceOwner;
    }

    /// <summary>Clears cached brushes (call after a theme switch).</summary>
    public void InvalidateThemeBrushes()
    {
        _brushCache.Clear();
        _dimBrush = null;
    }

    protected override void ColorizeLine(DocumentLine line)
    {
        if (line.Length == 0)
            return;

        int lineNumber = line.LineNumber;
        if (DimExecutedLines && ExecutedLine > 0 && lineNumber < ExecutedLine)
        {
            Brush dim = GetDimBrush();
            ChangeLinePart(line.Offset, line.EndOffset, element =>
            {
                element.TextRunProperties.SetForegroundBrush(dim);
            });
            return;
        }

        string text = CurrentContext.Document.GetText(line);
        IReadOnlyList<GCodeSyntaxSpan> spans = GCodeSyntaxHighlighter.Tokenize(text);

        int lineOffset = line.Offset;
        foreach (GCodeSyntaxSpan span in spans)
        {
            if (span.Kind == GCodeSyntaxKind.Plain || span.Length <= 0)
                continue;

            Brush brush = GetBrush(span.Kind);
            int start = lineOffset + span.Start;
            int end = start + span.Length;

            ChangeLinePart(start, end, element =>
            {
                element.TextRunProperties.SetForegroundBrush(brush);
            });
        }
    }

    private Brush GetBrush(GCodeSyntaxKind kind)
    {
        if (_brushCache.TryGetValue(kind, out Brush? cached))
            return cached;

        string key = MdiInput.BrushResourceKeyFor(kind);
        Brush resolved = (_resourceOwner.TryFindResource(key) as Brush)
                         ?? (_resourceOwner.TryFindResource("AppTextPrimaryBrush") as Brush)
                         ?? Brushes.LightGray;

        _brushCache[kind] = resolved;
        return resolved;
    }

    private Brush GetDimBrush()
    {
        if (_dimBrush is not null)
            return _dimBrush;

        _dimBrush = (_resourceOwner.TryFindResource("AppTextMutedBrush") as Brush) ?? Brushes.Gray;
        return _dimBrush;
    }
}
