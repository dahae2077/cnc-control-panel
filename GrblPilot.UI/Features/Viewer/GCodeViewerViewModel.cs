/*
 * GCodeViewerViewModel.cs - part of ioSender UI library
 *
 * The 3D toolpath pane: what the view binds to. The state it stands for is held by a collaborator to a
 * concern, and each of them is re-published here under the name the view knows.
 *
 * v0.09 / 2026-10-17 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.Collections.ObjectModel;
using System.Numerics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Services;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// The 3D view: the toolpath of the loaded program, the camera, how far the machine has got, and what
/// the pointer is over.
/// </summary>
/// <remarks>
/// <para>
/// This is the pane's surface, not its machinery. Each concern is a collaborator of its own — the program
/// (<see cref="ViewerProgram"/>), the camera (<see cref="ViewerCameraController"/>), the machine's place on
/// the path (<see cref="ViewerFollow"/>), the preview (<see cref="ViewerPlayback"/>), the pointer and its
/// listing (<see cref="ViewerPointer"/>, <see cref="ViewerMeasurementListing"/>), the measurement tool's
/// shape (<see cref="ViewerMeasureTool"/>), the machine's reach (<see cref="ViewerEnvelope"/>), the plane
/// the path is cut with (<see cref="ViewerSlice"/>) and the distances one walk over it finds
/// (<see cref="ViewerPathWalk"/>) — and this class holds them together and decides what follows from a
/// change.
/// </para>
/// <para>
/// The surface is flat on purpose: the view binds straight to this object, so a member the operator can see
/// is a member here, spelled the same way whether a collaborator holds it or not. The machine's place on the
/// path and the preview are one surface here too, because the view has room for one tool: while the preview
/// is up (<see cref="IsPlaybackActive"/>) the marker, the progress highlight and the line are the preview's,
/// and the moment it is taken down they are the machine's again. Everything is set on the UI thread;
/// geometry is built off it (<see cref="ViewerProgram"/>) and published back on it, so the renderer never
/// reads a half-built toolpath.
/// </para>
/// </remarks>
public partial class GCodeViewerViewModel : ObservableObject, IDisposable
{
    private readonly IGCodeViewerConfig _config;
    private readonly ViewerProgram _program;
    private readonly ViewerCameraController _camera;
    private readonly ViewerFollow _follow;
    private readonly ViewerPlayback _playback;
    private readonly ViewerPointer _pointer;
    private readonly ViewerEnvelope _envelope;
    private readonly ViewerSlice _slice;
    private readonly ViewerMeasureTool _measure;
    private readonly ViewerPathWalk _walk;
    private readonly ViewerMeasurementListing _listing;
    private readonly IClipboardService _clipboard;
    private readonly ILocalizationService? _localization;

    public GCodeViewerViewModel(IViewerProgramLoader loader, IJobRunner jobRunner,
                                IControllerProtocol controller, IMachineState machine,
                                IUiDispatcher dispatcher, IGCodeViewerConfig config,
                                IClipboardService clipboard, IThemeService? theme = null,
                                ILocalizationService? localization = null)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _clipboard = clipboard ?? throw new ArgumentNullException(nameof(clipboard));
        _localization = localization;

        _program = new ViewerProgram(loader, jobRunner, dispatcher, config);
        _camera = new ViewerCameraController(config);
        _follow = new ViewerFollow(jobRunner, controller, dispatcher);
        _playback = new ViewerPlayback(dispatcher, config);
        _pointer = new ViewerPointer(config);
        _envelope = new ViewerEnvelope(machine);
        _slice = new ViewerSlice(config, () => _program.Geometry);
        _measure = new ViewerMeasureTool(config);
        _walk = new ViewerPathWalk(() => _program.Geometry, () => _envelope.Box);
        _listing = new ViewerMeasurementListing(clipboard);

        // The viewer paints in the application's colours, and follows the theme being switched while it
        // is open. It is the viewer that does this rather than the settings panel: the panel is built
        // when it is opened, and a viewer without it still has colours to draw with.
        ApplyTheme(theme);
        if (theme is not null)
            theme.Changed += (_, _) => ApplyTheme(theme);

        // The view binds to this view model, so what a collaborator publishes is re-announced from here —
        // which is what makes a canvas or a readout listening to this one object hear all of it.
        _program.PropertyChanged += OnCollaboratorChanged;
        _camera.PropertyChanged += OnCollaboratorChanged;
        _follow.PropertyChanged += OnCollaboratorChanged;
        _pointer.PropertyChanged += OnCollaboratorChanged;
        _playback.PropertyChanged += OnPlaybackChanged;
        _slice.Changed += OnSurfaceNamesChanged;
        _measure.Changed += OnSurfaceNamesChanged;

        _program.GeometryReplaced += OnGeometryReplaced;

        // The listing is a line per measurement, and a line carries the two actions that take it, so it is
        // rebuilt out of the measurements whenever one is taken or dropped.
        _pointer.Measurements.CollectionChanged += (_, _) => RebuildMeasurementRows();
    }

    /// <summary>Viewer options (colours, toggles, tool shape) the view and the renderer read.</summary>
    public IGCodeViewerConfig Config => _config;

    /// <summary>Camera the view projects with.</summary>
    public ViewerCamera Camera => _camera.Camera;

    // ── The loaded program ──────────────────────────────

    /// <summary>The toolpath snapshot the viewport draws.</summary>
    public ToolpathGeometry Geometry => _program.Geometry;

    /// <summary>Bounds of the loaded toolpath, in millimetres. Zeroed when no program is loaded.</summary>
    public GcodeBoundingBox Bounds => _program.Bounds;

    /// <summary>True when the loaded program has at least one drawable move.</summary>
    public bool HasToolpath => _program.HasToolpath;

    /// <summary>Number of segments in the loaded toolpath.</summary>
    public int SegmentCount => _program.SegmentCount;

    /// <summary>Number of cutting segments.</summary>
    public int CutCount => _program.CutCount;

    /// <summary>Number of rapid segments.</summary>
    public int RapidCount => _program.RapidCount;

    /// <summary>Number of canned-cycle retract segments.</summary>
    public int RetractCount => _program.RetractCount;

    /// <summary>
    /// Build the toolpath for a whole program. CPU bound: the caller runs this away from the UI thread and
    /// marshals back for the assignment that follows.
    /// </summary>
    /// <param name="lines">Program lines, as read from the file.</param>
    [RelayCommand]
    private void Render(IReadOnlyList<string>? lines) => _program.Load(lines ?? []);

    /// <summary>Drop the toolpath, the progress highlight and anything picked on it.</summary>
    [RelayCommand]
    private void Clear() => _program.Clear();

    // ── Where the machine is ────────────────────────────

    /// <summary>Machine position of the tool, as last reported by the controller.</summary>
    public Point3D ToolPosition => _follow.ToolPosition;

    /// <summary>
    /// Where the viewport draws the tool: the preview's position while one is playing, and otherwise the
    /// reported position — or, for the moment it takes to travel to a position that has just been
    /// reported, a point on the way to it.
    /// </summary>
    public Point3D ToolMarker => _playback.IsActive ? _playback.Marker : _follow.ToolMarker;

    /// <summary>
    /// Segments already finished, drawn as the progress overlay: the preview's while one is playing, and
    /// otherwise the machine's. The segment under the tool is not one of them — the highlight is what is
    /// behind the tool.
    /// </summary>
    public int ExecutedSegmentCount =>
        _playback.IsActive ? _playback.ExecutedSegments : _follow.ExecutedSegmentCount;

    /// <summary>
    /// True while a large path cannot be drawn in full every frame: the preview is running, or the marker
    /// is travelling to the position the controller last reported.
    /// </summary>
    /// <remarks>
    /// The view has to know: redrawing a large toolpath in full costs tens of milliseconds, so while the
    /// tool is being followed the canvas draws it with a stride and returns to the complete path the
    /// moment this goes back to false.
    /// </remarks>
    public bool IsToolMoving => _playback.IsPlaying || _follow.IsToolMoving;

    /// <summary>
    /// True while the controller is running the program, so the view draws the toolpath coarsely: the
    /// progress highlight changes as the machine moves, and a full repaint per change leaves the UI thread
    /// no room to answer.
    /// </summary>
    public bool IsJobRunning => _follow.IsJobRunning;

    /// <summary>
    /// The line the run has reached, for the views that show progress by line (the program listing): the
    /// preview's line while one is playing, and otherwise the machine's. Derived from the path progress,
    /// so it cannot run ahead of the axes the way the sender's acknowledged-line count does.
    /// </summary>
    public int MachineLine => _playback.IsActive ? _playback.Line : _follow.MachineLine;

    /// <summary>
    /// The machine's travel limits as a box in machine coordinates, or null while they are unknown.
    /// </summary>
    public GcodeBoundingBox? MachineEnvelope => _envelope.Box;

    /// <summary>True when the machine's travel limits are known.</summary>
    public bool HasMachineEnvelope => _envelope.IsKnown;

    /// <summary>
    /// The moves of the loaded program that leave the machine's travel, in program order (see
    /// <see cref="ViewerPathWalk"/>).
    /// </summary>
    public IReadOnlyList<TravelOverrun> TravelOverruns => _walk.Overruns;

    /// <summary>How far the loaded program's cutting moves travel, in millimetres.</summary>
    public double CutLength => _walk.CutLength;

    /// <summary>How far the loaded program's rapid moves travel, in millimetres.</summary>
    public double RapidLength => _walk.RapidLength;

    // ── Playing the program through ─────────────────────

    /// <summary>True while the preview is up — running, paused, or scrubbed to a point.</summary>
    public bool IsPlaybackActive => _playback.IsActive;

    /// <summary>True while the preview's clock is running.</summary>
    public bool IsPlaying => _playback.IsPlaying;

    /// <summary>True when there is a path to play.</summary>
    public bool CanPlay => _playback.HasTimeline;

    /// <summary>Seconds into the preview's run.</summary>
    public double PlaybackElapsed => _playback.ElapsedSeconds;

    /// <summary>Seconds the preview's run takes, as the program describes it.</summary>
    public double PlaybackTotal => _playback.TotalSeconds;

    /// <summary>
    /// How much of the run is behind the clock, 0 to 1. Written to by the timeline slider, which is what
    /// makes scrubbing a run the operator can drag through.
    /// </summary>
    public double PlaybackProgress
    {
        get => _playback.Progress;
        set => _playback.SeekFraction(value);
    }

    /// <summary>How many times real time the preview's clock runs at.</summary>
    public double PlaybackSpeed
    {
        get => _playback.Speed;
        set => _playback.Speed = value;
    }

    /// <summary>The run's clock, elapsed and total, for the toolbar's readout.</summary>
    public string PlaybackClock => $"{Clock(PlaybackElapsed)} / {Clock(PlaybackTotal)}";

    /// <summary>The word the play/pause button shows, which follows the language in force.</summary>
    public string PlaybackButtonText => IsPlaying
        ? Localized("Viewer_Pause", "Pause")
        : Localized("Viewer_Play", "Play");

    /// <summary>Start the preview — or hold it, when it is already running.</summary>
    [RelayCommand]
    private void TogglePlayback() => _playback.TogglePlay();

    /// <summary>Put the preview back to the start and take it down.</summary>
    [RelayCommand]
    private void StopPlayback() => _playback.Stop();

    /// <summary>A moment as <c>m:ss</c>, so a short program and a long one read the same way.</summary>
    private static string Clock(double seconds) =>
        TimeSpan.FromSeconds(Math.Max(0d, seconds)).ToString(@"m\:ss");

    /// <summary>A word from the application's resources, or <paramref name="fallback"/> when there is none.</summary>
    private string Localized(string key, string fallback) =>
        _localization?.GetString(key, fallback) ?? fallback;

    // ── Looking at it ───────────────────────────────────

    /// <summary>True once a view has been saved, so <see cref="RestoreViewCommand"/> has something to put back.</summary>
    public bool CanRestoreView => _camera.CanRestoreView;

    /// <summary>
    /// Tell the camera how big the surface is. Fitting needs the aspect ratio, and only the view knows it.
    /// </summary>
    public void SetViewport(ViewportSize viewport) => _camera.SetViewport(viewport);

    /// <summary>
    /// Apply one frame of a navigation drag from the viewport (see <see cref="ViewerNavigation"/>).
    /// </summary>
    /// <param name="drag">Gesture the drag is.</param>
    /// <param name="dxPixels">Pointer movement since the previous frame, in pixels.</param>
    /// <param name="dyPixels">Pointer movement since the previous frame, in pixels.</param>
    public void Navigate(ViewerDrag drag, double dxPixels, double dyPixels) =>
        _camera.Navigate(drag, dxPixels, dyPixels);

    /// <summary>
    /// Zoom by mouse-wheel notches about the pointer, so the detail under it stays under it
    /// (see <see cref="ViewerCamera.ZoomAt"/>).
    /// </summary>
    /// <param name="notches">Wheel notches; positive zooms in.</param>
    /// <param name="screen">Pointer position in pixels, from the top left corner of the viewport.</param>
    public void ZoomAtPointer(double notches, Vector2 screen) => _camera.ZoomAtPointer(notches, screen);

    /// <summary>Frame the whole toolpath in the viewport.</summary>
    [RelayCommand]
    private void FitToView() => _camera.FitToBox(_program.Bounds);

    /// <summary>Snap the camera to one of the plane views (see <see cref="ViewerCamera.Mode3D"/>).</summary>
    /// <remarks>
    /// Kept for callers that have the mode as a value (the view cube works out which side was clicked).
    /// The toolbar has one button per view instead: XAML hands a command parameter over as a
    /// <em>string</em>, and passing that to a command that takes an int left all four buttons failing to
    /// bind — and therefore dead.
    /// </remarks>
    [RelayCommand]
    private void SetViewMode(int viewMode) => _camera.SetViewMode(viewMode);

    /// <summary>The free view ("3D").</summary>
    [RelayCommand]
    private void SetView3D() => _camera.SetViewMode(ViewerCamera.Mode3D);

    /// <summary>The top view (XY plane).</summary>
    [RelayCommand]
    private void SetViewXY() => _camera.SetViewMode(ViewerCamera.ModeXY);

    /// <summary>The front view (XZ plane).</summary>
    [RelayCommand]
    private void SetViewXZ() => _camera.SetViewMode(ViewerCamera.ModeXZ);

    /// <summary>The right view (YZ plane).</summary>
    [RelayCommand]
    private void SetViewYZ() => _camera.SetViewMode(ViewerCamera.ModeYZ);

    /// <summary>Store the current camera in the viewer settings.</summary>
    [RelayCommand]
    private void SaveView() => _camera.Save();

    /// <summary>Put the camera back where <see cref="SaveViewCommand"/> left it.</summary>
    [RelayCommand]
    private void RestoreView() => _camera.Restore();

    // ── What the pointer is over ────────────────────────

    /// <summary>
    /// The point of the toolpath under the pointer, or null when the pointer is not over it. What the
    /// viewport's pointer readout names.
    /// </summary>
    public ToolpathHit? Hover => _pointer.Hover;

    /// <summary>
    /// The measurements the operator has taken, in the order they were closed. They stay until they are
    /// deleted, so a set of features can be read side by side; the renderer draws every one of them.
    /// </summary>
    public ObservableCollection<ViewerMeasurement> Measurements => _pointer.Measurements;

    /// <summary>
    /// The measurements as the listing shows them: one line each, numbered, carrying that line's copy and
    /// delete (see <see cref="ViewerMeasurementListing"/>).
    /// </summary>
    public ObservableCollection<ViewerMeasurementRow> MeasurementRows => _listing.Rows;

    /// <summary>
    /// The measurement being taken — the points picked so far, fewer than its mode needs — or null while
    /// none is.
    /// </summary>
    public ViewerMeasurement? Pending => _pointer.Pending;

    /// <summary>
    /// The measurement the readout reads against: the one being taken, or the last one taken.
    /// </summary>
    public ViewerMeasurement? Measurement => _pointer.Measurement;

    /// <summary>True while there is a measurement to draw.</summary>
    public bool HasMeasurement => _pointer.HasMeasurement;

    /// <summary>
    /// Raised with the program line of the path under the pointer, when the operator asks the pane for it
    /// (a Ctrl+click, or a double click on the path).
    /// </summary>
    /// <remarks>
    /// An event and not a property: the same line can be asked for twice, and a repeated value announces
    /// nothing. What listens is the shell, which is where the pane and the program listing meet — neither
    /// of them knows about the other.
    /// </remarks>
    public event EventHandler<uint>? LinePicked;

    /// <summary>
    /// Ask which program line of the path is under <paramref name="screen"/>, and say so
    /// (<see cref="LinePicked"/>) when there is one. A press off the path says nothing: the pane is not the
    /// program, and a line invented from a screen position would be one the machine does not run.
    /// </summary>
    /// <param name="screen">Pointer position in pixels, from the top left corner of the viewport.</param>
    public void PickLine(Vector2 screen)
    {
        if (_pointer.Pick(_program.Geometry, Camera, _camera.Viewport, screen) is not { } hit)
            return;

        LinePicked?.Invoke(this, hit.LineNumber);
    }

    /// <summary>Program line the listing has picked, whose move is drawn emphasized; 0 while none is.</summary>
    private uint _highlightedLine;

    /// <summary>
    /// The program line the listing has selected, whose move is drawn emphasized on the path — or 0 while
    /// nothing is selected.
    /// </summary>
    /// <remarks>
    /// Set by the shell from the listing's own selection, which is the only thing that knows which line the
    /// operator is reading. The move itself is found while the path is projected rather than here: the
    /// projector walks every move anyway, so comparing each one's line to this is part of a walk that was
    /// going to happen.
    /// </remarks>
    public uint HighlightedLine
    {
        get => _highlightedLine;
        set
        {
            if (_highlightedLine == value)
                return;

            _highlightedLine = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Shape the measurement tool takes (see <see cref="ViewerMeasureTool"/>). Saved with the rest of the
    /// viewer's options, so the tool comes back the way the operator left it.
    /// </summary>
    public ViewerMeasureMode MeasureMode
    {
        get => _measure.MeasureMode;
        set => _measure.MeasureMode = value;
    }

    /// <summary>True while the measurement tool takes a distance over two points (radio button display).</summary>
    public bool IsMeasureDistance => _measure.IsMeasureDistance;

    /// <summary>True while the measurement tool takes an angle over three points (radio button display).</summary>
    public bool IsMeasureAngle => _measure.IsMeasureAngle;

    /// <summary>Take a distance over two points. The radio's own command, so a click really moves the mode.</summary>
    [RelayCommand]
    private void SetMeasureDistance() => _measure.SetDistance();

    /// <summary>Take an angle over three points.</summary>
    [RelayCommand]
    private void SetMeasureAngle() => _measure.SetAngle();

    /// <summary>
    /// Point the readout at what is under <paramref name="screen"/>: the nearest point of the loaded
    /// toolpath, or nothing when the pointer is not near it.
    /// </summary>
    /// <param name="screen">Pointer position in pixels, from the top left corner of the viewport.</param>
    public void TrackPointer(Vector2 screen) =>
        _pointer.Track(_program.Geometry, Camera, _camera.Viewport, screen);

    /// <summary>Forget the point under the pointer: the pointer has left the viewport.</summary>
    public void EndHover() => _pointer.Leave();

    /// <summary>
    /// Take the point of the path under <paramref name="screen"/> as the next point of the measurement
    /// being taken. The mark that gives it as many points as its mode needs closes it, and it stays drawn
    /// and listed until it is deleted.
    /// </summary>
    /// <param name="screen">Pointer position in pixels, from the top left corner of the viewport.</param>
    public void MarkMeasurementPoint(Vector2 screen) =>
        _pointer.Mark(_program.Geometry, Camera, _camera.Viewport, screen);

    /// <summary>Forget the measurements taken, and the one being taken.</summary>
    [RelayCommand]
    private void ClearMeasurement() => _pointer.Clear();

    /// <summary>Put every measurement's numbers on the clipboard, one to a line.</summary>
    [RelayCommand]
    private void CopyMeasurements() => _clipboard.SetText(_listing.Report(_pointer.Measurements));

    /// <summary>Rebuild the listing: one numbered line per measurement, with that line's own actions.</summary>
    private void RebuildMeasurementRows() =>
        _listing.Rebuild(_pointer.Measurements, measurement => _pointer.Remove(measurement));

    // ── Options of the viewer's own ─────────────────────

    /// <summary>
    /// Draw the tool as a marker with a cone at its tip. Kept as a toggle because the cone is only useful
    /// for checking clearances up close.
    /// </summary>
    public bool ShowToolCone
    {
        get => _config.ToolVisualizer == 1;
        set
        {
            if (_config.ToolVisualizer == (value ? 1 : 0))
                return;

            _config.ToolVisualizer = value ? 1 : 0;
            OnPropertyChanged();
        }
    }

    /// <summary>Paint the viewer in the set of colours the application's theme calls for.</summary>
    /// <param name="theme">The application's theme; null while there is none to follow.</param>
    private void ApplyTheme(IThemeService? theme) => GCodeViewerPalette.Apply(theme, _config);

    /// <summary>
    /// A new path has been published: the machine's place on it starts over, and so does what the pointer
    /// had picked and the measurements taken from it — those were the last program's coordinates. The part
    /// is framed while there is one to frame.
    /// </summary>
    private void OnGeometryReplaced(object? sender, ToolpathGeometry geometry)
    {
        _follow.Track(geometry);

        // The preview plays a path, so a new one is a new run: the clock goes back to the start and the
        // preview is put away (the collaborator does that; this only tells it which path).
        _playback.Track(geometry);

        _pointer.Clear();

        if (_program.HasToolpath)
            _camera.FitToBox(_program.Bounds);
    }

    // ── Cutting the path with a plane ───────────────────

    /// <summary>
    /// True while only one side of the plane is drawn, so what a step or a wall hides can be read (see
    /// <see cref="ViewerSlice"/>).
    /// </summary>
    public bool SliceEnabled
    {
        get => _slice.SliceEnabled;
        set => _slice.SliceEnabled = value;
    }

    /// <summary>Axis the plane cuts across: 0 = X, 1 = Y, 2 = Z.</summary>
    public int SliceAxis
    {
        get => _slice.SliceAxis;
        set => _slice.SliceAxis = value;
    }

    /// <summary>Where the plane stands, in machine coordinates on <see cref="SliceAxis"/>.</summary>
    public double SlicePosition
    {
        get => _slice.SlicePosition;
        set => _slice.SlicePosition = value;
    }

    /// <summary>True while what is kept is the part above the plane; false keeps the part below it.</summary>
    public bool SliceKeepAbove
    {
        get => _slice.SliceKeepAbove;
        set => _slice.SliceKeepAbove = value;
    }

    /// <summary>Lower end of the plane's travel: the part's own minimum on the axis it cuts.</summary>
    public double SliceMinimum => _slice.SliceMinimum;

    /// <summary>Upper end of the plane's travel: the part's own maximum on the axis it cuts.</summary>
    public double SliceMaximum => _slice.SliceMaximum;

    // ── What a change means for the surface ─────────────

    /// <summary>A collaborator spoke in surface names: pass each of them on as they are.</summary>
    private void OnSurfaceNamesChanged(object? sender, IReadOnlyList<string> names)
    {
        foreach (string name in names)
            OnPropertyChanged(name);
    }

    /// <summary>Re-announce a collaborator's change from here, which is the object the view binds to.</summary>
    private void OnCollaboratorChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(e.PropertyName);

        // The plane moves over the loaded part, so its range belongs to the program that is loaded: a new
        // one carries the slider's ends with it (and the slider then clamps the value it holds).
        if (e.PropertyName is nameof(Bounds) or nameof(HasToolpath))
            _slice.RefreshRange();

        // A new program, and the machine's travel, are both things the last walk was made against — the
        // walk itself does nothing when neither has moved.
        if (_walk.Refresh())
        {
            OnPropertyChanged(nameof(TravelOverruns));
            OnPropertyChanged(nameof(CutLength));
            OnPropertyChanged(nameof(RapidLength));
        }
    }

    /// <summary>
    /// The preview's change, re-announced under the names the view knows (see
    /// <see cref="ViewerPlaybackSurface"/>).
    /// </summary>
    private void OnPlaybackChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        foreach (string name in ViewerPlaybackSurface.NamesOf(e.PropertyName))
            OnPropertyChanged(name);
    }

    public void Dispose()
    {
        _program.GeometryReplaced -= OnGeometryReplaced;

        _program.PropertyChanged -= OnCollaboratorChanged;
        _camera.PropertyChanged -= OnCollaboratorChanged;
        _follow.PropertyChanged -= OnCollaboratorChanged;
        _pointer.PropertyChanged -= OnCollaboratorChanged;
        _playback.PropertyChanged -= OnPlaybackChanged;
        _slice.Changed -= OnSurfaceNamesChanged;
        _measure.Changed -= OnSurfaceNamesChanged;

        _program.Dispose();
        _follow.Dispose();
        _pointer.Dispose();
        _playback.Dispose();
    }
}
