/*
 * ToolpathLayer.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.UI.Features.Viewer;

namespace GrblPilot.App.Rendering;

/// <summary>
/// The visuals a toolpath viewport paints into: the path, one visual to a slice of it, and — last, so
/// that it composites over all of them — the one the overlay is drawn into.
/// </summary>
/// <remarks>
/// A layer of its own rather than the control's drawing because WPF retains what a visual was last
/// drawn with, and that retention is what makes the painting affordable (see <see cref="Draw"/>). The
/// control hands these visuals over unchanged (<c>VisualChildrenCount</c>/<c>GetVisualChild</c>), so
/// nothing here knows about layout, input or gestures.
/// </remarks>
internal sealed class ToolpathLayer
{
    /// <summary>How many slices the complete path is painted in when one frame cannot hold it.</summary>
    private const int SliceCount = 16;

    private readonly FrameworkElement _owner;
    private readonly VisualCollection _visuals;
    private readonly ToolpathRenderer _toolpath = new();

    /// <summary>What the painted path was drawn from, so any change to it starts the painting over.</summary>
    private (int Segments, int Executed, long Camera, int Width, int Height, bool Dark) _painted;

    /// <summary>True once the visuals hold a complete painting of the path.</summary>
    private bool _complete;

    /// <summary>How many slices of the complete path have been painted; one more each frame.</summary>
    private int _slices;

    /// <summary>A layer of visuals belonging to <paramref name="owner"/>, which is what hands them to WPF.</summary>
    public ToolpathLayer(FrameworkElement owner)
    {
        _owner = owner;
        _visuals = new VisualCollection(owner);
    }

    /// <summary>How many visuals the owner has to report as its children.</summary>
    public int Count => _visuals.Count;

    /// <summary>The child the owner reports for <paramref name="index"/>.</summary>
    public Visual At(int index) => _visuals[index];

    /// <summary>
    /// How many of the visuals hold the path. The collection also holds one for the overlay, which is
    /// last so that it composites over everything the path is drawn into.
    /// </summary>
    private int PathCount => Math.Max(0, _visuals.Count - 1);

    /// <summary>
    /// Draw the path into the visuals the owner hands to WPF: coarsely while the camera moves, and —
    /// once it has settled — the complete path in slices, one slice a frame.
    /// </summary>
    /// <param name="strided">
    /// True while a large program cannot be drawn in full every frame: the camera is moving, the tool
    /// marker is animating, or a job is running (its highlight changes on every line).
    /// </param>
    /// <param name="redraw">
    /// Asks the owner for another frame; the rest of the slices arrive on it. One slice a frame keeps
    /// the frame the camera settles on from costing what the whole path costs.
    /// </param>
    /// <remarks>
    /// WPF keeps what a visual was last drawn with, so a slice is paid for once and every later repaint
    /// composites it. The frame the camera settles on is the expensive one: the facing sample's complete
    /// path paints 137,000 px, about 150 ms (measured), and sixteen slices leave every frame around ten
    /// milliseconds while the whole path is there a quarter of a second later. That retention is what a
    /// running job needs too — while the marker moves and the highlight grows, the path visuals are not
    /// touched at all. A path that fits a moving frame's budget is drawn whole, in one slice, so nothing
    /// changes for a program that was never slow.
    /// </remarks>
    public void Draw(GCodeViewerViewModel viewModel, ViewportSize viewport, bool strided, Action redraw)
    {
        (int Segments, int Executed, long Camera, int Width, int Height, bool Dark) signature = (
            viewModel.Geometry.SegmentCount, viewModel.ExecutedSegmentCount, CameraKey(viewModel),
            (int)viewport.Width, (int)viewport.Height, viewModel.Config.BlackBackground);

        // Slices are worth it only while the complete path does not fit one frame; a path that does is
        // drawn whole into the one visual.
        int wanted = strided ||
                     ToolpathProjector.StrideForLength(viewModel.Geometry, viewModel.Camera, viewport,
                         ToolpathRenderer.MovingPixelBudget) > 1
            ? SliceCount
            : 1;

        if (_painted != signature || _visuals.Count != wanted + 1)
        {
            _painted = signature;
            _slices = 0;
            _complete = false;

            if (_visuals.Count != wanted + 1)
            {
                _visuals.Clear();

                // One more than the slices: the overlay's, kept last.
                for (int i = 0; i <= wanted; i++)
                    _visuals.Add(new DrawingVisual());
            }
        }

        if (strided)
        {
            // The camera is moving, so whatever is painted is stale at once: the budgeted path goes into
            // the first visual and the others are emptied.
            _slices = 0;
            _complete = false;
            Paint(viewModel, viewport, visual: 0, slice: 0, slices: 1, moving: true);

            for (int i = 1; i < PathCount; i++)
                Clear(i);

            return;
        }

        if (_complete)
            return;

        Paint(viewModel, viewport, _slices, _slices, PathCount, moving: false);

        if (++_slices < PathCount)
            _owner.Dispatcher.BeginInvoke(DispatcherPriority.Render, redraw);
        else
            _complete = true;
    }

    /// <summary>
    /// Draw over the path, into the visual this layer keeps last: the measurement and the readout that
    /// follows the pointer.
    /// </summary>
    /// <remarks>
    /// A call of its own, and a visual of its own, because the path would otherwise be painted across the
    /// readout — and the readout is wanted exactly where the path is.
    /// </remarks>
    public void DrawOverlay(ViewportDecorRenderer decor, IGCodeViewerConfig config, ViewerCamera camera,
                            ViewportSize viewport, IReadOnlyList<ViewerMeasurement> measurements,
                            ViewerMeasurement? pending, ViewerPointerReadout? readout, double pixelsPerDip)
    {
        if (_visuals.Count == 0)
            return;

        using DrawingContext context = ((DrawingVisual)_visuals[_visuals.Count - 1]).RenderOpen();

        decor.RenderOverlay(context, config, camera, viewport, measurements, pending, readout, pixelsPerDip);
    }

    /// <summary>Paint one slice of the path into one of the visuals this layer owns.</summary>
    private void Paint(GCodeViewerViewModel viewModel, ViewportSize viewport, int visual, int slice,
                       int slices, bool moving)
    {
        int count = viewModel.Geometry.SegmentCount;
        int from = moving ? 0 : (int)((long)count * slice / slices);
        int to = moving ? -1 : (int)((long)count * (slice + 1) / slices);

        using DrawingContext context = ((DrawingVisual)_visuals[visual]).RenderOpen();

        _toolpath.Render(context, viewModel.Geometry, viewModel.Camera, viewport,
            viewModel.Config, viewModel.ExecutedSegmentCount, moving, from, to,
            viewModel.MachineEnvelope, viewModel.Measure.HighlightedLine);
    }

    /// <summary>Empty one of the path visuals.</summary>
    private void Clear(int visual) => ((DrawingVisual)_visuals[visual]).RenderOpen().Close();

    /// <summary>The camera state and the slice a painted path depends on.</summary>
    private static long CameraKey(GCodeViewerViewModel viewModel)
    {
        ViewerCamera camera = viewModel.Camera;

        return BitConverter.DoubleToInt64Bits(camera.Yaw)
            ^ BitConverter.DoubleToInt64Bits(camera.Pitch)
            ^ BitConverter.DoubleToInt64Bits(camera.Distance)
            ^ BitConverter.DoubleToInt64Bits(camera.Target.X + camera.Target.Y * 3d + camera.Target.Z * 7d)
            ^ camera.ViewMode
            ^ ViewKey(viewModel);
    }

    /// <summary>
    /// What the slice, the machine's travel and the picked line put into that key. They are in the key
    /// because any of them changes what is drawn — the plane hides moves, the travel decides which of them
    /// are drawn as overruns, the picked line which of them is drawn emphasized — without changing the
    /// geometry, the camera or anything else the key already holds. A change the key misses is a change the
    /// paint never hears about.
    /// </summary>
    private static long ViewKey(GCodeViewerViewModel viewModel)
    {
        IGCodeViewerConfig config = viewModel.Config;

        long key = viewModel.Measure.HighlightedLine * 31L;

        if (config.SliceEnabled)
        {
            key ^= BitConverter.DoubleToInt64Bits(config.SlicePosition)
                ^ config.SliceAxis * 3L
                ^ (config.SliceKeepAbove ? 1L : 0L);
        }

        if (viewModel.MachineEnvelope is not { } envelope)
            return key;

        return key
            ^ BitConverter.DoubleToInt64Bits(envelope.Min[0] + envelope.Max[0])
            ^ BitConverter.DoubleToInt64Bits(envelope.Min[1] + envelope.Max[1])
            ^ BitConverter.DoubleToInt64Bits(envelope.Min[2] + envelope.Max[2]);
    }
}
