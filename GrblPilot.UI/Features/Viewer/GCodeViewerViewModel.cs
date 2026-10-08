/*
 * GCodeViewerViewModel.cs - part of ioSender UI library
 *
 * Backs the 3D toolpath view: the loaded program's geometry, the camera, the progress highlight,
 * the tool marker the viewport draws, and what the pointer is over.
 *
 * v0.04 / 2026-10-09 / Io Engineering (Terje Io)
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

using System.Numerics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Services;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// The 3D view's state: the toolpath of the loaded program, the camera, how far the machine has
/// got, and where the tool is drawn.
/// </summary>
/// <remarks>
/// <para>
/// Geometry is replaced as one immutable snapshot, so the renderer never reads a half-built
/// toolpath. Work that can block (parsing a program, transforming a big one) belongs to the
/// caller or to <c>Task.Run</c>; every property here is set on the UI thread.
/// </para>
/// <para>
/// The progress highlight and the tool marker follow the <b>coordinates the controller reports</b>,
/// not the lines it has acknowledged. An acknowledgement means the block went into the planner,
/// which on a short program can be the whole program at once, so a line-based view runs ahead of
/// the axes (see the simulator's <c>PlanBufferSize</c>). The reported position cannot: it is where
/// the machine is. <see cref="ToolpathProgress"/> turns those reports into "how far along the path
/// the machine has got", and the marker is moved to each reported position over the interval to the
/// next report so motion stays smooth — it never runs ahead of the machine, because the machine's
/// own coordinates are all it is given.
/// </para>
/// <para>
/// What the pointer is over is a question about the path and not about the machine, so it is answered
/// from the same snapshot the viewport draws (<see cref="ToolpathPicker"/>): the readout and the
/// measurement name coordinates the operator can find in the program, and both are dropped when the
/// program changes under them.
/// </para>
/// </remarks>
public partial class GCodeViewerViewModel : ObservableObject, IDisposable
{
    /// <summary>How often the tool marker is moved towards the reported position.</summary>
    private const int MotionTickMilliseconds = 50;

    /// <summary>
    /// How long the marker takes to travel to the position a report gave it.
    /// </summary>
    /// <remarks>
    /// A report says where the machine was when it was written, and reports arrive at the status
    /// polling rate (<c>StatusPollingService.Interval</c>, 250 ms by default). Moving the marker by
    /// that interval's worth of travel is what makes it look like the tool instead of a cursor that
    /// jumps a few times a second — and it cannot run ahead, because the target is always a position
    /// the machine has already reported.
    /// </remarks>
    private const int FollowMilliseconds = 250;

    /// <summary>
    /// How far from the pointer, in pixels, the path may be for the pointer to count as being on it.
    /// </summary>
    /// <remarks>
    /// Generous on purpose: the operator aims at a corner they can see, and a line is a hard thing to
    /// hit. Too generous would snap to the pass beside the one aimed at, which on a fine raster is a
    /// fraction of a millimetre away — ten pixels is about the width of a fingertip at the scales a
    /// part is normally viewed at.
    /// </remarks>
    private const double PickRadiusPixels = 10d;

    private readonly IViewerProgramLoader _loader;
    private readonly IJobRunner _jobRunner;
    private readonly IControllerProtocol _controller;
    private readonly IMachineState _machine;
    private readonly IUiDispatcher _dispatcher;
    private readonly IGCodeViewerConfig _config;

    private ViewportSize _viewport;
    private int _loadGeneration;

    private GcodeBoundingBox? _envelope;
    private Point6D _envelopeTravel;

    /// <summary>Bumped whenever the follow in flight must stop (new target, new file, dispose).</summary>
    private int _motionGeneration;

    private bool _isToolMoving;

    private bool _isJobRunning;

    /// <summary>Where the machine is along the loaded path, from the positions it reports.</summary>
    private ToolpathProgress _progress = new(ToolpathGeometry.Empty);

    /// <summary>The program line the machine has reached, for views that show progress by line.</summary>
    private int _machineLine;

    /// <summary>
    /// True while the marker is travelling to the position the controller last reported, so the
    /// view draws the path coarsely.
    /// </summary>
    /// <remarks>
    /// Published because the view has to know: redrawing a large toolpath in full costs tens of
    /// milliseconds, so while the tool is being followed the canvas draws it with a stride and
    /// returns to the complete path the moment this goes back to false. Without that, a 20 Hz
    /// marker redraws the whole path twenty times a second and the UI thread never catches up.
    /// </remarks>
    public bool IsToolMoving
    {
        get => _isToolMoving;
        private set
        {
            if (_isToolMoving == value)
                return;

            _isToolMoving = value;
            OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(IsToolMoving)));
        }
    }

    public GCodeViewerViewModel(IViewerProgramLoader loader, IJobRunner jobRunner,
                                IControllerProtocol controller, IMachineState machine,
                                IUiDispatcher dispatcher, IGCodeViewerConfig config,
                                IThemeService? theme = null)
    {
        _loader = loader ?? throw new ArgumentNullException(nameof(loader));
        _jobRunner = jobRunner ?? throw new ArgumentNullException(nameof(jobRunner));
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _machine = machine ?? throw new ArgumentNullException(nameof(machine));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _config = config ?? throw new ArgumentNullException(nameof(config));

        Camera = new ViewerCamera { MinDistance = config.MinDistance };

        // The viewer paints in the application's colours, and follows the theme being switched while
        // it is open. It is the viewer that does this rather than the settings panel: the panel is
        // built when it is opened, and a viewer without it still has colours to draw with.
        ApplyTheme(theme);
        if (theme is not null)
            theme.Changed += (_, _) => ApplyTheme(theme);

        // The pointer readout and the measurement are one mode, and turning it off is turning off what
        // it holds — see OnConfigChanged.
        _config.PropertyChanged += OnConfigChanged;

        // The viewer follows the loaded program: a new file becomes a new toolpath.
        _jobRunner.FileChanged += OnFileChanged;

        // While the program runs, the progress highlight changes with the machine's position, and
        // each change asks for a repaint. A full repaint of a large toolpath costs tens of
        // milliseconds, so the canvas has to know a job is under way (see IsPathStrided).
        _jobRunner.StateChanged += OnJobStateChanged;
        IsJobRunning = IsRunning(_jobRunner.State);

        // Progress and tool position both come from where the machine says it is.
        _controller.StateChanged += OnStatusReportReceived;
    }

    /// <summary>
    /// Paint the viewer in the active theme's colours: the background it is drawn on, and the colours
    /// that have to be read on that background.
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

    /// <summary>One of the viewer's own options changed; the measurement follows the one that is its own.</summary>
    private void OnConfigChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(IGCodeViewerConfig.ShowMeasurement) || _config.ShowMeasurement)
            return;

        // The readout and the measurement are a mode: switching it off drops the points it was holding,
        // or they would be back the next time it was switched on — measuring a part the operator has
        // long since stopped looking at.
        Hover = null;
        Measurement = null;
    }

    /// <summary>
    /// True while the controller is running the program. The view draws the toolpath coarsely while
    /// it is, because the progress highlight changes as the machine moves and a full repaint per
    /// change leaves the UI thread no room to answer.
    /// </summary>
    public bool IsJobRunning
    {
        get => _isJobRunning;
        private set
        {
            if (_isJobRunning == value)
                return;

            _isJobRunning = value;
            OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(IsJobRunning)));
        }
    }

    /// <summary>States in which the controller is working through the program.</summary>
    private static bool IsRunning(JobState state) =>
        state is JobState.Running or JobState.Paused or JobState.AwaitingToolChange;

    /// <summary>
    /// The runner reports from its streaming task, so the flag is marshalled. A run that starts
    /// from rest also starts the highlight over: the machine may be parked anywhere (the operator
    /// can run a program from its middle), and where it is has to be worked out again.
    /// </summary>
    private void OnJobStateChanged(object? sender, JobState state) =>
        _dispatcher.Post(() =>
        {
            bool running = IsRunning(state);

            if (running && !IsJobRunning)
            {
                _progress.Reset();
                UpdateMachineLine();
            }

            IsJobRunning = running;
        });

    /// <summary>Camera the view projects with.</summary>
    public ViewerCamera Camera { get; }

    /// <summary>Viewer options (colours, toggles, tool shape) the view and the renderer read.</summary>
    public IGCodeViewerConfig Config => _config;

    /// <summary>
    /// The toolpath snapshot. Replaced as a whole; bound properties below are notified from it.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Bounds))]
    [NotifyPropertyChangedFor(nameof(HasToolpath))]
    [NotifyPropertyChangedFor(nameof(SegmentCount))]
    [NotifyPropertyChangedFor(nameof(CutCount))]
    [NotifyPropertyChangedFor(nameof(RapidCount))]
    [NotifyPropertyChangedFor(nameof(RetractCount))]
    private ToolpathGeometry _geometry = ToolpathGeometry.Empty;

    /// <summary>
    /// Segments the machine has already finished, drawn as the progress overlay. The segment under
    /// the tool is not one of them: the highlight is what is behind the tool, worked out from the
    /// controller's reported position.
    /// </summary>
    [ObservableProperty]
    private int _executedSegmentCount;

    /// <summary>True once a view has been saved, so <see cref="RestoreViewCommand"/> has something to restore.</summary>
    [ObservableProperty]
    private bool _canRestoreView;

    /// <summary>Machine position of the tool, as last reported by the controller.</summary>
    [ObservableProperty]
    private Point3D _toolPosition;

    /// <summary>
    /// Where the viewport draws the tool: the reported position, or - for the moment it takes to
    /// travel to a position that has just been reported - a point on the way to it.
    /// </summary>
    [ObservableProperty]
    private Point3D _toolMarker;

    /// <summary>
    /// The point of the toolpath under the pointer, or null when the pointer is not over it. What the
    /// viewport's pointer readout names.
    /// </summary>
    [ObservableProperty]
    private ToolpathHit? _hover;

    /// <summary>
    /// The measurement the operator has taken between two points of the path, or null while none is
    /// being taken.
    /// </summary>
    [ObservableProperty]
    private ViewerMeasurement? _measurement;

    /// <summary>Bounds of the loaded toolpath, in millimetres. Zeroed when no program is loaded.</summary>
    public GcodeBoundingBox Bounds => Geometry.Bounds;

    /// <summary>
    /// The machine's travel limits as a box in machine coordinates, or null while they are
    /// unknown.
    /// </summary>
    /// <remarks>
    /// The machine origin is the front-left corner on top of the travel, so the reachable box
    /// is X/Y in <c>[0, travel]</c> and Z in <c>[-travel, 0]</c>. Rebuilt only when the limits
    /// change, because the renderer asks for it every frame.
    /// </remarks>
    public GcodeBoundingBox? MachineEnvelope
    {
        get
        {
            Point6D travel = _machine.MaxTravel;

            if (_envelope != null && SameTravel(travel, _envelopeTravel))
                return _envelope;

            _envelopeTravel = travel;

            if (travel.X <= 0d && travel.Y <= 0d && travel.Z <= 0d)
            {
                _envelope = null;
                return null;
            }

            var box = new GcodeBoundingBox();
            box.AddPoint(new Point3D(0d, 0d, -travel.Z));
            box.AddPoint(new Point3D(travel.X, travel.Y, 0d));
            box.Conclude();

            _envelope = box;

            return _envelope;
        }
    }

    /// <summary>True when the machine's travel limits are known.</summary>
    public bool HasMachineEnvelope => MachineEnvelope != null;

    /// <summary>True when two travel limits describe the same box.</summary>
    private static bool SameTravel(Point6D a, Point6D b) =>
        a.X == b.X && a.Y == b.Y && a.Z == b.Z;

    /// <summary>True when the loaded program has at least one drawable move.</summary>
    public bool HasToolpath => !Geometry.IsEmpty;

    /// <summary>Number of segments in the loaded toolpath.</summary>
    public int SegmentCount => Geometry.SegmentCount;

    /// <summary>Number of cutting segments.</summary>
    public int CutCount => Geometry.CountOf(ToolpathMoveType.Cut);

    /// <summary>Number of rapid segments.</summary>
    public int RapidCount => Geometry.CountOf(ToolpathMoveType.Rapid);

    /// <summary>Number of canned-cycle retract segments.</summary>
    public int RetractCount => Geometry.CountOf(ToolpathMoveType.Retract);

    /// <summary>
    /// Draw the tool as a marker with a cone at its tip. Kept as a toggle because the cone is
    /// only useful for checking clearances up close.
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
    /// Build the toolpath for a whole program. CPU bound: the caller runs this away from the UI
    /// thread and marshals back for the assignment that follows.
    /// </summary>
    /// <param name="lines">Program lines, as read from the file.</param>
    [RelayCommand]
    private void Render(IReadOnlyList<string>? lines)
    {
        ShowGeometry(_loader.Load(lines ?? [], _config));

        if (HasToolpath)
            FitToView();
    }

    /// <summary>Drop the toolpath and the progress highlight.</summary>
    [RelayCommand]
    private void Clear() => ShowGeometry(ToolpathGeometry.Empty);

    /// <summary>Frame the whole toolpath in the viewport.</summary>
    [RelayCommand]
    private void FitToView()
    {
        if (_viewport.IsEmpty)
            return;

        Camera.FitToBox(Geometry.Bounds, _viewport);
    }

    /// <summary>Snap the camera to one of the plane views (see <see cref="ViewerCamera.Mode3D"/>).</summary>
    /// <remarks>
    /// Kept for callers that have the mode as a value (the view cube works out which side was
    /// clicked). The toolbar has one button per view instead: XAML hands a command parameter over as
    /// a <em>string</em>, and passing that to a command that takes an int left all four buttons
    /// failing to bind — and therefore dead.
    /// </remarks>
    [RelayCommand]
    private void SetViewMode(int viewMode)
    {
        Camera.SetViewMode(viewMode);
        _config.ViewMode = Camera.ViewMode;
    }

    /// <summary>The free view ("3D").</summary>
    [RelayCommand]
    private void SetView3D() => SetViewMode(ViewerCamera.Mode3D);

    /// <summary>The top view (XY plane).</summary>
    [RelayCommand]
    private void SetViewXY() => SetViewMode(ViewerCamera.ModeXY);

    /// <summary>The front view (XZ plane).</summary>
    [RelayCommand]
    private void SetViewXZ() => SetViewMode(ViewerCamera.ModeXZ);

    /// <summary>The right view (YZ plane).</summary>
    [RelayCommand]
    private void SetViewYZ() => SetViewMode(ViewerCamera.ModeYZ);

    /// <summary>Store the current camera in the viewer settings.</summary>
    [RelayCommand]
    private void SaveView()
    {
        Vector3 position = Camera.Position;
        Vector3 look = Camera.LookDirection;
        Vector3 up = Camera.UpDirection;

        _config.CameraPosX = position.X;
        _config.CameraPosY = position.Y;
        _config.CameraPosZ = position.Z;

        _config.CameraLookDirX = look.X;
        _config.CameraLookDirY = look.Y;
        _config.CameraLookDirZ = look.Z;

        _config.CameraUpDirX = up.X;
        _config.CameraUpDirY = up.Y;
        _config.CameraUpDirZ = up.Z;

        _config.ViewMode = Camera.ViewMode;
        CanRestoreView = true;
    }

    /// <summary>Put the camera back where <see cref="SaveViewCommand"/> left it.</summary>
    [RelayCommand]
    private void RestoreView()
    {
        if (!CanRestoreView)
            return;

        Camera.SetView(
            new Vector3((float)_config.CameraPosX, (float)_config.CameraPosY, (float)_config.CameraPosZ),
            new Vector3((float)_config.CameraLookDirX, (float)_config.CameraLookDirY, (float)_config.CameraLookDirZ),
            new Vector3((float)_config.CameraUpDirX, (float)_config.CameraUpDirY, (float)_config.CameraUpDirZ),
            _config.ViewMode);
    }

    /// <summary>
    /// Apply one frame of a navigation drag from the viewport (see <see cref="ViewerNavigation"/>).
    /// </summary>
    /// <param name="drag">Gesture the drag is.</param>
    /// <param name="dxPixels">Pointer movement since the previous frame, in pixels.</param>
    /// <param name="dyPixels">Pointer movement since the previous frame, in pixels.</param>
    /// <remarks>
    /// A drag that orbits leaves a plane view behind, and the saved mode is corrected here rather
    /// than in the view: the camera is the one that knows, and the configuration must not keep
    /// claiming a lock the operator has already turned out of.
    /// </remarks>
    public void Navigate(ViewerDrag drag, double dxPixels, double dyPixels)
    {
        ViewerNavigation.Apply(Camera, drag, dxPixels, dyPixels, _viewport);

        if (_config.ViewMode != Camera.ViewMode)
            _config.ViewMode = Camera.ViewMode;
    }

    /// <summary>
    /// Zoom by mouse-wheel notches about the pointer, so the detail under it stays under it
    /// (see <see cref="ViewerCamera.ZoomAt"/>).
    /// </summary>
    /// <param name="notches">Wheel notches; positive zooms in.</param>
    /// <param name="screen">Pointer position in pixels, from the top left corner of the viewport.</param>
    public void ZoomAtPointer(double notches, Vector2 screen) =>
        Camera.ZoomAt(notches, screen, _viewport);

    /// <summary>
    /// Tell the camera how big the surface is. Fitting needs the aspect ratio, and only the
    /// view knows it.
    /// </summary>
    public void SetViewport(ViewportSize viewport) => _viewport = viewport;

    // ── Pointer readout and measurement ─────────────────

    /// <summary>
    /// Point the readout at what is under <paramref name="screen"/>: the nearest point of the loaded
    /// toolpath, or nothing when the pointer is not near it.
    /// </summary>
    /// <param name="screen">Pointer position in pixels, from the top left corner of the viewport.</param>
    /// <remarks>
    /// Named for the tracking rather than for what it sets, because the view model also <em>has</em> the
    /// readout (<see cref="Hover"/>) and a method of the same name cannot exist beside it.
    /// </remarks>
    public void TrackPointer(Vector2 screen) =>
        Hover = _viewport.IsEmpty
            ? null
            : ToolpathPicker.Pick(Geometry, Camera, _viewport, screen, PickRadiusPixels);

    /// <summary>Forget the point under the pointer: the pointer has left the viewport.</summary>
    public void EndHover() => Hover = null;

    /// <summary>
    /// Take the point of the path under <paramref name="screen"/> as a measurement point: the first
    /// press sets the anchor, the second one closes the measurement, and a third starts a new one.
    /// </summary>
    /// <param name="screen">Pointer position in pixels, from the top left corner of the viewport.</param>
    /// <remarks>
    /// A press that is not near the path is ignored rather than taken as a point of its own: these are
    /// the program's coordinates, and one invented from a screen position — which stands for a whole
    /// ray through the scene — would be a number the part cannot confirm.
    /// </remarks>
    public void MarkMeasurementPoint(Vector2 screen)
    {
        if (_viewport.IsEmpty)
            return;

        if (ToolpathPicker.Pick(Geometry, Camera, _viewport, screen, PickRadiusPixels) is not { } hit)
            return;

        Measurement = Measurement is { IsComplete: false } open
            ? open.MeasuredTo(hit.Position)
            : new ViewerMeasurement(hit.Position, End: null);
    }

    /// <summary>Forget the measurement.</summary>
    [RelayCommand]
    private void ClearMeasurement() => Measurement = null;

    /// <summary>
    /// A new program was loaded: build its toolpath off the UI thread, then show it.
    /// </summary>
    private async void OnFileChanged(object? sender, EventArgs e)
    {
        IReadOnlyList<string> lines = _jobRunner.Lines;

        if (lines.Count == 0)
        {
            _dispatcher.Post(Clear);
            return;
        }

        // Two loads in flight must not race: the later file wins, and the earlier one is
        // dropped when it finishes.
        int generation = ++_loadGeneration;

        ToolpathGeometry geometry;
        try
        {
            geometry = await Task.Run(() => _loader.Load(lines, _config));
        }
        catch (Exception)
        {
            // A program that cannot be turned into geometry must not take the app down; the
            // viewer simply keeps showing what it had.
            return;
        }

        if (generation != _loadGeneration)
            return;

        // This runs on the streaming thread: bound state is only touched on the UI thread.
        _dispatcher.Post(() =>
        {
            ShowGeometry(geometry);

            if (HasToolpath)
                FitToView();
        });
    }

    /// <summary>
    /// Follow the machine: the reported position is where the tool is, and the path progress is
    /// whatever it has passed.
    /// </summary>
    /// <remarks>
    /// Reports arrive on the receive thread, so everything they touch is marshalled to the UI
    /// thread — the renderer reads the marker and the highlight from there.
    /// </remarks>
    private void OnStatusReportReceived(object? sender, ControllerState report)
    {
        Point6D position = report.MachinePosition;
        var reported = new Point3D(position.X, position.Y, position.Z);

        _dispatcher.Post(() =>
        {
            try
            {
                FollowMachine(reported);
            }
            catch (Exception ex)
            {
                // A redraw must never take the app down; trace it and carry on.
                System.Diagnostics.Trace.TraceError($"GCodeViewerViewModel: progress update failed: {ex}");
            }
        });
    }

    /// <summary>Take one reported machine position and move the highlight and the marker to it.</summary>
    private void FollowMachine(Point3D reported)
    {
        // A lathe program in diameter mode names X as a diameter while the path was built at the
        // radius, so the report is put in the same frame before it is matched to the path — and
        // before the marker is moved to it, or the tool would draw twice as far out as the part.
        if (Geometry.LatheMode == LatheMode.Diameter)
            reported = new Point3D(reported.X * 0.5d, reported.Y, reported.Z);

        // A stationary machine keeps reporting the same position (every 250 ms in the app): there is
        // nothing to follow, and the path must go back to being drawn in full.
        bool moved = !SamePosition(reported, ToolPosition);

        ToolPosition = reported;
        ExecutedSegmentCount = _progress.Advance(reported);
        UpdateMachineLine();

        // The marker follows the machine with or without a program loaded: it is where the tool is,
        // and a jog moves it just as a program does.
        if (moved && !_isToolMoving)
            StartFollow();
    }

    /// <summary>
    /// The line the machine has reached, for the views that show progress by line (the program
    /// listing). It is derived from the path progress, so it cannot run ahead of the axes the way the
    /// sender's acknowledged-line count does.
    /// </summary>
    /// <remarks>
    /// The line under the tool is the one being cut: everything before it is behind the machine, which
    /// is exactly what a line-based progress display wants. Once the machine has reached the end of the
    /// path this is one past the last move, so the whole program reads as executed. Standing still with
    /// no run under way reports nothing — the program has not even been sent yet.
    /// </remarks>
    public int MachineLine
    {
        get => _machineLine;
        private set
        {
            if (_machineLine == value)
                return;

            _machineLine = value;
            OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(MachineLine)));
        }
    }

    /// <summary>Work the machine's line out of where it is along the path.</summary>
    private void UpdateMachineLine()
    {
        if (Geometry.IsEmpty)
        {
            MachineLine = 0;
            return;
        }

        int count = _progress.ExecutedSegmentCount;

        // Nothing has been reported that puts the machine on the path and no run is under way (the
        // tool is parked at the start of the first move): no line has been reached yet.
        if (count == 0 && !IsJobRunning)
        {
            MachineLine = 0;
            return;
        }

        // The machine is off the path (the operator jogged away): keep the last line rather than
        // pretending nothing has run.
        if (!_progress.IsOnPath)
            return;

        MachineLine = count >= Geometry.SegmentCount
            ? (int)Geometry.LineNumbers[^1] + 1
            : (int)Geometry.LineNumbers[count];
    }

    /// <summary>True when two positions are the same point (Point3D has no equality operator).</summary>
    private static bool SamePosition(Point3D a, Point3D b) =>
        a.X == b.X && a.Y == b.Y && a.Z == b.Z;

    /// <summary>
    /// Move the marker from where it is to the position the controller reported, at the pace of the
    /// reports: the next report re-anchors it, so the marker trails the machine by at most one
    /// report instead of guessing at the move that was sent.
    /// </summary>
    private void StartFollow()
    {
        IsToolMoving = true;

        _ = FollowAsync(++_motionGeneration);
    }

    private async Task FollowAsync(int generation)
    {
        Point3D from = ToolMarker;
        Point3D to = ToolPosition;
        long started = Environment.TickCount64;

        while (generation == _motionGeneration)
        {
            double progress = (Environment.TickCount64 - started) / (double)FollowMilliseconds;
            Point3D position = ToolpathMotion.PositionOnSegment(from, to, progress);

            _dispatcher.Post(() =>
            {
                if (generation == _motionGeneration)
                    ToolMarker = position;
            });

            if (progress >= 1d)
            {
                // Arrived. A report that arrives now starts a follow of its own; until then the
                // marker stands where the machine said it was.
                _dispatcher.Post(() =>
                {
                    if (generation == _motionGeneration)
                        IsToolMoving = false;
                });
                return;
            }

            await Task.Delay(MotionTickMilliseconds).ConfigureAwait(false);
        }
    }

    /// <summary>Show <paramref name="geometry"/> as the new snapshot and start its progress over.</summary>
    private void ShowGeometry(ToolpathGeometry geometry)
    {
        _motionGeneration++;
        IsToolMoving = false;

        // Back to what the controller reported: a new program says nothing about the machine.
        ToolMarker = ToolPosition;

        Geometry = geometry;
        _progress = new ToolpathProgress(geometry);
        ExecutedSegmentCount = 0;
        MachineLine = 0;

        // A new program names new coordinates: a point picked on the old one is not a point of this.
        Hover = null;
        Measurement = null;
    }

    public void Dispose()
    {
        _jobRunner.FileChanged -= OnFileChanged;
        _jobRunner.StateChanged -= OnJobStateChanged;
        _controller.StateChanged -= OnStatusReportReceived;
        _config.PropertyChanged -= OnConfigChanged;

        // Ends any follow still running.
        _motionGeneration++;
    }
}
