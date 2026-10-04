/*
 * GCodeViewerViewModel.cs - part of ioSender UI library
 *
 * v0.01 / 2026-10-04 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice,
this list of conditions and the following disclaimer in the documentation
and/or other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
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
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.ViewModels;

/// <summary>
/// ViewModel for the 3D GCode toolpath viewer: owns the toolpath snapshot, the camera, and the
/// progress highlight the view draws.
/// </summary>
/// <remarks>
/// The geometry is a single immutable snapshot that is replaced wholesale, and the camera is a
/// plain object the view reads every frame. Nothing here raises a notification per move: a
/// program with hundreds of thousands of moves would otherwise drown the UI thread in events
/// before the first pixel is drawn.
/// </remarks>
public partial class GCodeViewerViewModel : ObservableObject, IDisposable
{
    private readonly IViewerProgramLoader _loader;
    private readonly IJobRunner _jobRunner;
    private readonly IGrblProtocol _grbl;
    private readonly IMachineState _machine;
    private readonly IMachineModelUpdater _machineModel;
    private readonly IUiDispatcher _dispatcher;
    private readonly IGCodeViewerConfig _config;

    private ViewportSize _viewport;
    private int _loadGeneration;

    private GcodeBoundingBox? _envelope;
    private Point6D _envelopeTravel;

    public GCodeViewerViewModel(IViewerProgramLoader loader, IJobRunner jobRunner,
                                IGrblProtocol grbl, IMachineState machine,
                                IMachineModelUpdater machineModel, IUiDispatcher dispatcher,
                                IGCodeViewerConfig config)
    {
        _loader = loader ?? throw new ArgumentNullException(nameof(loader));
        _jobRunner = jobRunner ?? throw new ArgumentNullException(nameof(jobRunner));
        _grbl = grbl ?? throw new ArgumentNullException(nameof(grbl));
        _machine = machine ?? throw new ArgumentNullException(nameof(machine));
        _machineModel = machineModel ?? throw new ArgumentNullException(nameof(machineModel));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _config = config ?? throw new ArgumentNullException(nameof(config));

        Camera = new ViewerCamera { MinDistance = config.MinDistance };

        // The viewer follows the loaded program: a new file becomes a new toolpath, and each
        // completed line moves the progress highlight.
        _jobRunner.FileChanged += OnFileChanged;
        _jobRunner.LineCompleted += OnLineCompleted;

        // The tool indicator follows the machine, not the program.
        _grbl.StatusReportReceived += OnStatusReportReceived;
    }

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

    /// <summary>Segments the controller has already executed, drawn as the progress overlay.</summary>
    [ObservableProperty]
    private int _executedSegmentCount;

    /// <summary>True once a view has been saved, so <see cref="RestoreViewCommand"/> has something to restore.</summary>
    [ObservableProperty]
    private bool _canRestoreView;

    /// <summary>Machine position of the tool, as last reported by the controller.</summary>
    [ObservableProperty]
    private Point3D _toolPosition;

    /// <summary>Bounds of the loaded toolpath, in millimetres. Zeroed when no program is loaded.</summary>
    public GcodeBoundingBox Bounds => Geometry.Bounds;

    /// <summary>
    /// The machine's travel limits as a box in machine coordinates, or null while they are
    /// unknown.
    /// </summary>
    /// <remarks>
    /// Grbl's machine origin is the front-left corner on top of the travel, so the reachable box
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
        Geometry = _loader.Load(lines ?? [], _config);
        ExecutedSegmentCount = 0;

        if (HasToolpath)
            FitToView();
    }

    /// <summary>Drop the toolpath and the progress highlight.</summary>
    [RelayCommand]
    private void Clear()
    {
        Geometry = ToolpathGeometry.Empty;
        ExecutedSegmentCount = 0;
    }

    /// <summary>Frame the whole toolpath in the viewport.</summary>
    [RelayCommand]
    private void FitToView()
    {
        if (_viewport.IsEmpty)
            return;

        Camera.FitToBox(Geometry.Bounds, _viewport);
    }

    /// <summary>Snap the camera to one of the plane views (see <see cref="ViewerCamera.Mode3D"/>).</summary>
    [RelayCommand]
    private void SetViewMode(int viewMode)
    {
        Camera.SetViewMode(viewMode);
        _config.ViewMode = Camera.ViewMode;
    }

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
    /// Tell the camera how big the surface is. Fitting needs the aspect ratio, and only the
    /// view knows it.
    /// </summary>
    public void SetViewport(ViewportSize viewport) => _viewport = viewport;

    /// <summary>
    /// Move the progress highlight to <paramref name="lineNumber"/>, the line the controller is
    /// about to run.
    /// </summary>
    public void SetProgress(uint lineNumber) =>
        ExecutedSegmentCount = Geometry.ExecutedSegmentCount(lineNumber);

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

        // The envelope needs the machine's travel limits, which are not in a status report. Ask
        // for them here if they are still unknown (the mirror may have them already).
        if (!HasMachineEnvelope)
            await _machineModel.RefreshTravelAsync();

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
            Geometry = geometry;
            ExecutedSegmentCount = 0;

            if (HasToolpath)
                FitToView();
        });
    }

    /// <summary>A line finished: move the highlight up to it.</summary>
    private void OnLineCompleted(object? sender, int number)
    {
        // Reported from the job runner's streaming task, so the update is marshalled.
        _dispatcher.Post(() =>
        {
            try
            {
                SetProgress((uint)Math.Max(0, number));
            }
            catch (Exception ex)
            {
                // A redraw must never take the app down; trace it and carry on.
                System.Diagnostics.Trace.TraceError($"GCodeViewerViewModel: progress update failed: {ex}");
            }
        });
    }

    /// <summary>
    /// Track the machine position for the tool indicator. The report carries the machine frame,
    /// which is the frame the toolpath is drawn in.
    /// </summary>
    private void OnStatusReportReceived(object? sender, GrblStateReport report)
    {
        Point6D position = report.MachinePosition;
        ToolPosition = new Point3D(position.X, position.Y, position.Z);
    }

    public void Dispose()
    {
        _jobRunner.FileChanged -= OnFileChanged;
        _jobRunner.LineCompleted -= OnLineCompleted;
        _grbl.StatusReportReceived -= OnStatusReportReceived;
    }
}
