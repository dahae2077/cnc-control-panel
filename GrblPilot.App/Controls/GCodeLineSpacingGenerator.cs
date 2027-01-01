/*
 * GCodeLineSpacingGenerator.cs - part of GrblPilot App (WPF)
 *
 * Adds clean, vertically centered line spacing to every AvalonEdit visual line
 * without modifying the document text, clipboard output, or horizontal alignment.
 */

using System.Windows;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace GrblPilot.App.Controls;

/// <summary>
/// Inserts a zero-width <see cref="TextEmbeddedObject"/> at the end of every visual line with an
/// explicit height and centered baseline so text, carets, line numbers, and row highlights sit
/// symmetrically in the middle of each row.
/// </summary>
public sealed class GCodeLineSpacingGenerator : VisualLineElementGenerator
{
    private readonly double _lineHeight;
    private int _lastEmittedOffset = -1;

    public GCodeLineSpacingGenerator(double lineHeight)
    {
        _lineHeight = lineHeight;
    }

    public override void StartGeneration(ITextRunConstructionContext context)
    {
        base.StartGeneration(context);
        _lastEmittedOffset = -1;
    }

    public override int GetFirstInterestedOffset(int startOffset)
    {
        if (CurrentContext?.Document is not { } document)
            return -1;

        if (startOffset < 0 || startOffset > document.TextLength)
            return -1;

        DocumentLine line = document.GetLineByOffset(startOffset);
        int endOffset = line.EndOffset;
        return endOffset == _lastEmittedOffset ? -1 : endOffset;
    }

    public override VisualLineElement? ConstructElement(int offset)
    {
        if (CurrentContext?.Document is not { } document)
            return null;

        DocumentLine line = document.GetLineByOffset(offset);
        if (offset != line.EndOffset || offset == _lastEmittedOffset)
            return null;

        _lastEmittedOffset = offset;

        double defaultHeight = CurrentContext.TextView.DefaultLineHeight;
        double defaultBaseline = CurrentContext.TextView.DefaultBaseline;
        double targetHeight = Math.Max(_lineHeight, defaultHeight);
        double extraTop = (targetHeight - defaultHeight) * 0.5;
        double centeredBaseline = defaultBaseline + extraTop;

        return new CenteredSpacerElement(targetHeight, centeredBaseline);
    }

    private sealed class CenteredSpacerElement : VisualLineElement
    {
        private readonly double _height;
        private readonly double _baseline;

        public CenteredSpacerElement(double height, double baseline)
            : base(visualLength: 1, documentLength: 0)
        {
            _height = height;
            _baseline = baseline;
        }

        public override TextRun CreateTextRun(int startVisualColumn, ITextRunConstructionContext context)
        {
            return new CenteredSpacerTextRun(_height, _baseline, TextRunProperties);
        }

        public override bool IsWhitespace(int visualColumn) => true;
    }

    private sealed class CenteredSpacerTextRun : TextEmbeddedObject
    {
        private readonly double _height;
        private readonly double _baseline;
        private readonly TextRunProperties _properties;

        public CenteredSpacerTextRun(double height, double baseline, TextRunProperties properties)
        {
            _height = height;
            _baseline = baseline;
            _properties = properties;
        }

        public override CharacterBufferReference CharacterBufferReference => new(string.Empty, 0);
        public override int Length => 1;
        public override TextRunProperties Properties => _properties;
        public override LineBreakCondition BreakBefore => LineBreakCondition.BreakPossible;
        public override LineBreakCondition BreakAfter => LineBreakCondition.BreakPossible;
        public override bool HasFixedSize => true;

        public override TextEmbeddedObjectMetrics Format(double remainingParagraphWidth)
        {
            return new TextEmbeddedObjectMetrics(width: 0, height: _height, baseline: _baseline);
        }

        public override Rect ComputeBoundingBox(bool rightToLeft, bool sideways) => Rect.Empty;

        public override void Draw(DrawingContext drawingContext, Point origin, bool rightToLeft, bool sideways)
        {
            // Intentionally draws nothing; it only shapes the line height and vertical centering.
        }
    }
}
