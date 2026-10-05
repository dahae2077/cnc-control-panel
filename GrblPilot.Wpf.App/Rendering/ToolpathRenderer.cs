/*
 * ToolpathRenderer.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Media;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.Wpf.App.Rendering;

/// <summary>
/// Draws the toolpath: the projected line groups, and the executed part of the path on top of them.
/// </summary>
/// <remarks>
/// The projection itself lives in Core (<see cref="ToolpathProjector"/>), so what the renderer does is
/// turn pixel pairs into geometry. One geometry per move type is built per repaint and handed to WPF in
/// a single call, which is the middle ground between a line per segment (thousands of draw calls) and a
/// GPU buffer.
/// <para>
/// Big programs are drawn with a stride while the camera is being moved (see <see cref="Render"/>),
/// because a full repaint of a few hundred thousand moves cannot keep up with a drag. The frame the
/// user settles on is always the complete path.
/// </para>
/// </remarks>
public sealed class ToolpathRenderer
{
    private const double CutThickness = 1.0d;
    private const double RapidThickness = 0.5d;
    private const double RetractThickness = 0.5d;
    private const double ExecutedThickness = 2.0d;

    /// <summary>
    /// Segments drawn from a large program while the camera moves. Measured at about 20 frames per
    /// second for 50k segments on the full path, so a moving frame is limited to this many.
    /// </summary>
    public const int MovingSegmentBudget = 8000;

    private readonly ToolpathProjection _projection = new();

    /// <summary>
    /// Project the toolpath for the current camera and draw it.
    /// </summary>
    /// <param name="moving">
    /// True while the user is dragging or zooming: a program with more than
    /// <see cref="MovingSegmentBudget"/> moves is then drawn with a stride, so the drag stays
    /// responsive.
    /// </param>
    public void Render(DrawingContext context, ToolpathGeometry geometry, ViewerCamera camera,
                       ViewportSize viewport, IGCodeViewerConfig config, int executedSegments,
                       bool moving = false)
    {
        ToolpathProjector.Project(geometry, camera, viewport, executedSegments, _projection,
            moving ? ToolpathProjector.StrideFor(geometry.SegmentCount, MovingSegmentBudget) : 1);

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
                // WPF has no EndFigure: the closed flag is the third BeginFigure argument, and LineTo
                // carries "stroked"/"smooth join" (measured — Avalonia's two-argument forms do not
                // exist here).
                stream.BeginFigure(new Point(segments[i], segments[i + 1]), false, false);
                stream.LineTo(new Point(segments[i + 2], segments[i + 3]), true, false);
            }
        }

        // Frozen: WPF re-pays for a Freezable's resources on every frame otherwise.
        geometry.Freeze();

        context.DrawGeometry(null, Pen(argb, thickness), geometry);
    }

    /// <summary>A frozen pen for one stroke — the same reason as the geometry.</summary>
    private static Pen Pen(uint argb, double thickness)
    {
        var brush = new SolidColorBrush(ArgbColor.FromUint32(argb));
        brush.Freeze();

        var pen = new System.Windows.Media.Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }
}
