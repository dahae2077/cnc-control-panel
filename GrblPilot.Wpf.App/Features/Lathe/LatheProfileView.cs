/*
 * LatheProfileView.cs - part of ioSender App (WPF)
 *
 * Draws one step of the lathe wizard's picture: the material as it stands after that pass, the
 * finished size it is heading for, where the tool is, and — on the finished step — its dimensions.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GrblPilot.Core.Lathe;

namespace GrblPilot.Wpf.App.Features.Lathe;

/// <summary>
/// The wizard's picture, drawn one step at a time: the bar seen from the side and mirrored about its
/// axis, with the material of the chosen step, the finished size dashed over it, the tool, and — when
/// asked — the dimensions the finished part is measured by, the way a drawing carries them.
/// </summary>
/// <remarks>
/// <para>
/// This is a view concern and nothing more: the geometry, the steps and the dimensions all arrive from
/// Core (<see cref="LathePreview"/>), and the control only turns them into pixels. It draws whatever
/// <see cref="Preview"/> and <see cref="StageIndex"/> say and repaints when either changes, so typing a
/// number in the wizard moves the picture on the spot.
/// </para>
/// <para>
/// <see cref="Stretch"/> chooses the scale: the large view keeps the part's own proportions (a drawing,
/// where a taper's angle should read true), while the narrow step cards stretch it across their strip so
/// the progression is readable — every card stretches the same way, so they still line up.
/// </para>
/// </remarks>
public sealed class LatheProfileView : FrameworkElement
{
    // ── The palette (the panels' own colours, moved one shade for a drawing) ──

    private static readonly Brush PaperBrush = Frozen(Color.FromRgb(0x1F, 0x1F, 0x1F));
    private static readonly Brush MaterialBrush = Frozen(Color.FromRgb(0xC2, 0xC2, 0xC2));
    private static readonly Pen MaterialPen = FrozenPen(Color.FromRgb(0xE8, 0xE8, 0xE8), 1.2);
    private static readonly Pen FinishedPen = FrozenDashedPen(Color.FromRgb(0x5F, 0xA8, 0xF0), 1.4);
    private static readonly Pen CentrePen = FrozenPen(Color.FromRgb(0x6A, 0x6A, 0x6A), 1.0);
    private static readonly Pen DimensionPen = FrozenPen(Color.FromRgb(0x8A, 0x93, 0x9C), 1.0);
    private static readonly Brush DimensionTextBrush = Frozen(Color.FromRgb(0xB6, 0xBE, 0xC6));
    private static readonly Brush ToolBrush = Frozen(Color.FromRgb(0xF2, 0xA0, 0x3C));
    private static readonly Typeface LabelFace = new("Segoe UI");

    private const double LabelSize = 12.0;

    /// <summary>Room reserved around the drawing when its dimensions are drawn beside it.</summary>
    private const double DimensionSide = 30.0;

    private const double DimensionBottom = 26.0;

    private const double PlainPadding = 8.0;

    private double _pixelsPerDip = 1.0;

    // ── What it draws ───────────────────────────────────

    /// <summary>The whole picture; the control draws one of its steps.</summary>
    public static readonly DependencyProperty PreviewProperty = DependencyProperty.Register(
        nameof(Preview), typeof(LathePreview), typeof(LatheProfileView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Which step of <see cref="Preview"/> to draw.</summary>
    public static readonly DependencyProperty StageIndexProperty = DependencyProperty.Register(
        nameof(StageIndex), typeof(int), typeof(LatheProfileView),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Whether to draw the finished part's dimensions (the large view, not the step cards).</summary>
    public static readonly DependencyProperty ShowDimensionsProperty = DependencyProperty.Register(
        nameof(ShowDimensions), typeof(bool), typeof(LatheProfileView),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Whether to fill the box on both axes instead of keeping the part's own proportions.</summary>
    public static readonly DependencyProperty StretchProperty = DependencyProperty.Register(
        nameof(Stretch), typeof(bool), typeof(LatheProfileView),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public LathePreview? Preview
    {
        get => (LathePreview?)GetValue(PreviewProperty);
        set => SetValue(PreviewProperty, value);
    }

    public int StageIndex
    {
        get => (int)GetValue(StageIndexProperty);
        set => SetValue(StageIndexProperty, value);
    }

    public bool ShowDimensions
    {
        get => (bool)GetValue(ShowDimensionsProperty);
        set => SetValue(ShowDimensionsProperty, value);
    }

    public bool Stretch
    {
        get => (bool)GetValue(StretchProperty);
        set => SetValue(StretchProperty, value);
    }

    public LatheProfileView() => ClipToBounds = true;

    /// <inheritdoc />
    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);

        var area = new Rect(RenderSize);

        if (area.Width <= 1 || area.Height <= 1)
            return;

        context.DrawRectangle(PaperBrush, null, area);

        if (Preview is not { IsValid: true } preview || preview.Stages.Count == 0)
            return;

        _pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        LathePreviewStage stage = preview.Stages[Math.Clamp(StageIndex, 0, preview.Stages.Count - 1)];

        if (!Frame.For(preview, area, ShowDimensions, Stretch, out Frame frame))
            return;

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

        if (ShowDimensions)
            DrawDimensions(context, frame, preview);
    }

    /// <summary>The tool: a small pointer dropped on the point it is cutting at.</summary>
    private void DrawTool(DrawingContext context, Frame frame, LatheTool tool)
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
    /// The finished part's measurements, the way a drawing carries them: a diameter across the part
    /// with its value outside it, a length under it, each with a tick at both ends.
    /// </summary>
    private void DrawDimensions(DrawingContext context, Frame frame, LathePreview preview)
    {
        foreach (LatheDimension dimension in preview.Dimensions)
        {
            if (dimension.Vertical)
            {
                bool left = dimension.Z <= frame.ZMid;

                // The line stands clear of the part rather than on its edge (which would just thicken
                // it), and its value sits beyond the line, on the side the part is not.
                double x = frame.X(dimension.Z) + (left ? -DimensionSide / 2.0 : DimensionSide / 2.0);
                double top = frame.Y(dimension.Value / 2.0);
                double bottom = frame.Y(-dimension.Value / 2.0);

                Ticks(context, new Point(x, top), new Point(x, bottom));

                double y = (top + bottom) / 2.0 - (LabelSize / 2.0);

                DrawLabel(context, $"{dimension.Prefix}{Number(dimension.Value)}",
                    left ? new Point(x - 6, y) : new Point(x + 6, y),
                    left ? TextAlignment.Right : TextAlignment.Left);
            }
            else
            {
                double y = frame.Plot.Bottom + 14;
                double near = frame.X(dimension.Z);
                double far = frame.X(dimension.To);

                Ticks(context, new Point(near, y), new Point(far, y));

                // Above its own line: below it the value would run off the bottom of the drawing.
                DrawLabel(context, Number(dimension.Value),
                    new Point((near + far) / 2.0, y - LabelSize - 2), TextAlignment.Center);
            }
        }
    }

    /// <summary>A dimension line with a tick at each end — where the measurement starts and stops.</summary>
    private static void Ticks(DrawingContext context, Point from, Point to)
    {
        context.DrawLine(DimensionPen, from, to);

        bool vertical = Math.Abs(from.X - to.X) < 0.5;

        DrawTick(context, from, vertical);
        DrawTick(context, to, vertical);
    }

    private static void DrawTick(DrawingContext context, Point at, bool vertical)
    {
        const double half = 4.0;

        context.DrawLine(DimensionPen,
            vertical ? new Point(at.X - half, at.Y) : new Point(at.X, at.Y - half),
            vertical ? new Point(at.X + half, at.Y) : new Point(at.X, at.Y + half));
    }

    private void DrawLabel(DrawingContext context, string text, Point origin, TextAlignment alignment)
    {
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            LabelFace, LabelSize, DimensionTextBrush, _pixelsPerDip);

        double x = alignment switch
        {
            TextAlignment.Center => origin.X - formatted.Width / 2.0,
            TextAlignment.Right => origin.X - formatted.Width,
            _ => origin.X,
        };

        // A small opaque backing: a value that lands on the centreline or the material still reads.
        context.DrawRectangle(PaperBrush, null,
            new Rect(x - 3, origin.Y - 1, formatted.Width + 6, formatted.Height + 2));

        context.DrawText(formatted, new Point(x, origin.Y));
    }

    /// <summary>A value as a drawing writes it: invariant, so it never picks up a decimal comma.</summary>
    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    // ── The mapping from millimetres to the box ─────────

    /// <summary>
    /// Where the picture is drawn: the millimetre-to-pixel mapping every shape is built through, and the
    /// area the drawing got so a dimension knows where the part ends.
    /// </summary>
    private readonly struct Frame
    {
        private readonly double _zMid;
        private readonly double _scaleX;
        private readonly double _scaleY;
        private readonly double _centerX;
        private readonly double _centerY;

        /// <summary>The area the material is drawn in.</summary>
        public Rect Plot { get; }

        /// <summary>The Z at the middle of the picture, so a dimension knows which side it is on.</summary>
        public double ZMid => _zMid;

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
        public static bool For(LathePreview preview, Rect area, bool dimensions, bool stretch, out Frame frame)
        {
            frame = default;

            double zMin = Math.Min(preview.ZBack, preview.ZRight);
            double zMax = Math.Max(preview.ZBack, preview.ZRight);
            double diameter = MaxDiameter(preview);
            double span = zMax - zMin;

            if (span <= 0 || diameter <= 0)
                return false;

            double side = dimensions ? DimensionSide : PlainPadding;
            double bottom = dimensions ? DimensionBottom : PlainPadding;
            var plot = new Rect(side, PlainPadding,
                area.Width - side - side, area.Height - PlainPadding - bottom);

            if (plot.Width <= 1 || plot.Height <= 1)
                return false;

            // The drawing keeps the part's proportions; a step card stretches it across its strip. Both
            // cards stretch the same way, so the series still lines up.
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
