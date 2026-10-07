/*
 * LatheRenderer.cs - part of ioSender App (WPF)
 *
 * Draws a lathe picture — the material, the finished size it is heading for, where the tool is, and the
 * dimension lines an input sits on — and nothing else.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GrblPilot.Core.Lathe;

namespace GrblPilot.Wpf.App.Features.Lathe;

/// <summary>
/// The one place a lathe picture is turned into pixels: the millimetre-to-pixel mapping every shape is
/// built through, the material itself, and the dimension lines.
/// </summary>
/// <remarks>
/// <para>
/// Shared by the read-only drawing (the step cards) and the interactive one (the large view, which also
/// hosts an editable box on every dimension line), so the two cannot drift apart — the cards and the big
/// view are the same picture at two sizes.
/// </para>
/// <para>
/// The material is given as the boundary of its <b>upper</b> half (the section a turner reads a drawing
/// by) plus the bore it leaves; the renderer mirrors the half about the axis to draw the bar.
/// </para>
/// </remarks>
internal static class LatheRenderer
{
    // ── The palette (the panels' own colours, moved one shade for a drawing) ──

    public static readonly Brush PaperBrush = Frozen(Color.FromRgb(0x1F, 0x1F, 0x1F));
    public static readonly Brush MaterialBrush = Frozen(Color.FromRgb(0xC2, 0xC2, 0xC2));
    public static readonly Pen MaterialPen = FrozenPen(Color.FromRgb(0xE8, 0xE8, 0xE8), 1.2);
    public static readonly Pen FinishedPen = FrozenDashedPen(Color.FromRgb(0x5F, 0xA8, 0xF0), 1.4);
    public static readonly Pen CentrePen = FrozenPen(Color.FromRgb(0x6A, 0x6A, 0x6A), 1.0);
    public static readonly Pen DimensionPen = FrozenPen(Color.FromRgb(0x8A, 0x93, 0x9C), 1.0);
    public static readonly Brush ToolBrush = Frozen(Color.FromRgb(0xF2, 0xA0, 0x3C));

    /// <summary>How far a dimension line stands clear of the part, so it is not mistaken for its edge.</summary>
    public const double LineOffset = 14.0;

    /// <summary>Where a length's line sits below the part.</summary>
    public const double LineBelow = 22.0;

    /// <summary>Room kept around the drawing for its dimension lines.</summary>
    public const double SideRoom = 30.0;

    public const double BottomRoom = 40.0;

    public const double PlainMargin = 8.0;

    private const double TickHalf = 4.0;

    // ── The mapping from millimetres to the box ─────────

    /// <summary>
    /// Where a picture is drawn: the millimetre-to-pixel mapping every shape is built through, and the
    /// area the drawing got, so a dimension knows where the part ends.
    /// </summary>
    public readonly struct Frame
    {
        private readonly double _zMid;
        private readonly double _scaleX;
        private readonly double _scaleY;
        private readonly double _centerX;
        private readonly double _centerY;

        /// <summary>The area the material is drawn in.</summary>
        public Rect Plot { get; }

        private Frame(double zMid, double scaleX, double scaleY, double centerX, double centerY, Rect plot)
        {
            _zMid = zMid;
            _scaleX = scaleX;
            _scaleY = scaleY;
            _centerX = centerX;
            _centerY = centerY;
            Plot = plot;
        }

        /// <summary>Works out the scale and centre, or fails when there is nothing to draw.</summary>
        public static bool TryFrame(LathePreview preview, Rect area, bool dimensions, bool stretch,
                                    out Frame frame)
        {
            frame = default;

            double zMin = Math.Min(preview.ZBack, preview.ZRight);
            double zMax = Math.Max(preview.ZBack, preview.ZRight);
            double diameter = MaxDiameter(preview);
            double span = zMax - zMin;

            if (span <= 0 || diameter <= 0)
                return false;

            double side = dimensions ? SideRoom : PlainMargin;
            double bottom = dimensions ? BottomRoom : PlainMargin;
            var plot = new Rect(side, PlainMargin, area.Width - side - side, area.Height - PlainMargin - bottom);

            if (plot.Width <= 1 || plot.Height <= 1)
                return false;

            // The drawing keeps the part's proportions; a step card stretches it across its strip. Every
            // card stretches the same way, so the series still lines up.
            double scaleX = plot.Width / span;
            double scaleY = plot.Height / diameter;

            if (!stretch)
            {
                double common = Math.Min(scaleX, scaleY);
                scaleX = common;
                scaleY = common;
            }

            frame = new Frame((zMin + zMax) / 2.0, scaleX, scaleY,
                plot.Left + plot.Width / 2.0, plot.Top + plot.Height / 2.0, plot);
            return true;
        }

        /// <summary>Where Z lands across the box.</summary>
        public double X(double z) => _centerX + (z - _zMid) * _scaleX;

        /// <summary>Where a (signed) diameter lands down the box: positive is above the axis.</summary>
        public double Y(double diameter) => _centerY - diameter / 2.0 * _scaleY;

        /// <summary>
        /// The material a boundary encloses: its upper half and its mirror about the axis, closed into
        /// one shape. The boundary is chuck end first, so the chord that closes it is the axis itself.
        /// </summary>
        public Geometry Region(IReadOnlyList<LatheProfilePoint> boundary)
        {
            var geometry = new StreamGeometry();

            using (StreamGeometryContext path = geometry.Open())
            {
                path.BeginFigure(new Point(X(boundary[0].Z), Y(boundary[0].Diameter)), true, true);

                for (int point = 1; point < boundary.Count; point++)
                    path.LineTo(new Point(X(boundary[point].Z), Y(boundary[point].Diameter)), true, false);

                for (int point = boundary.Count - 1; point >= 0; point--)
                    path.LineTo(new Point(X(boundary[point].Z), Y(-boundary[point].Diameter)), true, false);
            }

            geometry.Freeze();
            return geometry;
        }

        /// <summary>The widest diameter anywhere in the picture, so nothing is drawn outside the box.</summary>
        private static double MaxDiameter(LathePreview preview)
        {
            double widest = preview.StockDiameter;

            foreach (LatheProfilePoint point in preview.Finished)
                widest = Math.Max(widest, Math.Abs(point.Diameter));

            foreach (LathePreviewStage stage in preview.Stages)
            {
                foreach (LatheProfilePoint point in stage.Profile)
                    widest = Math.Max(widest, Math.Abs(point.Diameter));

                foreach (LatheProfilePoint point in stage.Bore)
                    widest = Math.Max(widest, Math.Abs(point.Diameter));

                if (stage.Tool is { } tool)
                    widest = Math.Max(widest, Math.Abs(tool.Diameter));
            }

            return widest;
        }
    }

    // ── What is drawn ───────────────────────────────────

    /// <summary>The paper a drawing is on.</summary>
    public static void DrawPaper(DrawingContext context, Rect area) =>
        context.DrawRectangle(PaperBrush, null, area);

    /// <summary>
    /// The material of one step, the line it is heading for, the axis, and the tool: everything the
    /// picture is judged by.
    /// </summary>
    public static void DrawScene(DrawingContext context, Rect area, LathePreview preview,
                                 LathePreviewStage stage, Frame frame)
    {
        // The material, then the hole it leaves punched out of it, then the line it is heading for.
        context.DrawGeometry(MaterialBrush, MaterialPen, frame.Region(stage.Profile));

        if (stage.Bore.Count > 1)
            context.DrawGeometry(PaperBrush, MaterialPen, frame.Region(stage.Bore));

        // The centreline over the material, the way a drawing marks the axis.
        double axis = frame.Y(0);
        context.DrawLine(CentrePen, new Point(area.Left + 2, axis), new Point(area.Right - 2, axis));

        context.DrawGeometry(null, FinishedPen, frame.Region(preview.Finished));

        if (stage.Tool is { } tool)
            DrawTool(context, frame, tool);
    }

    /// <summary>The tool: a small pointer dropped on the point it is cutting at.</summary>
    private static void DrawTool(DrawingContext context, Frame frame, LatheTool tool)
    {
        double x = frame.X(tool.Z);
        double y = frame.Y(tool.Diameter);
        const double reach = 7.0;

        var pointer = new StreamGeometry();

        using (StreamGeometryContext path = pointer.Open())
        {
            path.BeginFigure(new Point(x, y), true, true);
            path.LineTo(new Point(x - reach, y - reach), true, false);
            path.LineTo(new Point(x + reach, y - reach), true, false);
        }

        pointer.Freeze();
        context.DrawGeometry(ToolBrush, null, pointer);
    }

    /// <summary>
    /// The dimension lines: where each measurement starts and stops, with a tick at each end. The value
    /// itself is not drawn here — on the large view it is an editable box the operator types in.
    /// </summary>
    public static void DrawDimensionLines(DrawingContext context, Frame frame,
                                          IReadOnlyList<LatheDimension> dimensions)
    {
        foreach (LatheDimension dimension in dimensions)
        {
            if (dimension.Vertical)
            {
                double x = DiameterLineX(frame, dimension.Z);
                Ticks(context, new Point(x, frame.Y(dimension.Value / 2.0)),
                               new Point(x, frame.Y(-dimension.Value / 2.0)));
            }
            else
            {
                double y = LengthLineY(frame);
                Ticks(context, new Point(frame.X(dimension.Z), y),
                               new Point(frame.X(dimension.To), y));
            }
        }
    }

    /// <summary>Where a diameter's line stands across the part, clear of whichever edge it is near.</summary>
    /// <remarks>
    /// A dimension drawn on the part's own edge just thickens it, so the line is pushed outwards — the
    /// way a drawing carries a diameter.
    /// </remarks>
    public static double DiameterLineX(Frame frame, double z)
    {
        double axis = frame.Plot.Left + frame.Plot.Width / 2.0;

        return frame.X(z) + (frame.X(z) <= axis ? -LineOffset : LineOffset);
    }

    /// <summary>Where a length's line stands, under the part.</summary>
    public static double LengthLineY(Frame frame) => frame.Plot.Bottom + LineBelow;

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
