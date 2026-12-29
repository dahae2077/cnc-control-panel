/*
 * ViewportDecorRenderer.cs - part of ioSender App (WPF)
 *
 * v0.03 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.App.Rendering;

/// <summary>
/// Draws what sits around the toolpath: the grid, the work axes, the toolpath bounds, the machine's
/// travel envelope and the tool position, with the readout over it and the two orientation widgets in
/// the corners — and, over the path itself, the measurement and the readout that follows the pointer
/// (see <see cref="RenderOverlay"/>).
/// </summary>
/// <remarks>
/// Everything that belongs to the scene is projected with the same camera as the path, so the
/// decorations and the geometry stay aligned. The corner widgets (the axis triad and the view cube)
/// deliberately are not: they show the camera's orientation in fixed screen space, which is what makes
/// them a reference — see <see cref="ViewCube"/>.
/// <para>
/// The colours the theme decides are taken from the viewer's background flag at the top of every frame
/// (see <see cref="SetThemeColors"/>): the readout has to contrast with the background it is written on,
/// and so does the measurement, so both have a set per theme rather than one set.
/// </para>
/// </remarks>
public sealed class ViewportDecorRenderer
{
    private const double GridSpacingMillimetres = 10d;
    private const double AxisLengthMillimetres = 20d;
    private const double ToolMarkerMillimetres = 4d;
    private const double OverlayFontSize = 15d;
    private const double OverlayMargin = 6d;
    private const double BoxPadding = 3d;

    /// <summary>Half extent of the view cube, and of the axis triad's arms, in pixels.</summary>
    private const double WidgetSize = 26d;
    private const double WidgetMargin = 14d;
    private const double WidgetFontSize = 14d;

    /// <summary>A measured point: the ring around it, and the dot in the middle of that.</summary>
    private const double MarkerRadius = 5d;
    private const double MarkerDot = 2d;

    /// <summary>
    /// The typeface for the overlay and the widget labels. WPF has no <c>Typeface.Default</c>
    /// (Avalonia does — measured), so it is built from the system message font, which is what WPF
    /// controls use by default.
    /// </summary>
    private static readonly Typeface LabelTypeface = new(
        SystemFonts.MessageFontFamily, SystemFonts.MessageFontStyle,
        SystemFonts.MessageFontWeight, FontStretches.Normal);

    private static readonly Brush GridBrush = Frozen(new SolidColorBrush(Color.FromArgb(60, 150, 150, 150)));
    private static readonly Brush AxisXBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xD3, 0x2F, 0x2F)));
    private static readonly Brush AxisYBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x38, 0x8E, 0x3C)));
    private static readonly Brush AxisZBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x19, 0x76, 0xD2)));

    /// <summary>The readout on a dark and on a light viewer: it is written on the viewer's background.</summary>
    private static readonly Brush OverlayOnDark = Frozen(new SolidColorBrush(Color.FromArgb(220, 230, 230, 230)));
    private static readonly Brush OverlayOnLight = Frozen(new SolidColorBrush(Color.FromArgb(220, 30, 30, 30)));

    /// <summary>
    /// The measurement's colour: amber, which reads on both backgrounds and is nobody else's colour in
    /// the viewer — the path, the highlight and the tool all have theirs already.
    /// </summary>
    private static readonly Brush MeasureInkOnDark = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xC1, 0x07)));
    private static readonly Brush MeasureInkOnLight = Frozen(new SolidColorBrush(Color.FromRgb(0xB2, 0x6A, 0x00)));

    /// <summary>
    /// What a readout is written on. Written straight over the path, the text and the lines behind it
    /// would be read as one another — and the readout is wanted exactly where the path is.
    /// </summary>
    private static readonly Brush ReadoutBackOnDark = Frozen(new SolidColorBrush(Color.FromArgb(235, 0x18, 0x18, 0x18)));
    private static readonly Brush ReadoutBackOnLight = Frozen(new SolidColorBrush(Color.FromArgb(238, 0xF6, 0xF6, 0xF6)));

    private static readonly Pen MeasurePenOnDark = Dashed(MeasureInkOnDark, 1.2d);
    private static readonly Pen MeasurePenOnLight = Dashed(MeasureInkOnLight, 1.2d);
    private static readonly Pen LeaderPenOnDark = Frozen(new Pen(MeasureInkOnDark, 1d));
    private static readonly Pen LeaderPenOnLight = Frozen(new Pen(MeasureInkOnLight, 1d));

    /// <summary>The cube's shading, which has to sit against the viewer's background.</summary>
    private static readonly Brush CubeFaceOnDark = Frozen(new SolidColorBrush(Color.FromArgb(40, 200, 200, 200)));
    private static readonly Brush CubeFaceOnLight = Frozen(new SolidColorBrush(Color.FromArgb(40, 60, 60, 60)));
    private static readonly Pen CubeEdgeOnDark = Frozen(new Pen(
        Frozen(new SolidColorBrush(Color.FromArgb(180, 150, 150, 150))), 1d));
    private static readonly Pen CubeEdgeOnLight = Frozen(new Pen(
        Frozen(new SolidColorBrush(Color.FromArgb(180, 90, 90, 90))), 1d));

    /// <summary>The cube's six faces, as the direction each looks out of.</summary>
    private static readonly Vector3[] CubeFaces =
    [
        Vector3.UnitX, -Vector3.UnitX,
        Vector3.UnitY, -Vector3.UnitY,
        Vector3.UnitZ, -Vector3.UnitZ
    ];

    private readonly Pen _gridPen = Frozen(new Pen(GridBrush, 0.5d));
    private readonly Pen _axisXPen = Frozen(new Pen(AxisXBrush, 1.5d));
    private readonly Pen _axisYPen = Frozen(new Pen(AxisYBrush, 1.5d));
    private readonly Pen _axisZPen = Frozen(new Pen(AxisZBrush, 1.5d));

    /// <summary>The colours that go with the background of the frame being drawn; see <see cref="SetThemeColors"/>.</summary>
    private Brush _overlayBrush = OverlayOnDark;
    private Brush _cubeFaceBrush = CubeFaceOnDark;
    private Pen _cubeEdgePen = CubeEdgeOnDark;
    private Brush _measureInk = MeasureInkOnDark;
    private Brush _readoutBack = ReadoutBackOnDark;
    private Pen _measurePen = MeasurePenOnDark;
    private Pen _leaderPen = LeaderPenOnDark;

    /// <summary>Draw the decorations for the current camera.</summary>
    /// <param name="toolPosition">Machine position of the tool, in millimetres.</param>
    /// <param name="readout">Line shown in the corner; empty draws nothing.</param>
    /// <param name="pixelsPerDip">
    /// The viewport's DPI scale, needed because WPF's <see cref="FormattedText"/> requires it (the
    /// six-argument constructor is obsolete). The canvas passes
    /// <c>VisualTreeHelper.GetDpi(this).PixelsPerDip</c>.
    /// </param>
    /// <param name="envelope">
    /// The machine's travel limits as a box in machine coordinates, or null while they are unknown.
    /// Dashed, so it cannot be mistaken for the toolpath bounds.
    /// </param>
    public void Render(DrawingContext context, GcodeBoundingBox bounds, ViewerCamera camera,
                       ViewportSize viewport, IGCodeViewerConfig config, Point3D toolPosition,
                       string readout, double pixelsPerDip, GcodeBoundingBox? envelope = null)
    {
        SetThemeColors(config.BlackBackground);

        if (config.ShowGrid)
            DrawGrid(context, bounds, camera, viewport);

        if (config.ShowWorkEnvelope && envelope != null)
            DrawBox(context, envelope, camera, viewport, GridBrush, 1.5d, dashed: true);

        if (config.ShowAxes)
            DrawAxes(context, camera, viewport);

        if (config.ShowBoundingBox)
            DrawBox(context, bounds, camera, viewport,
                Frozen(new SolidColorBrush(ArgbColor.FromUint32(config.GridColor))), 1d, dashed: false);

        DrawTool(context, toolPosition, camera, viewport, config);

        if (config.ShowCoordinateSystem)
            DrawCoordinateSystem(context, camera, viewport, pixelsPerDip);

        if (config.ShowViewCube)
            DrawViewCube(context, camera, viewport, pixelsPerDip);

        if (config.ShowTextOverlay && readout.Length > 0)
            DrawReadout(context, readout, viewport, pixelsPerDip);
    }

    /// <summary>
    /// Draw what belongs <b>over</b> the path rather than in the scene: the measurement the operator has
    /// taken, and the readout that follows the pointer.
    /// </summary>
    /// <param name="measurement">The measurement to draw, or null when none is being taken.</param>
    /// <param name="hover">The pointer readout, or null when nothing is under the pointer.</param>
    /// <remarks>
    /// A call of its own because the control draws it into a visual of its own, above the one the path
    /// is painted into. Drawn into the scene instead, the path would be painted across the readout —
    /// and the readout is wanted exactly where the path is. It sets the theme colours for itself so
    /// that it does not depend on <see cref="Render"/> having run first for this frame.
    /// </remarks>
    public void RenderOverlay(DrawingContext context, IGCodeViewerConfig config, ViewerCamera camera,
                              ViewportSize viewport, IReadOnlyList<ViewerMeasurement> measurements,
                              ViewerMeasurement? pending, ViewerPointerReadout? hover, double pixelsPerDip)
    {
        SetThemeColors(config.BlackBackground);

        foreach (ViewerMeasurement measured in measurements)
            DrawMeasurement(context, measured, camera, viewport, pixelsPerDip);

        // The one being taken goes last, so the operator's next point is drawn over the ones already up.
        if (pending is { } open)
            DrawMeasurement(context, open, camera, viewport, pixelsPerDip);

        if (hover is { } readout && readout.Text.Length > 0)
            DrawPointerReadout(context, readout, viewport, pixelsPerDip);
    }

    /// <summary>
    /// A measurement: a marker on every point picked, the arms between them, the length of each arm, and
    /// — where the mode reads one — the angle at the point in the middle.
    /// </summary>
    /// <remarks>
    /// A measurement with a point behind the near plane is not drawn at all rather than drawn short: the
    /// arms are what the operator reads, and one missing point would put a line where no move goes.
    /// </remarks>
    private void DrawMeasurement(DrawingContext context, ViewerMeasurement measurement, ViewerCamera camera,
                                 ViewportSize viewport, double pixelsPerDip)
    {
        IReadOnlyList<Point3D> points = measurement.Points;
        var screen = new Vector2[points.Count];

        for (int i = 0; i < points.Count; i++)
        {
            if (!TryProject(points[i], camera, viewport, out screen[i]))
                return;

            DrawMarker(context, screen[i]);
        }

        IReadOnlyList<double> lengths = measurement.Lengths;

        for (int i = 0; i + 1 < screen.Length; i++)
        {
            var from = new Point(screen[i].X, screen[i].Y);
            var to = new Point(screen[i + 1].X, screen[i + 1].Y);

            context.DrawLine(_measurePen, from, to);

            // The length is written halfway along the arm, where it belongs to the arm and to neither of
            // its ends. A measurement of one arm is the distance it stands for, and is named as one.
            string label = screen.Length == 2
                ? string.Format(CultureInfo.InvariantCulture, "d {0:F3}", i < lengths.Count ? lengths[i] : 0d)
                : string.Format(CultureInfo.InvariantCulture, "{0:F3}", i < lengths.Count ? lengths[i] : 0d);

            Panel(context, Text(label, _measureInk, OverlayFontSize, pixelsPerDip),
                new Point((from.X + to.X) * 0.5d, (from.Y + to.Y) * 0.5d), viewport);
        }

        if (measurement.AngleDegrees is not { } angle)
            return;

        // At the vertex, above it, so the angle does not sit on the point it is read at.
        FormattedText text = Text(string.Format(CultureInfo.InvariantCulture, "∠ {0:F2}°", angle),
            _measureInk, OverlayFontSize, pixelsPerDip);

        Panel(context, text,
            new Point(screen[1].X - text.Width / 2d, screen[1].Y - text.Height - OverlayMargin), viewport);
    }

    /// <summary>
    /// The point of the path under the pointer, what it is, and a line back to the pointer that names it.
    /// </summary>
    private void DrawPointerReadout(DrawingContext context, ViewerPointerReadout readout,
                                    ViewportSize viewport, double pixelsPerDip)
    {
        var anchor = new Point(readout.Anchor.X, readout.Anchor.Y);
        var pointer = new Point(readout.Pointer.X, readout.Pointer.Y);

        DrawMarker(context, readout.Anchor);

        // The readout is snapped to the path, so the marker is usually a little away from the pointer:
        // this line is what says which point of the path the numbers describe.
        context.DrawLine(_leaderPen, anchor, pointer);

        FormattedText text = Text(readout.Text, _overlayBrush, OverlayFontSize, pixelsPerDip);

        Panel(context, text, new Point(pointer.X + OverlayMargin, pointer.Y + OverlayMargin), viewport);
    }

    /// <summary>
    /// A point of the path, marked: a filled dot inside a ring. The ring is filled with the readout's
    /// background so the marker reads where the path runs across it.
    /// </summary>
    private void DrawMarker(DrawingContext context, Vector2 screen)
    {
        var centre = new Point(screen.X, screen.Y);

        context.DrawEllipse(_readoutBack, _measurePen, centre, MarkerRadius, MarkerRadius);
        context.DrawEllipse(_measureInk, null, centre, MarkerDot, MarkerDot);
    }

    /// <summary>
    /// Write <paramref name="text"/> on a panel of its own, kept inside the viewport, so that it can be
    /// read over the path it is written on.
    /// </summary>
    private void Panel(DrawingContext context, FormattedText text, Point at, ViewportSize viewport)
    {
        // Math.Clamp throws when its floor is above its ceiling, which is what a readout wider than the
        // pane would ask for: the box is then pinned to the left edge and simply overflows.
        double x = Math.Clamp(at.X, OverlayMargin,
            Math.Max(OverlayMargin, viewport.Width - text.Width - OverlayMargin));
        double y = Math.Clamp(at.Y, OverlayMargin,
            Math.Max(OverlayMargin, viewport.Height - text.Height - OverlayMargin));

        context.DrawRectangle(_readoutBack, null,
            new Rect(x - BoxPadding, y - BoxPadding,
                     text.Width + BoxPadding * 2d, text.Height + BoxPadding * 2d));

        context.DrawText(text, new Point(x, y));
    }

    /// <summary>Project a machine-coordinate point; false when it is behind the near plane.</summary>
    private static bool TryProject(Point3D point, ViewerCamera camera, ViewportSize viewport, out Vector2 screen) =>
        camera.Project(new Vector3((float)point.X, (float)point.Y, (float)point.Z), viewport, out screen, out _);

    /// <summary>Pick the colours that go with the background this frame is drawn on.</summary>
    /// <remarks>
    /// The background flag is the theme's (<c>GCodeViewerPalette</c> sets it): a viewer inside a dark
    /// application is dark, and the readout written over it has to be light — which is the defect this
    /// replaces, a near-white readout on a light viewer that could not be read at all.
    /// </remarks>
    private void SetThemeColors(bool blackBackground)
    {
        _overlayBrush = blackBackground ? OverlayOnDark : OverlayOnLight;
        _cubeFaceBrush = blackBackground ? CubeFaceOnDark : CubeFaceOnLight;
        _cubeEdgePen = blackBackground ? CubeEdgeOnDark : CubeEdgeOnLight;
        _measureInk = blackBackground ? MeasureInkOnDark : MeasureInkOnLight;
        _readoutBack = blackBackground ? ReadoutBackOnDark : ReadoutBackOnLight;
        _measurePen = blackBackground ? MeasurePenOnDark : MeasurePenOnLight;
        _leaderPen = blackBackground ? LeaderPenOnDark : LeaderPenOnLight;
    }

    /// <summary>A grid on the XY plane, covering the toolpath and the origin.</summary>
    private void DrawGrid(DrawingContext context, GcodeBoundingBox bounds, ViewerCamera camera,
                          ViewportSize viewport)
    {
        double min = Math.Min(GridSpacingMillimetres * Math.Floor(bounds.Min[0] / GridSpacingMillimetres),
                              GridSpacingMillimetres * Math.Floor(bounds.Min[1] / GridSpacingMillimetres));
        double max = Math.Max(GridSpacingMillimetres * Math.Ceiling(bounds.Max[0] / GridSpacingMillimetres),
                              GridSpacingMillimetres * Math.Ceiling(bounds.Max[1] / GridSpacingMillimetres));

        // The grid is anchored on the origin, so it grows with the part instead of drifting.
        min = Math.Min(min, 0d);
        max = Math.Max(max, 0d);

        for (double offset = min; offset <= max + GridSpacingMillimetres / 2d; offset += GridSpacingMillimetres)
        {
            DrawLine(context, _gridPen, new Point3D(offset, min, 0d), new Point3D(offset, max, 0d), camera, viewport);
            DrawLine(context, _gridPen, new Point3D(min, offset, 0d), new Point3D(max, offset, 0d), camera, viewport);
        }
    }

    /// <summary>Work axes through the program origin.</summary>
    private void DrawAxes(DrawingContext context, ViewerCamera camera, ViewportSize viewport)
    {
        DrawLine(context, _axisXPen, new Point3D(0d, 0d, 0d),
            new Point3D(AxisLengthMillimetres, 0d, 0d), camera, viewport);
        DrawLine(context, _axisYPen, new Point3D(0d, 0d, 0d),
            new Point3D(0d, AxisLengthMillimetres, 0d), camera, viewport);
        DrawLine(context, _axisZPen, new Point3D(0d, 0d, 0d),
            new Point3D(0d, 0d, AxisLengthMillimetres), camera, viewport);
    }

    /// <summary>
    /// The axis triad in the lower right corner: which way X, Y and Z point on screen from where the
    /// camera stands. An axis aimed at the viewer has no on-screen length, so it is not drawn.
    /// </summary>
    private void DrawCoordinateSystem(DrawingContext context, ViewerCamera camera,
                                      ViewportSize viewport, double pixelsPerDip)
    {
        var origin = new Point(
            Math.Max(WidgetMargin + WidgetSize, viewport.Width - WidgetMargin - WidgetSize),
            Math.Max(WidgetMargin + WidgetSize, viewport.Height - WidgetMargin - WidgetSize));

        DrawAxisArm(context, camera, origin, Vector3.UnitX, "X", AxisXBrush, _axisXPen, pixelsPerDip);
        DrawAxisArm(context, camera, origin, Vector3.UnitY, "Y", AxisYBrush, _axisYPen, pixelsPerDip);
        DrawAxisArm(context, camera, origin, Vector3.UnitZ, "Z", AxisZBrush, _axisZPen, pixelsPerDip);
    }

    /// <summary>One labelled arm of <see cref="DrawCoordinateSystem"/>.</summary>
    private static void DrawAxisArm(DrawingContext context, ViewerCamera camera, Point origin,
                                    Vector3 axis, string label, Brush brush, Pen pen, double pixelsPerDip)
    {
        Vector2 direction = ViewCube.Direction(camera, axis);

        if (direction == Vector2.Zero)
            return;

        var tip = new Point(origin.X + direction.X * WidgetSize,
                            origin.Y + direction.Y * WidgetSize);

        context.DrawLine(pen, origin, tip);

        FormattedText text = Text(label, brush, WidgetFontSize, pixelsPerDip);

        context.DrawText(text, new Point(tip.X + direction.X * WidgetMargin / 2d - text.Width / 2d,
                                        tip.Y + direction.Y * WidgetMargin / 2d - text.Height / 2d));
    }

    /// <summary>
    /// The view cube in the upper right corner: the part's orientation, with a label on each face that
    /// is looking at the viewer. Clicking it asks for the view that face represents — the control that
    /// owns the pointer does that through <see cref="TryGetCubeArea"/> and <see cref="ViewCube.HitTest"/>.
    /// </summary>
    private void DrawViewCube(DrawingContext context, ViewerCamera camera,
                              ViewportSize viewport, double pixelsPerDip)
    {
        if (!TryGetCubeArea(viewport, out Vector2 centre, out double radius))
            return;

        Vector2[] corners = ViewCube.Corners(camera, (float)radius);
        double scale = ViewCube.Scale(camera, (float)radius);
        var points = new Point[corners.Length];

        for (int i = 0; i < corners.Length; i++)
            points[i] = new Point(centre.X + corners[i].X, centre.Y + corners[i].Y);

        DrawCubeFaces(context, camera, points, (float)scale, centre, pixelsPerDip);
        DrawCubeEdges(context, points);
    }

    /// <summary>
    /// The area the view cube occupies, or false when the viewport is too small to hold it. The control
    /// that handles a click needs the same rectangle the drawing used.
    /// </summary>
    public static bool TryGetCubeArea(ViewportSize viewport, out Vector2 centre, out double radius)
    {
        centre = default;
        radius = 0d;

        double size = WidgetSize;

        if (viewport.Width < size * 4d || viewport.Height < size * 4d)
            return false;

        centre = new Vector2(
            (float)(viewport.Width - WidgetMargin - size),
            (float)(WidgetMargin + size));
        radius = size;

        return true;
    }

    /// <summary>
    /// Shade the faces that look at the viewer and letter them. Each of the three axes has a face on
    /// either side, and both carry that axis' letter: the four view modes do not carry a direction (a
    /// view is YZ, not "from the right"), so "−X" would claim a distinction the widget cannot act on.
    /// </summary>
    private void DrawCubeFaces(DrawingContext context, ViewerCamera camera, Point[] corners,
                               float scale, Vector2 centre, double pixelsPerDip)
    {
        foreach (Vector3 face in CubeFaces)
        {
            if (Vector3.Dot(face, camera.Forward) >= 0f)
                continue;   // this face points away from the viewer

            Vector2 faceCentre = ViewCube.Offset(camera, face) * scale;
            var origin = new Point(centre.X + faceCentre.X, centre.Y + faceCentre.Y);

            context.DrawGeometry(_cubeFaceBrush, null, ToGeometry(FaceCorners(corners, face)));

            FormattedText text = Text(AxisLabel(face), AxisBrush(face), WidgetFontSize, pixelsPerDip);

            context.DrawText(text, new Point(origin.X - text.Width / 2d, origin.Y - text.Height / 2d));
        }
    }

    /// <summary>The four corners of one face, in the order they go round it.</summary>
    private static Point[] FaceCorners(Point[] corners, Vector3 axis)
    {
        int[] indices = ViewCube.FaceCorners(axis);

        return [corners[indices[0]], corners[indices[1]], corners[indices[2]], corners[indices[3]]];
    }

    /// <summary>Draw the cube's twelve edges.</summary>
    private void DrawCubeEdges(DrawingContext context, Point[] corners)
    {
        foreach ((int from, int to) in ViewCube.Edges())
            context.DrawLine(_cubeEdgePen, corners[from], corners[to]);
    }

    /// <summary>A closed geometry through the given corners.</summary>
    private static Geometry ToGeometry(Point[] corners)
    {
        var geometry = new StreamGeometry();

        using (StreamGeometryContext path = geometry.Open())
        {
            // WPF closes the figure from BeginFigure (isClosed: true); there is no EndFigure.
            path.BeginFigure(corners[0], isFilled: true, isClosed: true);
            path.LineTo(corners[1], true, false);
            path.LineTo(corners[2], true, false);
            path.LineTo(corners[3], true, false);
        }

        geometry.Freeze();
        return geometry;
    }

    /// <summary>Letter of the axis a cube face belongs to, whichever way it looks.</summary>
    private static string AxisLabel(Vector3 face) =>
        Math.Abs(face.X) > 0f ? "X" : Math.Abs(face.Y) > 0f ? "Y" : "Z";

    /// <summary>Colour of the axis a cube face belongs to: X red, Y green, Z blue.</summary>
    private static Brush AxisBrush(Vector3 face) => Math.Abs(face.X) > 0f ? AxisXBrush
        : Math.Abs(face.Y) > 0f ? AxisYBrush : AxisZBrush;

    /// <summary>An axis-aligned box in machine coordinates, as twelve edges.</summary>
    private static void DrawBox(DrawingContext context, GcodeBoundingBox bounds, ViewerCamera camera,
                                ViewportSize viewport, Brush brush, double thickness, bool dashed)
    {
        var pen = new Pen(brush, thickness);

        if (dashed)
            pen.DashStyle = DashStyles.Dash;

        pen.Freeze();

        double[] x = [bounds.Min[0], bounds.Max[0]];
        double[] y = [bounds.Min[1], bounds.Max[1]];
        double[] z = [bounds.Min[2], bounds.Max[2]];

        for (int i = 0; i < 2; i++)
        {
            for (int j = 0; j < 2; j++)
            {
                DrawLine(context, pen, new Point3D(x[i], y[j], z[0]), new Point3D(x[i], y[j], z[1]), camera, viewport);
                DrawLine(context, pen, new Point3D(x[i], y[0], z[j]), new Point3D(x[i], y[1], z[j]), camera, viewport);
                DrawLine(context, pen, new Point3D(x[0], y[i], z[j]), new Point3D(x[1], y[i], z[j]), camera, viewport);
            }
        }
    }

    /// <summary>The tool: a crosshair at its machine position, plus a cone marker when asked for.</summary>
    private static void DrawTool(DrawingContext context, Point3D position, ViewerCamera camera,
                                 ViewportSize viewport, IGCodeViewerConfig config)
    {
        var brush = Frozen(new SolidColorBrush(ArgbColor.FromUint32(config.ToolOriginColor)));
        var pen = Frozen(new Pen(brush, 1.5d));

        double size = config.ToolAutoScale ? ToolMarkerMillimetres : Math.Max(0.1d, config.ToolDiameter);

        DrawLine(context, pen, new Point3D(position.X - size, position.Y, position.Z),
            new Point3D(position.X + size, position.Y, position.Z), camera, viewport);
        DrawLine(context, pen, new Point3D(position.X, position.Y - size, position.Z),
            new Point3D(position.X, position.Y + size, position.Z), camera, viewport);
        DrawLine(context, pen, new Point3D(position.X, position.Y, position.Z - size),
            new Point3D(position.X, position.Y, position.Z + size), camera, viewport);

        if (config.ToolVisualizer != 1)
            return;

        // A cone marker: a ring at the tool tip and a line up to the tool holder.
        double radius = Math.Max(0.1d, config.ToolDiameter / 2d);
        const int Segments = 24;

        for (int i = 0; i < Segments; i++)
        {
            double a0 = i * 2d * Math.PI / Segments;
            double a1 = (i + 1) * 2d * Math.PI / Segments;

            DrawLine(context, pen,
                new Point3D(position.X + radius * Math.Cos(a0), position.Y + radius * Math.Sin(a0), position.Z),
                new Point3D(position.X + radius * Math.Cos(a1), position.Y + radius * Math.Sin(a1), position.Z),
                camera, viewport);
        }

        DrawLine(context, pen, new Point3D(position.X, position.Y, position.Z),
            new Point3D(position.X, position.Y, position.Z + size * 3d), camera, viewport);
    }

    /// <summary>Position and counters in the lower left corner.</summary>
    private void DrawReadout(DrawingContext context, string readout, ViewportSize viewport,
                             double pixelsPerDip)
    {
        FormattedText text = Text(readout, _overlayBrush, OverlayFontSize, pixelsPerDip);

        context.DrawText(text, new Point(OverlayMargin, viewport.Height - text.Height - OverlayMargin));
    }

    /// <summary>Project and stroke one machine-space line.</summary>
    private static void DrawLine(DrawingContext context, Pen pen, Point3D from, Point3D to,
                                 ViewerCamera camera, ViewportSize viewport)
    {
        if (!camera.Project(new Vector3((float)from.X, (float)from.Y, (float)from.Z), viewport, out Vector2 start, out _))
            return;

        if (!camera.Project(new Vector3((float)to.X, (float)to.Y, (float)to.Z), viewport, out Vector2 end, out _))
            return;

        context.DrawLine(pen, new Point(start.X, start.Y), new Point(end.X, end.Y));
    }

    /// <summary>
    /// WPF text needs the DPI scale, so every label goes through here instead of calling the
    /// constructor at each site.
    /// </summary>
    private static FormattedText Text(string label, Brush brush, double size, double pixelsPerDip) =>
        new(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            LabelTypeface, size, brush, pixelsPerDip);

    /// <summary>A dashed pen, for a line that is a distance rather than a move of the machine.</summary>
    private static Pen Dashed(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness) { DashStyle = DashStyles.Dash };
        pen.Freeze();

        return pen;
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
