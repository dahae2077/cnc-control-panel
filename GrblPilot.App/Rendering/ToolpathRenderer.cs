/*
 * ToolpathRenderer.cs - part of ioSender App (WPF)
 *
 * v0.03 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Media;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.App.Rendering;

/// <summary>
/// Draws the toolpath: the projected line groups, and the executed part of the path on top of them.
/// </summary>
/// <remarks>
/// The projection itself lives in Core (<see cref="ToolpathProjector"/>), so what the renderer does is
/// turn pixel pairs into geometry. One geometry per move type is built per repaint and handed to WPF in
/// a single call, which is the middle ground between a line per segment (thousands of draw calls) and a
/// GPU buffer — and, because consecutive segments are joined into one figure (see
/// <see cref="BuildGeometry"/>), also the cheap end of that middle ground: WPF charges by figure.
/// <para>
/// Big programs are drawn with a stride while the camera is moving (see <see cref="Render"/>), because a
/// full repaint of a few hundred thousand moves cannot keep up with a drag. The frame the user settles
/// on is always the complete path.
/// </para>
/// </remarks>
public sealed class ToolpathRenderer
{
    private const double CutThickness = 1.0d;
    private const double RapidThickness = 0.5d;
    private const double RetractThickness = 0.5d;
    private const double ExecutedThickness = 2.0d;

    /// <summary>
    /// Pixel distance within which two endpoints count as the same point, so that a run of segments
    /// becomes one figure.
    /// </summary>
    /// <remarks>
    /// A program's moves meet exactly — one ends where the next begins — but they reach the renderer
    /// through a single-precision projection, so the join is a comparison with a slack that cannot be
    /// seen at these scales rather than an equality test.
    /// </remarks>
    private const float JoinEpsilon = 0.01f;

    /// <summary>
    /// How much path, in pixels, a frame drawn while the camera moves may put on screen.
    /// </summary>
    /// <remarks>
    /// A budget counted in segments does not work: what a frame costs is the length of what it paints,
    /// and a program of a few thousand segments can still paint 137,000 px of screen (the facing sample:
    /// 150 ms a frame, 6.6 FPS) while another of 50,000 paints 7,000 px and holds the 60 Hz cap. At the
    /// measured cost of about 1.1 µs a pixel, this budget is a frame of about 9 ms — and it is what a
    /// running job draws with too, because a job draws the same way (see
    /// <see cref="ToolpathProjector.StrideForLength"/>).
    /// </remarks>
    public const int MovingPixelBudget = 8_000;

    private readonly ToolpathProjection _projection = new();

    /// <summary>
    /// Project the toolpath for the current camera and draw it.
    /// </summary>
    /// <param name="moving">
    /// True while the camera is moving or a job is running: a program that paints more than
    /// <see cref="MovingPixelBudget"/> pixels is then drawn with a stride, so the frame stays inside its
    /// budget.
    /// </param>
    /// <param name="from">First segment to draw; a slice of the complete path starts here.</param>
    /// <param name="to">One past the last segment to draw, or -1 for the rest of the program.</param>
    /// <param name="envelope">
    /// The machine's travel, or null while it is unknown. Moves that leave it are drawn over the path in
    /// the alarm colour, because they are what the machine cannot make.
    /// </param>
    /// <param name="pickedLine">
    /// The program line the listing has picked, or 0. Its move is drawn over everything else, so the
    /// operator can find on the path the line they are reading.
    /// </param>
    public void Render(DrawingContext context, ToolpathGeometry geometry, ViewerCamera camera,
                       ViewportSize viewport, IGCodeViewerConfig config, int executedSegments,
                       bool moving = false, int from = 0, int to = -1, GcodeBoundingBox? envelope = null,
                       uint pickedLine = 0)
    {
        ToolpathProjector.Project(geometry, camera, viewport, executedSegments, _projection,
            moving ? ToolpathProjector.StrideForLength(geometry, camera, viewport, MovingPixelBudget) : 1,
            from, to,
            // What is drawn is what the slice keeps, which is where the plane stands rather than where the
            // moves were written — the projector cuts a crossing move at it (see ToolpathSlice).
            new ToolpathSlice(config.SliceEnabled, config.SliceAxis, config.SlicePosition, config.SliceKeepAbove),
            // A box nobody has concluded says nothing about where the machine goes, so it is not handed on
            // as one (see TravelLimits.IsKnown).
            TravelLimits.IsKnown(envelope) ? envelope : null,
            pickedLine);

        DrawGroup(context, _projection.Rapid, _projection.RapidLength,
            config.RapidMotionColor, RapidThickness);
        DrawGroup(context, _projection.Retract, _projection.RetractLength,
            config.RetractMotionColor, RetractThickness);
        DrawGroup(context, _projection.Cut, _projection.CutLength,
            config.CutMotionColor, CutThickness);

        // The executed prefix goes over the path so it stays visible on it.
        if (config.RenderExecuted)
        {
            DrawGroup(context, _projection.Executed, _projection.ExecutedLength,
                config.HighlightColor, ExecutedThickness);
        }

        const double overrunThickness = 2.5d;

        // The moves that leave the machine's travel go last and thicker than anything else: they are what
        // the operator has to see before the machine is asked to make them.
        DrawGroup(context, _projection.Outside, _projection.OutsideLength,
            config.OverrunMotionColor, overrunThickness);

        const double pickedThickness = 3.0d;

        // The move the operator picked in the listing is drawn over everything, thickest of all: it is what
        // they are looking for on the path, and it can be a move that leaves the travel as well.
        DrawGroup(context, _projection.Picked, _projection.PickedLength,
            config.HighlightColor, pickedThickness);
    }

    /// <summary>Build one geometry from a pixel-pair buffer and stroke it.</summary>
    private static void DrawGroup(DrawingContext context, float[] segments, int length,
                                  uint argb, double thickness)
    {
        if (length < 4)
            return;

        context.DrawGeometry(null, Pen(argb, thickness), BuildGeometry(segments, length));
    }

    /// <summary>
    /// Turn a buffer of pixel pairs (x1, y1, x2, y2) into one geometry: a figure per run of segments
    /// whose endpoints meet.
    /// </summary>
    /// <remarks>
    /// Joining the runs is what makes the toolpath affordable to draw, because WPF pays by figure and
    /// not only by line. Measured (2026-10-07, 1200x800, the same 50,000 segments either way): 11.5 ms
    /// to build and 65 ms to rasterise as one figure per segment, against 2.4 ms and 19 ms as one
    /// figure per run. A program whose moves do not touch — every pass of a facing raster is separated
    /// by a retract — simply ends up with more figures, and can never be worse than one per segment.
    /// </remarks>
    public static StreamGeometry BuildGeometry(float[] segments, int length)
    {
        var geometry = new StreamGeometry();

        using (StreamGeometryContext stream = geometry.Open())
        {
            bool open = false;
            float endX = 0f;
            float endY = 0f;

            for (int i = 0; i + 3 < length; i += 4)
            {
                float x1 = segments[i];
                float y1 = segments[i + 1];

                if (!open || MathF.Abs(x1 - endX) > JoinEpsilon || MathF.Abs(y1 - endY) > JoinEpsilon)
                {
                    // WPF has no EndFigure: the closed flag is the third BeginFigure argument, and
                    // LineTo carries "stroked"/"smooth join" (measured — Avalonia's two-argument
                    // forms do not exist here).
                    stream.BeginFigure(new Point(x1, y1), false, false);
                    open = true;
                }

                stream.LineTo(new Point(segments[i + 2], segments[i + 3]), true, false);

                endX = segments[i + 2];
                endY = segments[i + 3];
            }
        }

        // Frozen: WPF re-pays for a Freezable's resources on every frame otherwise.
        geometry.Freeze();

        return geometry;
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
