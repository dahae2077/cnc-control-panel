using Avalonia;
using Avalonia.Media;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.Avalonia.App.Rendering;

/// <summary>
/// Draws the toolpath: the projected line groups, and the executed part of the path on top of
/// them.
/// </summary>
/// <remarks>
/// The projection itself lives in Core (<see cref="ToolpathProjector"/>), so what the renderer
/// does is turn pixel pairs into geometry. One geometry per move type is built per repaint and
/// handed to Avalonia in a single call, which is the middle ground between a line per segment
/// (thousands of draw calls) and a GPU buffer. Very large programs will want the batched Skia
/// path described in <c>docs/gcode-viewer-design.md</c> §4.5.
/// </remarks>
public sealed class ToolpathRenderer
{
    private const double CutThickness = 1.0d;
    private const double RapidThickness = 0.5d;
    private const double RetractThickness = 0.5d;
    private const double ExecutedThickness = 2.0d;

    private readonly ToolpathProjection _projection = new();

    /// <summary>Project the toolpath for the current camera and draw it.</summary>
    public void Render(DrawingContext context, ToolpathGeometry geometry, ViewerCamera camera,
                       ViewportSize viewport, IGCodeViewerConfig config, int executedSegments)
    {
        ToolpathProjector.Project(geometry, camera, viewport, executedSegments, _projection);

        DrawGroup(context, _projection.Rapid, _projection.RapidLength,
            config.RapidMotionColor, RapidThickness);
        DrawGroup(context, _projection.Retract, _projection.RetractLength,
            config.RetractMotionColor, RetractThickness);
        DrawGroup(context, _projection.Cut, _projection.CutLength,
            config.CutMotionColor, CutThickness);

        // The executed prefix goes last so it stays visible over the path it traces.
        if (config.RenderExecuted)
        {
            DrawGroup(context, _projection.Executed, _projection.ExecutedLength,
                config.HighlightColor, ExecutedThickness);
        }
    }

    /// <summary>Build one geometry from a pixel-pair buffer and stroke it.</summary>
    private static void DrawGroup(DrawingContext context, float[] segments, int length,
                                  uint argb, double thickness)
    {
        if (length < 4)
            return;

        var geometry = new StreamGeometry();

        using (StreamGeometryContext stream = geometry.Open())
        {
            for (int i = 0; i + 3 < length; i += 4)
            {
                stream.BeginFigure(new Point(segments[i], segments[i + 1]), false);
                stream.LineTo(new Point(segments[i + 2], segments[i + 3]));
                stream.EndFigure(false);
            }
        }

        var pen = new Pen(new SolidColorBrush(Color.FromUInt32(argb)), thickness);
        context.DrawGeometry(null, pen, geometry);
    }
}
