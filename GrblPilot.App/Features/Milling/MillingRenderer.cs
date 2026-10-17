/*
 * MillingRenderer.cs - part of ioSender App (WPF)
 *
 * Draws a milling picture: the block from above with the toolpaths on it, the same block from the front
 * with the cut in it, and the dimension lines an input sits on.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Media;
using GrblPilot.Core.Milling;

namespace GrblPilot.App.Features.Milling;

/// <summary>
/// The one place a milling picture is turned into pixels: the two views, the millimetre-to-pixel mapping
/// they share, the block and the cut, and the dimension lines.
/// </summary>
/// <remarks>
/// <para>
/// Shared by the read-only drawing (the step cards) and the interactive one (the large view, which also
/// hosts an editable box on every dimension line), so the two cannot drift apart.
/// </para>
/// <para>
/// The two views sit one above the other and share the X axis, the way a drawing carries a plan over its
/// front view. The front view is drawn at its own vertical scale rather than the plan's: a 2mm cut on a
/// 100mm part is a hairline at true scale, and the depth is the one thing that view exists to show — the
/// number on its dimension line is what says how deep it really is.
/// </para>
/// </remarks>
internal static class MillingRenderer
{
    // ── The palette (the panels' own colours, moved a shade for a drawing) ──

    public static readonly Brush PaperBrush = Frozen(Color.FromRgb(0x1F, 0x1F, 0x1F));
    public static readonly Brush MaterialBrush = Frozen(Color.FromRgb(0xC2, 0xC2, 0xC2));
    public static readonly Pen MaterialPen = FrozenPen(Color.FromRgb(0xE8, 0xE8, 0xE8), 1.2);
    private static readonly Pen FeaturePen = FrozenDashedPen(Color.FromRgb(0x5F, 0xA8, 0xF0), 1.4);
    private static readonly Pen CutPen = FrozenPen(Color.FromRgb(0x6E, 0x6E, 0x6E), 1.0);
    private static readonly Pen PathPen = FrozenPen(Color.FromRgb(0x5F, 0xA8, 0xF0), 1.3);
    private static readonly Pen OlderPathPen = FrozenPen(Color.FromRgb(0x3D, 0x63, 0x88), 1.0);
    private static readonly Pen ToolPen = FrozenPen(Color.FromRgb(0xF2, 0xA0, 0x3C), 1.5);
    public static readonly Pen DimensionPen = FrozenPen(Color.FromRgb(0x8A, 0x93, 0x9C), 1.0);

    /// <summary>How far a dimension line stands clear of the block, in pixels.</summary>
    public const double LineOffset = 14.0;

    public const double SideRoom = 34.0;
    private const double TopRoom = 12.0;
    public const double BottomRoom = 34.0;

    /// <summary>How much of the drawing's height the plan takes.</summary>
    private const double PlanFraction = 0.62;

    private const double GapFraction = 0.06;

    /// <summary>How much of the front view's height the deepest cut may use.</summary>
    private const double DepthFraction = 0.68;

    private const double TickHalf = 4.0;

    // ── The mapping from millimetres to the box ─────────

    /// <summary>Where a picture is drawn: both views, and the millimetre-to-pixel mapping they share.</summary>
    public readonly struct Frame
    {
        private readonly double _xMid;
        private readonly double _yMid;
        private readonly double _scaleX;
        private readonly double _scaleY;
        private readonly double _planCenterX;
        private readonly double _planCenterY;
        private readonly double _elevTop;
        private readonly double _elevPerMm;
        private readonly double _minX;
        private readonly double _maxX;
        private readonly double _minY;
        private readonly double _maxY;
        private readonly double _depth;

        private Frame(MillingPreview preview, double scaleX, double scaleY, Rect plan, Rect elevation)
        {
            _minX = preview.MinX;
            _maxX = preview.MaxX;
            _minY = preview.MinY;
            _maxY = preview.MaxY;
            _depth = preview.Depth;
            _xMid = (preview.MinX + preview.MaxX) / 2.0;
            _yMid = (preview.MinY + preview.MaxY) / 2.0;
            _scaleX = scaleX;
            _scaleY = scaleY;
            _planCenterX = plan.Left + plan.Width / 2.0;
            _planCenterY = plan.Top + plan.Height / 2.0;
            _elevTop = elevation.Top;
            _elevPerMm = elevation.Height * DepthFraction / preview.Depth;
        }

        /// <summary>Where X lands across both views.</summary>
        public double X(double x) => _planCenterX + (x - _xMid) * _scaleX;

        /// <summary>Where Y lands down the plan.</summary>
        public double Y(double y) => _planCenterY - (y - _yMid) * _scaleY;

        /// <summary>Where the cutting depth lands down the front view: 0 at the top, deeper below.</summary>
        public double Z(double z) => _elevTop - z * _elevPerMm;

        /// <summary>A length in millimetres, as the plan draws it across.</summary>
        internal double Mm(double millimetres) => millimetres * _scaleX;

        internal double XMid => _xMid;

        internal double YMid => _yMid;

        /// <summary>The block, as the plan covers it.</summary>
        public Rect Block => new(X(_minX), Y(_maxY), (_maxX - _minX) * _scaleX, (_maxY - _minY) * _scaleY);

        /// <summary>The block, as the front view covers it — the same X, and the full depth.</summary>
        internal Rect ElevationBlock => new(X(_minX), Z(0), (_maxX - _minX) * _scaleX, Z(-_depth) - Z(0));

        /// <summary>Works out both views' places and the scale, or fails when there is nothing to draw.</summary>
        /// <remarks>
        /// The large view keeps the block's proportions, because a part is not stretched to fill its box;
        /// a step card stretches it across its strip, because a card is far wider than it is tall and the
        /// block would otherwise be a speck in the middle of it. Every card stretches the same way, so the
        /// series still lines up.
        /// </remarks>
        public static bool TryFrame(MillingPreview preview, Rect area, out Frame frame, bool stretch = false)
        {
            frame = default;

            double xSpan = preview.MaxX - preview.MinX;
            double ySpan = preview.MaxY - preview.MinY;

            if (xSpan <= 0 || ySpan <= 0 || preview.Depth <= 0)
                return false;

            var usable = new Rect(area.Left + SideRoom, area.Top + TopRoom,
                area.Width - SideRoom - SideRoom, area.Height - TopRoom - BottomRoom);

            if (usable.Width <= 1 || usable.Height <= 1)
                return false;

            double planHeight = usable.Height * PlanFraction;
            double elevationHeight = usable.Height * (1.0 - PlanFraction - GapFraction);

            if (planHeight <= 1 || elevationHeight <= 1)
                return false;

            double scaleX = usable.Width / xSpan;
            double scaleY = planHeight / ySpan;

            if (!stretch)
            {
                double common = Math.Min(scaleX, scaleY);
                scaleX = common;
                scaleY = common;
            }

            var plan = new Rect(usable.Left, usable.Top, usable.Width, planHeight);
            var elevation = new Rect(usable.Left, usable.Top + planHeight + usable.Height * GapFraction,
                usable.Width, elevationHeight);

            frame = new Frame(preview, scaleX, scaleY, plan, elevation);
            return true;
        }

        /// <summary>A polyline through the given plan points, optionally closed.</summary>
        internal Geometry Polyline(IReadOnlyList<MillingPoint> points, bool closed = false)
        {
            var geometry = new StreamGeometry();

            using (StreamGeometryContext path = geometry.Open())
            {
                if (points.Count > 0)
                {
                    path.BeginFigure(new Point(X(points[0].X), Y(points[0].Y)), true, closed);

                    for (int point = 1; point < points.Count; point++)
                        path.LineTo(new Point(X(points[point].X), Y(points[point].Y)), true, false);
                }
            }

            geometry.Freeze();
            return geometry;
        }
    }

    // ── What is drawn ───────────────────────────────────

    /// <summary>The paper a drawing is on.</summary>
    public static void DrawPaper(DrawingContext context, Rect area) =>
        context.DrawRectangle(PaperBrush, null, area);

    /// <summary>
    /// One step of the cut: the plan with the toolpaths on it and this step's in the foreground, the tool
    /// at its own size, and the front view with the cut it has taken out of the block.
    /// </summary>
    public static void DrawScene(DrawingContext context, MillingPreview preview, int stageIndex, Frame frame)
    {
        if (preview.Stages.Count == 0)
            return;

        MillingStage stage = preview.Stages[Math.Clamp(stageIndex, 0, preview.Stages.Count - 1)];

        // The plan: the block, then what the cut is aiming at, then what has been travelled.
        context.DrawRectangle(MaterialBrush, MaterialPen, frame.Block);
        context.DrawGeometry(null, FeaturePen, frame.Polyline(preview.Feature, closed: true));

        for (int index = 1; index < preview.Stages.Count; index++)
        {
            Pen? pen = index == stageIndex ? PathPen : index < stageIndex ? OlderPathPen : null;

            if (pen is null)
                continue;

            foreach (IReadOnlyList<MillingPoint> path in preview.Stages[index].Paths)
                context.DrawGeometry(null, pen, frame.Polyline(path));
        }

        if (stage.Tool is { } tool)
        {
            double radius = frame.Mm(preview.ToolDiameter / 2.0);
            context.DrawEllipse(null, ToolPen, new Point(frame.X(tool.X), frame.Y(tool.Y)), radius, radius);
        }

        DrawElevation(context, preview, stage, frame);
    }

    /// <summary>
    /// The front view: the block, and the material this step has taken off it. Punching the cut out of the
    /// block is what makes one depth level look different from the next — in plan they are identical.
    /// </summary>
    private static void DrawElevation(DrawingContext context, MillingPreview preview, MillingStage stage, Frame frame)
    {
        context.DrawRectangle(MaterialBrush, MaterialPen, frame.ElevationBlock);

        if (stage.Depth is not double depth)
            return;

        double top = frame.Z(0);
        double bottom = frame.Z(-depth);

        foreach (MillingSpan span in stage.Cut)
        {
            double from = frame.X(span.From);
            double to = frame.X(span.To);

            context.DrawRectangle(PaperBrush, CutPen,
                new Rect(Math.Min(from, to), Math.Min(top, bottom),
                    Math.Abs(to - from), Math.Abs(bottom - top)));
        }
    }

    /// <summary>
    /// The dimension lines: where each measurement starts and stops, with a tick at each end. The value
    /// itself is not drawn here — on the large view it is an editable box the operator types in.
    /// </summary>
    public static void DrawDimensionLines(DrawingContext context, MillingPreview preview, Frame frame)
    {
        foreach (MillingDimension dimension in preview.Dimensions)
        {
            if (dimension.View == MillingView.Elevation)
            {
                double x = ElevationLineX(frame, dimension.Station, dimension.Outward);
                Ticks(context, new Point(x, frame.Z(dimension.From)), new Point(x, frame.Z(dimension.To)));
            }
            else if (dimension.Vertical)
            {
                double x = PlanLineX(frame, dimension.Station, dimension.Outward);
                Ticks(context, new Point(x, frame.Y(dimension.From)), new Point(x, frame.Y(dimension.To)));
            }
            else
            {
                double y = PlanLineY(frame, dimension.Station, dimension.Outward);
                Ticks(context, new Point(frame.X(dimension.From), y), new Point(frame.X(dimension.To), y));
            }
        }
    }

    /// <summary>Where a horizontal dimension line stands in the plan: clear of the block unless it is drawn across it.</summary>
    public static double PlanLineY(Frame frame, double station, bool outward) =>
        outward
            ? frame.Y(station) + (station <= frame.YMid ? LineOffset : -LineOffset)
            : frame.Y(station);

    /// <summary>Where a vertical dimension line stands in the plan.</summary>
    public static double PlanLineX(Frame frame, double station, bool outward) =>
        outward
            ? frame.X(station) + (station <= frame.XMid ? -LineOffset : LineOffset)
            : frame.X(station);

    /// <summary>Where the depth's line stands in the front view.</summary>
    public static double ElevationLineX(Frame frame, double station, bool outward) =>
        outward
            ? frame.X(station) + (station <= frame.XMid ? -LineOffset : LineOffset)
            : frame.X(station);

    /// <summary>A dimension line with a tick at each end — where the measurement starts and stops.</summary>
    private static void Ticks(DrawingContext context, Point from, Point to)
    {
        context.DrawLine(DimensionPen, from, to);

        bool vertical = Math.Abs(from.X - to.X) < 0.5;

        DrawTick(context, from, vertical);
        DrawTick(context, to, vertical);
    }

    private static void DrawTick(DrawingContext context, Point at, bool vertical) =>
        context.DrawLine(DimensionPen,
            vertical ? new Point(at.X - TickHalf, at.Y) : new Point(at.X, at.Y - TickHalf),
            vertical ? new Point(at.X + TickHalf, at.Y) : new Point(at.X, at.Y + TickHalf));

    // ── Frozen brushes and pens (built once, shared) ────

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(Color color, double thickness)
    {
        var pen = new Pen(Frozen(color), thickness) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    private static Pen FrozenDashedPen(Color color, double thickness)
    {
        var pen = new Pen(Frozen(color), thickness)
        {
            DashStyle = new DashStyle([4, 3], 0),
            LineJoin = PenLineJoin.Round,
        };

        pen.Freeze();
        return pen;
    }
}
