/*
 * LatheRenderer.cs - part of ioSender App (WPF)
 *
 * Draws a lathe picture — the machine, the bar in its chuck, what the cuts taken so far have left of
 * it, where the tool stands, and the dimension lines an input sits on — and nothing else.
 *
 * v0.02 / 2026-10-08 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GrblPilot.Core.Lathe;

namespace GrblPilot.Wpf.App.Features.Lathe;

/// <summary>
/// The one place a lathe picture is turned into pixels: the millimetre-to-pixel mapping every shape is
/// built through, the machine the work sits in, the material itself, and the dimension lines.
/// </summary>
/// <remarks>
/// <para>
/// The material is given as the boundary of its <b>upper</b> half (the section a turner reads a drawing
/// by) plus the bore it leaves; the renderer mirrors the half about the axis to draw the bar. The tool
/// is where the controller last said it was, so the marker and the DRO cannot disagree.
/// </para>
/// <para>
/// The machine is a <b>schematic</b>, not a scale drawing: the bed and the cross slide are drawn as far
/// as the controller's own stroke says they reach (<c>$130</c>/<c>$132</c>), the headstock sits where
/// the bar goes into the chuck, and the carriage rides at the tool's Z. It is enough to see the bar
/// held and the tool where it is, which is what the operator is judging.
/// </para>
/// </remarks>
internal static class LatheRenderer
{
    // ── The palette (the panels' own colours, moved one shade for a drawing) ──

    public static readonly Brush PaperBrush = Frozen(Color.FromRgb(0x1F, 0x1F, 0x1F));
    public static readonly Brush MaterialBrush = Frozen(Color.FromRgb(0xC2, 0xC2, 0xC2));
    public static readonly Pen MaterialPen = FrozenPen(Color.FromRgb(0xE8, 0xE8, 0xE8), 1.2);
    public static readonly Pen TargetPen = FrozenDashedPen(Color.FromRgb(0x5F, 0xA8, 0xF0), 1.4);
    public static readonly Pen CentrePen = FrozenPen(Color.FromRgb(0x6A, 0x6A, 0x6A), 1.0);
    public static readonly Pen DimensionPen = FrozenPen(Color.FromRgb(0x8A, 0x93, 0x9C), 1.0);
    public static readonly Brush ToolBrush = Frozen(Color.FromRgb(0xF2, 0xA0, 0x3C));
    public static readonly Brush MachineBrush = Frozen(Color.FromRgb(0x4A, 0x4A, 0x4A));
    public static readonly Pen MachinePen = FrozenPen(Color.FromRgb(0x8C, 0x8C, 0x8C), 1.2);

    /// <summary>How far a dimension line stands clear of the part, so it is not mistaken for its edge.</summary>
    public const double LineOffset = 14.0;

    /// <summary>Where a length's line sits below the part.</summary>
    public const double LineBelow = 22.0;

    /// <summary>Room kept around the drawing for its dimension lines.</summary>
    public const double SideRoom = 30.0;

    public const double BottomRoom = 40.0;

    public const double PlainMargin = 8.0;

    /// <summary>Room kept at the foot of the view for the bed rail.</summary>
    public const double BedRoom = 30.0;

    /// <summary>
    /// Room kept to the left of the work for the headstock the bar comes out of. Without it the
    /// casting has nowhere to stand and is squeezed into the margin beside the bar.
    /// </summary>
    public const double HeadRoom = 84.0;

    /// <summary>How wide the headstock and the carriage are drawn, in pixels.</summary>
    private const double HeadWidth = 62.0;

    private const double CarriageWidth = 20.0;

    /// <summary>How thick the bed rail is drawn.</summary>
    private const double BedBeam = 12.0;

    /// <summary>How far the jaws reach past the headstock to grip the bar, in pixels.</summary>
    private const double JawReach = 20.0;

    /// <summary>The smallest stretch of Z a picture is framed on, so a lone tool is not magnified flat.</summary>
    private const double MinimumSpan = 40.0;

    /// <summary>The smallest diameter a picture is framed on, for the same reason.</summary>
    private const double MinimumDiameter = 40.0;

    /// <summary>How much of the view the headstock is allowed to take up.</summary>
    private const double CastingLimit = 0.66;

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
        public static bool TryFrame(LatheScene scene, Rect area, bool dimensions, bool stretch,
                                    out Frame frame)
        {
            frame = default;

            if (!Bounds(scene, out double zMin, out double zMax, out double diameter))
                return false;

            double span = zMax - zMin;

            if (span <= 0 || diameter <= 0)
                return false;

            double side = dimensions ? SideRoom : PlainMargin;
            double left = dimensions ? SideRoom + HeadRoom : PlainMargin;
            double bottom = dimensions ? BottomRoom : BedRoom;
            var plot = new Rect(left, PlainMargin, area.Width - left - side, area.Height - PlainMargin - bottom);

            if (plot.Width <= 1 || plot.Height <= 1)
                return false;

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

        /// <summary>How many pixels a millimetre across the axis is worth.</summary>
        public double DiameterScale => _scaleY;

        /// <summary>The Z at the left edge of the plot, so a shape can be anchored to the picture.</summary>
        public double ZLeft => _zMid + (Plot.Left - _centerX) / _scaleX;

        /// <summary>
        /// The material a boundary encloses: its upper half and its mirror about the axis, closed into
        /// one shape. The boundary is chuck end first, so the chord that closes it is the axis itself.
        /// </summary>
        public Geometry Region(IReadOnlyList<LatheProfilePoint> boundary)
        {
            var geometry = new StreamGeometry();

            if (boundary.Count < 2)
                return geometry;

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

        /// <summary>
        /// The box the picture has to cover: the bar, the line the chosen cut aims at, and the tool.
        /// </summary>
        /// <remarks>
        /// A machine with nothing in it is framed on what it would take: an empty lathe still has a
        /// shape, and refusing to frame it would leave the operator looking at blank paper until they
        /// had chucked a bar.
        /// </remarks>
        private static bool Bounds(LatheScene scene, out double zMin, out double zMax, out double diameter)
        {
            zMin = double.MaxValue;
            zMax = double.MinValue;
            diameter = 0;

            Include(scene.Material.Profile, ref zMin, ref zMax, ref diameter);
            Include(scene.Material.Bore, ref zMin, ref zMax, ref diameter);
            Include(scene.Target, ref zMin, ref zMax, ref diameter);

            if (scene.Tool is { } tool)
            {
                zMin = Math.Min(zMin, tool.Z);
                zMax = Math.Max(zMax, tool.Z);
                diameter = Math.Max(diameter, Math.Abs(tool.Diameter));
            }

            if (zMin == double.MaxValue)
            {
                zMin = -MinimumSpan;
                zMax = 0;
            }

            if (zMax - zMin < MinimumSpan)
            {
                double middle = (zMin + zMax) / 2.0;
                zMin = middle - MinimumSpan / 2.0;
                zMax = middle + MinimumSpan / 2.0;
            }

            diameter = Math.Max(diameter, MinimumDiameter);
            return true;
        }

        /// <summary>Widens the box to take in a whole boundary.</summary>
        private static void Include(IReadOnlyList<LatheProfilePoint> points,
                                    ref double zMin, ref double zMax, ref double diameter)
        {
            foreach (LatheProfilePoint point in points)
            {
                zMin = Math.Min(zMin, point.Z);
                zMax = Math.Max(zMax, point.Z);
                diameter = Math.Max(diameter, Math.Abs(point.Diameter));
            }
        }
    }

    // ── What is drawn ───────────────────────────────────

    /// <summary>The paper a drawing is on.</summary>
    public static void DrawPaper(DrawingContext context, Rect area) =>
        context.DrawRectangle(PaperBrush, null, area);

    /// <summary>
    /// The machine the work is in: the bed, the headstock and the jaws that hold the bar, and the
    /// carriage the tool post rides on.
    /// </summary>
    /// <remarks>
    /// Drawn before the material so the bar covers the jaws where it is gripped — the way it looks on
    /// the machine. The bed is as long as the controller's own <c>$132</c> says; a machine that has not
    /// answered yet still gets a rail, drawn on to the edge of the view, because a lathe with no bed at
    /// all reads as a broken picture rather than as a machine whose size is not known.
    /// </remarks>
    public static void DrawMachine(DrawingContext context, Rect area, LatheScene scene, Frame frame)
    {
        double axis = frame.Y(0);
        double bed = area.Bottom - BedRoom / 2.0;

        // The chuck end of the bar, or the left of the picture while there is no bar: the headstock is
        // what the bar would be held in, so it stands where the bar comes out of it.
        double chuckZ = scene.HasMaterial ? scene.Material.BackZ : frame.ZLeft;
        double chuck = frame.X(chuckZ);

        double far = scene.Travel.Bed > 0
            ? Math.Min(area.Right - 4, frame.X(chuckZ + scene.Travel.Bed))
            : area.Right - 4;

        if (far > chuck + 8)
        {
            context.DrawRectangle(MachineBrush, MachinePen,
                new Rect(chuck, bed - BedBeam / 2.0, far - chuck, BedBeam));
        }

        // The headstock: the casting the spindle turns in, standing on the bed at the chuck end. It is
        // drawn as tall as the widest thing in the picture and no taller — a casting taken to the top of
        // the view reads as a wall rather than as the end of a lathe.
        double top = Math.Max(axis - Casting(scene, frame), frame.Plot.Top + 4);
        double left = Math.Max(area.Left + 1, chuck - HeadWidth);

        context.DrawRectangle(MachineBrush, MachinePen,
            new Rect(left, top, Math.Max(chuck - left, 6), Math.Max(bed - top, 6)));

        // The jaws: two blocks gripping the bar where it leaves the headstock.
        if (scene.HasMaterial && scene.Material.MaxDiameter > 0)
            DrawJaws(context, frame, chuck, scene.Material.MaxDiameter);

        if (scene.Tool is { } tool)
            DrawCarriage(context, area, frame, tool, bed);
    }

    /// <summary>
    /// How far above the axis the headstock is drawn: half the widest diameter in the picture plus a
    /// margin, capped so an empty machine is still a machine rather than a wall.
    /// </summary>
    private static double Casting(LatheScene scene, Frame frame)
    {
        double widest = scene.HasMaterial ? scene.Material.MaxDiameter : 0;
        double half = Math.Max(widest, MinimumDiameter) / 2.0;

        return Math.Min(frame.Y(0) - frame.Y(half) + 8.0, frame.Plot.Height * CastingLimit);
    }

    /// <summary>The two jaws of the chuck, drawn as blocks gripping the bar.</summary>
    private static void DrawJaws(DrawingContext context, Frame frame, double chuck, double diameter)
    {
        double half = diameter / 2.0;
        double outer = frame.Y(half * 1.5);
        double inner = frame.Y(half * 0.9);
        double right = Math.Min(frame.Plot.Right, chuck + JawReach);

        if (right <= chuck + 2 || inner <= outer)
            return;

        context.DrawRectangle(MachineBrush, MachinePen, new Rect(chuck, outer, right - chuck, inner - outer));
        context.DrawRectangle(MachineBrush, MachinePen,
            new Rect(chuck, frame.Y(-half * 0.9), right - chuck, frame.Y(-half * 1.5) - frame.Y(-half * 0.9)));
    }

    /// <summary>The carriage and the tool post, standing on the bed at the tool's Z.</summary>
    private static void DrawCarriage(DrawingContext context, Rect area, Frame frame, LatheTool tool, double bed)
    {
        double x = frame.X(tool.Z);
        double tip = frame.Y(tool.Diameter);
        double left = Math.Max(area.Left + 1, x - CarriageWidth / 2.0);
        double width = Math.Min(CarriageWidth, area.Right - 4 - left);
        double top = Math.Min(tip, bed);

        if (width <= 2 || bed - top <= 2)
            return;

        context.DrawRectangle(MachineBrush, MachinePen, new Rect(left, top, width, bed - top));
        DrawTool(context, frame, tool);
    }

    /// <summary>
    /// The bar as it is now: the material the cuts have left, the hole they opened in it, and the axis
    /// it is held on.
    /// </summary>
    public static void DrawMaterial(DrawingContext context, Rect area, LatheScene scene, Frame frame)
    {
        if (!scene.HasMaterial)
            return;

        context.DrawGeometry(MaterialBrush, MaterialPen, frame.Region(scene.Material.Profile));

        if (scene.Material.Bore.Count > 1)
            context.DrawGeometry(PaperBrush, MaterialPen, frame.Region(scene.Material.Bore));

        // The centreline over the material, the way a drawing marks the axis.
        double axis = frame.Y(0);
        context.DrawLine(CentrePen, new Point(area.Left + 2, axis), new Point(area.Right - 2, axis));
    }

    /// <summary>The line the chosen cut aims at: what the next press would leave of the bar.</summary>
    public static void DrawTarget(DrawingContext context, LatheScene scene, Frame frame)
    {
        if (scene.HasTarget)
            context.DrawGeometry(null, TargetPen, frame.Region(scene.Target));
    }

    /// <summary>The tool: a small pointer dropped on the point it is cutting at.</summary>
    public static void DrawTool(DrawingContext context, Frame frame, LatheTool tool)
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
    /// itself is not drawn here — it is an editable box the operator types in, placed on the line.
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
