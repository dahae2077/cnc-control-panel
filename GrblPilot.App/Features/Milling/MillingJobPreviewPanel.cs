/*
 * MillingConsolePreviewPanel.cs - part of ioSender App (WPF)
 *
 * The console's picture, seen from above: the block the operator set up, every shape the job has
 * already been told to cut, the paths it will travel, and the cutter at each step's own diameter.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Media;
using GrblPilot.Core.Milling;

namespace GrblPilot.App.Features.Milling;

/// <summary>
/// Draws a whole milling job from above — the stock, the finished shape of every operation on it,
/// the paths between, and the tool where each step leaves it.
/// </summary>
/// <remarks>
/// <para>
/// The one-screen wizard draws one operation with its dimension boxes (<see cref="MillingDrawingPanel"/>);
/// the console draws the job the conversation has built so far, because that is what the operator is
/// agreeing to: a face pass followed by a pocket is the face's area with the pocket in it, not two
/// pictures the operator has to add up.
/// </para>
/// <para>
/// The tool is drawn at <see cref="MillingStage.ToolDiameter"/> rather than the job's last cutter: the
/// picture is a plan of the program, and a program that changes cutters changes the circle with it.
/// Depth is not shown here — the plan cannot show it, and the console's progress line says
/// <c>Z</c> in millimetres while the cut runs.
/// </para>
/// </remarks>
public sealed class MillingConsolePreviewPanel : FrameworkElement
{
    /// <summary>The job as it stands; invalid until the first operation is accepted.</summary>
    public static readonly DependencyProperty PreviewProperty = DependencyProperty.Register(
        nameof(Preview), typeof(MillingPreview), typeof(MillingConsolePreviewPanel),
        new FrameworkPropertyMetadata(null,
            FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsArrange));

    /// <summary>The block the operator set up — drawn at the operator's own zero, X0 Y0 at its left front.</summary>
    public static readonly DependencyProperty StockProperty = DependencyProperty.Register(
        nameof(Stock), typeof(MillingStock), typeof(MillingConsolePreviewPanel),
        new FrameworkPropertyMetadata(null,
            FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsArrange));

    /// <summary>The room the picture keeps off the panel's edge, in pixels.</summary>
    private const double Pad = 14;

    /// <summary>Builds the panel blank; nothing is drawn until a job is given to it.</summary>
    public MillingConsolePreviewPanel()
    {
        // The cutter is drawn at its own diameter, and a picture must stay inside its card: without
        // this a tool at the end of a pass paints over the title and the state band above it.
        ClipToBounds = true;
    }

    /// <summary>A finished shape: dashed blue, the way the drawing on the wizard's page writes it.</summary>
    private static readonly Pen FeaturePen =
        Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x5F, 0xA8, 0xF0)), 1.6) { DashStyle = DashStyles.Dash });

    /// <summary>The paths the program travels: the same blue, thinner, so the shape still leads.</summary>
    private static readonly Pen PathPen =
        Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x3D, 0x63, 0x88)), 1.0));

    /// <summary>The cutter, at the step it belongs to.</summary>
    private static readonly Pen ToolPen =
        Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0xF2, 0xA0, 0x3C)), 1.6));

    /// <summary>The cutter of the step that has just been taken — the one the operator is watching.</summary>
    private static readonly Pen ToolNowPen =
        Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xC1, 0x6B)), 2.4));

    /// <summary>The job as it stands.</summary>
    public MillingPreview? Preview
    {
        get => (MillingPreview?)GetValue(PreviewProperty);
        set => SetValue(PreviewProperty, value);
    }

    /// <summary>The block the job is cut out of.</summary>
    public MillingStock? Stock
    {
        get => (MillingStock?)GetValue(StockProperty);
        set => SetValue(StockProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);

        var area = new Rect(RenderSize);

        if (area.Width <= 1 || area.Height <= 1)
            return;

        MillingRenderer.DrawPaper(context, area);

        // The stock is drawn as soon as it is known, even before an operation is accepted: the picture
        // is the block the operator is setting up, not a placeholder waiting for a program.
        MillingPreview? preview = Preview is { IsValid: true } candidate && candidate.Stages.Count > 0
            ? candidate
            : null;

        if (!TryFrame(preview, area, out var frame))
            return;

        if (frame.Block.IsEmpty)
            return;

        context.DrawRectangle(MillingRenderer.MaterialBrush, MillingRenderer.MaterialPen, frame.Block);

        if (preview is null)
            return;

        foreach (IReadOnlyList<MillingPoint> feature in Features(preview))
            context.DrawGeometry(null, FeaturePen, frame.Line(feature, closed: true));

        for (int index = 1; index < preview.Stages.Count; index++)
            foreach (IReadOnlyList<MillingPoint> path in preview.Stages[index].Paths)
                context.DrawGeometry(null, PathPen, frame.Line(path));

        for (int index = 1; index < preview.Stages.Count; index++)
        {
            MillingStage stage = preview.Stages[index];

            if (stage.Tool is not { } tool || stage.ToolDiameter <= 0)
                continue;

            double radius = stage.ToolDiameter / 2.0 * frame.Scale;

            context.DrawEllipse(null, index == preview.LastStageIndex ? ToolNowPen : ToolPen,
                frame.Point(tool), radius, radius);
        }
    }

    /// <summary>
    /// What the job will have cut — one outline per operation, in the order they are cut. A single
    /// operation's preview carries no list, so its own outline is the one that is drawn.
    /// </summary>
    private static IReadOnlyList<IReadOnlyList<MillingPoint>> Features(MillingPreview preview) =>
        preview.Features.Count > 0 ? preview.Features : [preview.Feature];

    /// <summary>
    /// Where the block stands on the panel: both the stock and the paths fit, the picture keeps its
    /// proportions, and X0 Y0 is the stock's left front corner.
    /// </summary>
    /// <param name="preview">The job's picture, or null before an operation exists.</param>
    /// <param name="area">The panel's own rectangle.</param>
    /// <param name="frame">Where the millimetres land.</param>
    private bool TryFrame(MillingPreview? preview, Rect area, out Frame frame)
    {
        frame = default;

        double minX = 0;
        double minY = 0;
        double maxX = 0;
        double maxY = 0;

        if (preview is not null)
        {
            minX = Math.Min(0, preview.MinX);
            minY = Math.Min(0, preview.MinY);
            maxX = preview.MaxX;
            maxY = preview.MaxY;
        }

        if (Stock is { IsValid: true } stock)
        {
            maxX = Math.Max(maxX, stock.Width);
            maxY = Math.Max(maxY, stock.Height);
        }

        // The cutter circle reaches a radius past the path it follows, so the frame has to hold the
        // circle as well as the tool's centre line — a 6 mm cutter on a 12 mm block is a third of the
        // picture's width, and drawn at the last pass's end it would leave the panel.
        double toolRadius = preview is null
            ? 0
            : Math.Max(preview.ToolDiameter, preview.Stages.Count > 0
                ? preview.Stages.Max(stage => stage.ToolDiameter)
                : 0) / 2.0;

        minX -= toolRadius;
        minY -= toolRadius;
        maxX += toolRadius;
        maxY += toolRadius;

        double xSpan = maxX - minX;
        double ySpan = maxY - minY;

        if (xSpan <= 0 || ySpan <= 0)
            return false;

        double width = area.Width - Pad - Pad;
        double height = area.Height - Pad - Pad;

        if (width <= 1 || height <= 1)
            return false;

        double scale = Math.Min(width / xSpan, height / ySpan);

        frame = new Frame(scale,
            area.Left + Pad + width / 2.0, area.Top + Pad + height / 2.0,
            (minX + maxX) / 2.0, (minY + maxY) / 2.0,
            Stock is { IsValid: true } block ? new Rect(0, 0, block.Width, block.Height) : Rect.Empty);

        return true;
    }

    /// <summary>Millimetres to pixels, and the stock in the same millimetres.</summary>
    private readonly struct Frame
    {
        private readonly double _centerX;
        private readonly double _centerY;
        private readonly double _midX;
        private readonly double _midY;

        public Frame(double scale, double centerX, double centerY, double midX, double midY, Rect stock)
        {
            Scale = scale;
            _centerX = centerX;
            _centerY = centerY;
            _midX = midX;
            _midY = midY;

            Block = stock.IsEmpty
                ? Rect.Empty
                : new Rect(X(stock.Left), Y(stock.Bottom), stock.Width * scale, stock.Height * scale);
        }

        /// <summary>Pixels per millimetre.</summary>
        public double Scale { get; }

        /// <summary>The stock, on the panel. Empty when no stock has been answered yet.</summary>
        public Rect Block { get; }

        /// <summary>Where a point of the plan lands.</summary>
        public Point Point(MillingPoint point) => new(X(point.X), Y(point.Y));

        /// <summary>A polyline through the given points, in the plan's own order.</summary>
        public Geometry Line(IReadOnlyList<MillingPoint> points, bool closed = false)
        {
            var geometry = new StreamGeometry();

            using (StreamGeometryContext path = geometry.Open())
            {
                if (points.Count > 0)
                {
                    path.BeginFigure(Point(points[0]), true, closed);

                    for (int index = 1; index < points.Count; index++)
                        path.LineTo(Point(points[index]), true, false);
                }
            }

            geometry.Freeze();
            return geometry;
        }

        private double X(double x) => _centerX + (x - _midX) * Scale;

        /// <summary>Y grows up the plan and down the panel, the way a drawing is seen from above.</summary>
        private double Y(double y) => _centerY - (y - _midY) * Scale;
    }

    /// <summary>A pen frozen for the life of the panel — drawing does not own it.</summary>
    private static Pen Freeze(Pen pen)
    {
        pen.Freeze();
        return pen;
    }
}
