/*
 * GCodeViewerViewModel.cs - part of ioSender UI library
 *
 * The 3D toolpath pane: what the view binds to. The state it stands for is held by a collaborator to a
 * concern, and each of them is re-published here under the name the view knows.
 *
 * v0.08 / 2026-10-09 / Io Engineering (Terje Io)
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
/// This is the pane's surface, not its machinery. Each concern is a collaborator of its own — the
/// program (<see cref="ViewerProgram"/>), the camera (<see cref="ViewerCameraController"/>), the
/// machine's place on the path (<see cref="ViewerFollow"/>), the preview (<see cref="ViewerPlayback"/>),
/// the pointer and the measurements taken from it (<see cref="ViewerPointer"/>), the machine's reach
/// (<see cref="ViewerEnvelope"/>) — and this class holds them together, publishes what they hold under
/// the names the view binds to, and decides what follows from a change: a new path starts the follow over
/// and drops what the pointer had picked.
/// </para>
/// <para>
/// The surface is flat on purpose. The view binds straight to this object (the pane's own XAML, the
/// viewer harness, the program listing's line display), so a member the operator can see is a member
/// here, spelled the same way whether a collaborator holds it or not.
/// </para>
/// <para>
/// The machine's place on the path and the preview are one surface here, because the view has room for
/// one tool: while the preview is up (<see cref="IsPlaybackActive"/>) the marker, the progress highlight
/// and the line are the preview's, and the moment it is taken down they are the machine's again. Which of
/// the two a read is answered from is this class's decision — neither collaborator knows about the other.
/// </para>
/// <para>
/// Everything is set on the UI thread. Geometry is built off it (<see cref="ViewerProgram"/>) and
/// published back on it, so the renderer never reads a half-built toolpath.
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
    private readonly IClipboardService _clipboard;
    private readonly ILocalizationService? _localization;

    /// <summary>The measurement listing, rebuilt whenever a measurement is taken or dropped.</summary>
    private readonly ObservableCollection<ViewerMeasurementRow> _measurementRows = [];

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
    /// moment this goes back to false. Without that, a 20 Hz marker redraws the whole path twenty times a
    /// second and the UI thread never catches up.
    /// </remarks>
    public bool IsToolMoving => _playback.IsPlaying || _follow.IsToolMoving;

    /// <summary>
    /// True while the controller is running the program. The view draws the toolpath coarsely while it is,
    /// because the progress highlight changes as the machine moves and a full repaint per change leaves
    /// the UI thread no room to answer.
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
    /// delete. Rebuilt whenever a measurement is taken or dropped, so the numbers always count the lines
    /// that are up.
    /// </summary>
    public ObservableCollection<ViewerMeasurementRow> MeasurementRows => _measurementRows;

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
    /// Shape the measurement tool takes (see <see cref="ViewerMeasureMode"/>). Saved with the rest of the
    /// viewer's options, so the tool comes back the way the operator left it.
    /// </summary>
    public ViewerMeasureMode MeasureMode
    {
        get => _config.MeasureMode;
        set
        {
            if (_config.MeasureMode == value)
                return;

            _config.MeasureMode = value;
            NotifyMeasureModeChanged();
        }
    }

    /// <summary>True while the measurement tool takes a distance over two points (radio button display).</summary>
    public bool IsMeasureDistance => MeasureMode == ViewerMeasureMode.Distance;

    /// <summary>True while the measurement tool takes an angle over three points (radio button display).</summary>
    public bool IsMeasureAngle => MeasureMode == ViewerMeasureMode.Angle;

    /// <summary>Take a distance over two points. The radio's own command, so a click really moves the mode.</summary>
    /// <remarks>
    /// The radios are display plus a command rather than a two-way <c>IsChecked</c>: WPF's radio-group
    /// housekeeping travels back through a two-way binding and would move the setting on its own (defect
    /// D1 — see the shell's audit of every radio group).
    /// </remarks>
    [RelayCommand]
    private void SetMeasureDistance() => MeasureMode = ViewerMeasureMode.Distance;

    /// <summary>Take an angle over three points.</summary>
    [RelayCommand]
    private void SetMeasureAngle() => MeasureMode = ViewerMeasureMode.Angle;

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
    private void CopyMeasurements() => _clipboard.SetText(MeasurementReport());

    /// <summary>Every measurement, numbered, as one block of text.</summary>
    private string MeasurementReport() =>
        string.Join(Environment.NewLine,
            _pointer.Measurements.Select((measurement, index) => $"{index + 1}. {measurement.Summary}"));

    /// <summary>Rebuild the listing: one numbered line per measurement, with that line's own actions.</summary>
    private void RebuildMeasurementRows()
    {
        _measurementRows.Clear();

        for (int index = 0; index < _pointer.Measurements.Count; index++)
        {
            _measurementRows.Add(new ViewerMeasurementRow(
                index + 1, _pointer.Measurements[index],
                measurement => _clipboard.SetText(measurement.Summary),
                measurement => _pointer.Remove(measurement)));
        }
    }

    /// <summary>The members the mode is read through, so a switch moves the radio buttons with it.</summary>
    private void NotifyMeasureModeChanged()
    {
        OnPropertyChanged(nameof(MeasureMode));
        OnPropertyChanged(nameof(IsMeasureDistance));
        OnPropertyChanged(nameof(IsMeasureAngle));
    }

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

    /// <summary>
    /// Paint the viewer in the active theme's colours: the background it is drawn on, and the colours that
    /// have to be read on that background.
    /// </summary>
    /// <param name="theme">The application's theme; null while there is none to follow.</param>
    /// <remarks>
    /// These are not the user's settings — the viewer has no colour picker — so they are not loaded from
    /// storage and not saved back: the theme decides them, and they are held on the config only because
    /// that is what the renderer reads. Dark is the application's own default, so a viewer built before
    /// the theme has been applied to anything still gets the colours the application opens with.
    /// </remarks>
    private void ApplyTheme(IThemeService? theme) =>
        GCodeViewerPalette.For(theme?.IsDark ?? true).ApplyTo(_config);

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
    /// True while only one side of a plane is drawn, so what a step or a wall hides can be read (see
    /// <see cref="ToolpathSlice"/>).
    /// </summary>
    public bool SliceEnabled
    {
        get => _config.SliceEnabled;
        set
        {
            if (_config.SliceEnabled == value)
                return;

            _config.SliceEnabled = value;

            // The plane is driven against the loaded part, so its range is announced with it: switching the
            // slice on is what makes the range matter.
            OnPropertyChanged();
            OnPropertyChanged(nameof(SliceMinimum));
            OnPropertyChanged(nameof(SliceMaximum));
        }
    }

    /// <summary>Axis the plane cuts across: 0 = X, 1 = Y, 2 = Z.</summary>
    public int SliceAxis
    {
        get => _config.SliceAxis;
        set
        {
            if (_config.SliceAxis == value)
                return;

            _config.SliceAxis = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SliceMinimum));
            OnPropertyChanged(nameof(SliceMaximum));
        }
    }

    /// <summary>Where the plane stands, in machine coordinates on <see cref="SliceAxis"/>.</summary>
    public double SlicePosition
    {
        get => _config.SlicePosition;
        set
        {
            if (_config.SlicePosition.Equals(value))
                return;

            _config.SlicePosition = value;
            OnPropertyChanged();
        }
    }

    /// <summary>True while what is kept is the part above the plane; false keeps the part below it.</summary>
    public bool SliceKeepAbove
    {
        get => _config.SliceKeepAbove;
        set
        {
            if (_config.SliceKeepAbove == value)
                return;

            _config.SliceKeepAbove = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Lower end of the plane's travel: the part's own minimum on the axis it cuts.</summary>
    public double SliceMinimum => SliceBound(0);

    /// <summary>Upper end of the plane's travel: the part's own maximum on the axis it cuts.</summary>
    public double SliceMaximum => SliceBound(1);

    /// <summary>One end of the range the plane moves over, along the axis it cuts.</summary>
    /// <remarks>
    /// Read off the loaded part: a plane driven outside it would draw everything or nothing, and the slider
    /// would spend most of its travel there. Without a part the range is a millimetre either side of zero,
    /// so the control is usable before anything is loaded.
    /// </remarks>
    private double SliceBound(int end)
    {
        if (!_program.HasToolpath)
            return end == 0 ? -1d : 1d;

        double low = _program.Bounds.Min[_config.SliceAxis];
        double high = _program.Bounds.Max[_config.SliceAxis];

        // A part with no extent on this axis — a flat program cut on Z, say — would give a zero-width range,
        // which a slider cannot move in.
        if (low.Equals(high))
            return end == 0 ? low - 1d : high + 1d;

        return end == 0 ? low : high;
    }

    // ── What one walk over the loaded path finds ────────

    /// <summary>
    /// What the last walk over the loaded toolpath found: where it leaves the machine's travel, and how far
    /// it goes.
    /// </summary>
    private (ToolpathGeometry Geometry, GcodeBoundingBox? Envelope, IReadOnlyList<TravelOverrun> Overruns,
             double CutLength, double RapidLength) _walk =
        (ToolpathGeometry.Empty, null, [], 0d, 0d);

    /// <summary>
    /// The moves of the loaded program that leave the machine's travel, in program order. Empty while the
    /// controller has not said how far the machine goes.
    /// </summary>
    /// <remarks>
    /// Held rather than walked on every read: the viewport readout asks for this on each frame, and a fresh
    /// walk of a 50,000-move program per frame is work the answer does not need. What the walk is made
    /// against is read here all the same, because the machine's travel arrives when the controller says so
    /// — neither before nor after the program in any order this object is told about (the box itself is
    /// rebuilt only when the limits change, so the walk is made once for each pair).
    /// </remarks>
    public IReadOnlyList<TravelOverrun> TravelOverruns
    {
        get
        {
            WalkPath();
            return _walk.Overruns;
        }
    }

    /// <summary>How far the loaded program's cutting moves travel, in millimetres.</summary>
    public double CutLength
    {
        get
        {
            WalkPath();
            return _walk.CutLength;
        }
    }

    /// <summary>How far the loaded program's rapid moves travel, in millimetres.</summary>
    public double RapidLength
    {
        get
        {
            WalkPath();
            return _walk.RapidLength;
        }
    }

    /// <summary>
    /// Walk the loaded toolpath, when it or the machine's travel is not what the last walk was made against.
    /// Nothing is walked when neither has moved, so this is cheap between frames.
    /// </summary>
    /// <returns>True when it walked, false when what it would walk is what it already holds.</returns>
    private bool WalkPath()
    {
        ToolpathGeometry geometry = _program.Geometry;
        GcodeBoundingBox? envelope = _envelope.Box;

        if (ReferenceEquals(_walk.Geometry, geometry) && ReferenceEquals(_walk.Envelope, envelope))
            return false;

        _walk = (geometry, envelope, TravelLimits.Overruns(geometry, envelope),
            ToolpathMotion.LengthOf(geometry, ToolpathMoveType.Cut),
            ToolpathMotion.LengthOf(geometry, ToolpathMoveType.Rapid));

        return true;
    }

    /// <summary>
    /// Walk it and say so, for the change the view has to be told about: the viewport draws these moves and
    /// reports these distances, so a program that has just been loaded brings a repaint with it.
    /// </summary>
    private void RefreshPathWalk()
    {
        if (!WalkPath())
            return;

        OnPropertyChanged(nameof(TravelOverruns));
        OnPropertyChanged(nameof(CutLength));
        OnPropertyChanged(nameof(RapidLength));
    }

    /// <summary>Re-announce a collaborator's change from here, which is the object the view binds to.</summary>
    private void OnCollaboratorChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(e.PropertyName);

        // The plane moves over the loaded part, so its range belongs to the program that is loaded: a new
        // one carries the slider's ends with it (and the slider then clamps the value it holds).
        if (e.PropertyName is nameof(Bounds) or nameof(HasToolpath))
        {
            OnPropertyChanged(nameof(SliceMinimum));
            OnPropertyChanged(nameof(SliceMaximum));
        }

        // A new program, and the machine's travel, are both things the last walk was made against — the
        // walk itself does nothing when neither has moved.
        RefreshPathWalk();
    }

    /// <summary>
    /// The preview's change, re-announced under the names the view knows. The names are not the
    /// collaborator's own: what the operator sees is one tool and one highlight, so the preview and the
    /// machine's follow are published as the same members (<see cref="ToolMarker"/> and the rest).
    /// </summary>
    private void OnPlaybackChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ViewerPlayback.IsPlaying):
                OnPropertyChanged(nameof(IsPlaying));
                OnPropertyChanged(nameof(PlaybackButtonText));
                OnPropertyChanged(nameof(IsToolMoving));
                break;

            case nameof(ViewerPlayback.IsActive):
                OnPropertyChanged(nameof(IsPlaybackActive));
                OnPropertyChanged(nameof(ToolMarker));
                OnPropertyChanged(nameof(ExecutedSegmentCount));
                OnPropertyChanged(nameof(MachineLine));
                break;

            case nameof(ViewerPlayback.Marker):
                OnPropertyChanged(nameof(ToolMarker));
                break;

            case nameof(ViewerPlayback.ExecutedSegments):
                OnPropertyChanged(nameof(ExecutedSegmentCount));
                break;

            case nameof(ViewerPlayback.Line):
                OnPropertyChanged(nameof(MachineLine));
                break;

            case nameof(ViewerPlayback.ElapsedSeconds):
                OnPropertyChanged(nameof(PlaybackElapsed));
                OnPropertyChanged(nameof(PlaybackClock));
                break;

            case nameof(ViewerPlayback.TotalSeconds):
                OnPropertyChanged(nameof(PlaybackTotal));
                OnPropertyChanged(nameof(PlaybackClock));
                break;

            case nameof(ViewerPlayback.Progress):
                OnPropertyChanged(nameof(PlaybackProgress));
                break;

            case nameof(ViewerPlayback.Speed):
                OnPropertyChanged(nameof(PlaybackSpeed));
                break;

            case nameof(ViewerPlayback.HasTimeline):
                OnPropertyChanged(nameof(CanPlay));
                break;
        }
    }

    public void Dispose()
    {
        _program.GeometryReplaced -= OnGeometryReplaced;

        _program.PropertyChanged -= OnCollaboratorChanged;
        _camera.PropertyChanged -= OnCollaboratorChanged;
        _follow.PropertyChanged -= OnCollaboratorChanged;
        _pointer.PropertyChanged -= OnCollaboratorChanged;
        _playback.PropertyChanged -= OnPlaybackChanged;

        _program.Dispose();
        _follow.Dispose();
        _pointer.Dispose();
        _playback.Dispose();
    }
}
