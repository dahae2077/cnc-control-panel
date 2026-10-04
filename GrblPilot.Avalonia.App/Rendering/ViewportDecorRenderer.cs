using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Media;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.Avalonia.App.Rendering;

/// <summary>
/// Draws what sits around the toolpath: the grid, the work axes, the toolpath bounds, the tool
/// position and the readout over it.
/// </summary>
/// <remarks>
/// Everything is projected with the same camera as the path, so the decorations and the geometry
/// stay aligned. The machine's travel envelope is not drawn: nothing in the app knows the
/// machine limits yet (<c>docs/gcode-viewer-design.md</c> §7.2).
/// </remarks>
public sealed class ViewportDecorRenderer
{
    private const double GridSpacingMillimetres = 10d;
    private const double AxisLengthMillimetres = 20d;
    private const double ToolMarkerMillimetres = 4d;
    private const double OverlayFontSize = 12d;
    private const double OverlayMargin = 6d;

    private static readonly IBrush GridBrush = new SolidColorBrush(Color.FromArgb(60, 150, 150, 150));
    private static readonly IBrush AxisXBrush = new SolidColorBrush(Color.FromRgb(0xD3, 0x2F, 0x2F));
    private static readonly IBrush AxisYBrush = new SolidColorBrush(Color.FromRgb(0x38, 0x8E, 0x3C));
    private static readonly IBrush AxisZBrush = new SolidColorBrush(Color.FromRgb(0x19, 0x76, 0xD2));
    private static readonly IBrush OverlayBrush = new SolidColorBrush(Color.FromArgb(220, 230, 230, 230));

    private readonly Pen _gridPen = new(GridBrush, 0.5d);
    private readonly Pen _axisXPen = new(AxisXBrush, 1.5d);
    private readonly Pen _axisYPen = new(AxisYBrush, 1.5d);
    private readonly Pen _axisZPen = new(AxisZBrush, 1.5d);

    /// <summary>Draw the decorations for the current camera.</summary>
    /// <param name="toolPosition">Machine position of the tool, in millimetres.</param>
    /// <param name="readout">Line shown in the corner; empty draws nothing.</param>
    /// <param name="envelope">
    /// The machine's travel limits as a box in machine coordinates, or null while they are
    /// unknown. Dashed, so it cannot be mistaken for the toolpath bounds.
    /// </param>
    public void Render(DrawingContext context, GcodeBoundingBox bounds, ViewerCamera camera,
                       ViewportSize viewport, IGCodeViewerConfig config, Point3D toolPosition,
                       string readout, GcodeBoundingBox? envelope = null)
    {
        if (config.ShowGrid)
            DrawGrid(context, bounds, camera, viewport);

        if (config.ShowWorkEnvelope && envelope != null)
            DrawBox(context, envelope, camera, viewport, GridBrush, 1.5d, dashed: true);

        if (config.ShowAxes)
            DrawAxes(context, camera, viewport);

        if (config.ShowBoundingBox)
            DrawBox(context, bounds, camera, viewport,
                new SolidColorBrush(Color.FromUInt32(config.GridColor)), 1d, dashed: false);

        DrawTool(context, toolPosition, camera, viewport, config);

        if (config.ShowTextOverlay && readout.Length > 0)
            DrawReadout(context, readout, viewport);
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

    /// <summary>An axis-aligned box in machine coordinates, as twelve edges.</summary>
    private void DrawBox(DrawingContext context, GcodeBoundingBox bounds, ViewerCamera camera,
                         ViewportSize viewport, IBrush brush, double thickness, bool dashed)
    {
        var pen = new Pen(brush, thickness);

        if (dashed)
            pen.DashStyle = DashStyle.Dash;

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
    private void DrawTool(DrawingContext context, Point3D position, ViewerCamera camera,
                          ViewportSize viewport, IGCodeViewerConfig config)
    {
        var pen = new Pen(new SolidColorBrush(Color.FromUInt32(config.ToolOriginColor)), 1.5d);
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
    private static void DrawReadout(DrawingContext context, string readout, ViewportSize viewport)
    {
        var text = new FormattedText(readout, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            Typeface.Default, OverlayFontSize, OverlayBrush);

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
}
