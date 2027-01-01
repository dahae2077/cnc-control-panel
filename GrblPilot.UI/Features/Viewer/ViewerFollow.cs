/*
 * ViewerFollow.cs - part of ioSender UI library
 *
 * Where the machine is along the loaded path: the position the controller reports, how far along the
 * path that puts it, the program line reached, and the marker that is animated to each report.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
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

using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Services;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// The machine's place on the loaded path, from the coordinates the controller reports: the progress
/// highlight, the line reached, and the tool marker.
/// </summary>
/// <remarks>
/// <para>
/// The highlight and the marker follow the <b>coordinates the controller reports</b>, not the lines it
/// has acknowledged. An acknowledgement means the block went into the planner, which on a short program
/// can be the whole program at once, so a line-based view runs ahead of the axes (see the simulator's
/// <c>PlanBufferSize</c>). The reported position cannot: it is where the machine is.
/// <see cref="ToolpathProgress"/> turns those reports into "how far along the path the machine has got",
/// and the marker is moved to each reported position over the interval to the next report so motion
/// stays smooth — it never runs ahead of the machine, because the machine's own coordinates are all it
/// is given.
/// </para>
/// <para>
/// This is the state half of the viewer's machine tracking, split out of
/// <see cref="GCodeViewerViewModel"/> so that the view model stays a facade over the things a viewer
/// holds rather than the place where each of them is worked out. The path it matches against is handed
/// to it by <see cref="Track"/>: a program is not this class's to build.
/// </para>
/// </remarks>
internal sealed partial class ViewerFollow : ObservableObject, IDisposable
{
    /// <summary>How often the tool marker is moved towards the reported position.</summary>
    private const int MotionTickMilliseconds = 50;

    /// <summary>
    /// How long the marker takes to travel to the position a report gave it.
    /// </summary>
    /// <remarks>
    /// A report says where the machine was when it was written, and reports arrive at the status polling
    /// rate (<c>StatusPollingService.Interval</c>, 250 ms by default). Moving the marker by that
    /// interval's worth of travel is what makes it look like the tool instead of a cursor that jumps a
    /// few times a second — and it cannot run ahead, because the target is always a position the machine
    /// has already reported.
    /// </remarks>
    private const int FollowMilliseconds = 250;

    private readonly IJobRunner _runner;
    private readonly IControllerProtocol _controller;
    private readonly IUiDispatcher _dispatcher;

    /// <summary>The path the machine's reported positions are matched against.</summary>
    private ToolpathGeometry _geometry = ToolpathGeometry.Empty;

    /// <summary>Where the machine is along the loaded path, from the positions it reports.</summary>
    private ToolpathProgress _progress = new(ToolpathGeometry.Empty);

    /// <summary>Bumped whenever the follow in flight must stop (new target, new file, dispose).</summary>
    private int _motionGeneration;

    /// <summary>Last executing line reported directly by the controller (<c>Ln:</c>), or 0 if absent.</summary>
    private int _reportedLineNumber;

    public ViewerFollow(IJobRunner runner, IControllerProtocol controller, IUiDispatcher dispatcher)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

        // While the program runs, the progress highlight changes with the machine's position, and each
        // change asks for a repaint. A full repaint of a large toolpath costs tens of milliseconds, so
        // the canvas has to know a job is under way (see IsJobRunning).
        _runner.StateChanged += OnJobStateChanged;
        IsJobRunning = IsRunning(_runner.State);

        // Progress and tool position both come from where the machine says it is.
        _controller.StateChanged += OnStatusReportReceived;
    }

    /// <summary>Machine position of the tool, as last reported by the controller.</summary>
    [ObservableProperty]
    private Point3D _toolPosition;

    /// <summary>
    /// Where the viewport draws the tool: the reported position, or - for the moment it takes to travel
    /// to a position that has just been reported - a point on the way to it.
    /// </summary>
    [ObservableProperty]
    private Point3D _toolMarker;

    /// <summary>
    /// Segments the machine has already finished, drawn as the progress overlay. The segment under the
    /// tool is not one of them: the highlight is what is behind the tool, worked out from the
    /// controller's reported position.
    /// </summary>
    [ObservableProperty]
    private int _executedSegmentCount;

    /// <summary>
    /// True while the marker is travelling to the position the controller last reported, so the view
    /// draws the path coarsely.
    /// </summary>
    /// <remarks>
    /// Published because the view has to know: redrawing a large toolpath in full costs tens of
    /// milliseconds, so while the tool is being followed the canvas draws it with a stride and returns
    /// to the complete path the moment this goes back to false. Without that, a 20 Hz marker redraws the
    /// whole path twenty times a second and the UI thread never catches up.
    /// </remarks>
    [ObservableProperty]
    private bool _isToolMoving;

    /// <summary>
    /// True while the controller is running the program. The view draws the toolpath coarsely while it
    /// is, because the progress highlight changes as the machine moves and a full repaint per change
    /// leaves the UI thread no room to answer.
    /// </summary>
    [ObservableProperty]
    private bool _isJobRunning;

    /// <summary>
    /// The line the machine has reached, for the views that show progress by line (the program listing).
    /// It is derived from the path progress, so it cannot run ahead of the axes the way the sender's
    /// acknowledged-line count does.
    /// </summary>
    /// <remarks>
    /// The line under the tool is the one being cut: everything before it is behind the machine, which is
    /// exactly what a line-based progress display wants. Once the machine has reached the end of the path
    /// this is one past the last move, so the whole program reads as executed. Standing still with no run
    /// under way reports nothing — the program has not even been sent yet.
    /// </remarks>
    [ObservableProperty]
    private int _machineLine;

    /// <summary>
    /// Follow <paramref name="geometry"/>: the path the reported positions are matched against, and the
    /// line numbers behind the by-line progress.
    /// </summary>
    /// <remarks>
    /// A new program says nothing about the machine, so the highlight, the line and the marker's estimate
    /// all start over — while the marker itself stays where the controller last said the tool was,
    /// because that is still true.
    /// </remarks>
    public void Track(ToolpathGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);

        // Ends any follow still running.
        _motionGeneration++;

        IsToolMoving = false;
        ToolMarker = ToolPosition;

        _geometry = geometry;
        _progress = new ToolpathProgress(geometry);
        _reportedLineNumber = 0;
        ExecutedSegmentCount = 0;
        MachineLine = 0;
    }

    /// <summary>States in which the controller is working through the program.</summary>
    private static bool IsRunning(JobState state) =>
        state is JobState.Running or JobState.Paused or JobState.AwaitingToolChange;

    /// <summary>
    /// The runner reports from its streaming task, so the flag is marshalled. A run that starts from rest
    /// also starts the highlight over: the machine may be parked anywhere (the operator can run a program
    /// from its middle), and where it is has to be worked out again.
    /// </summary>
    private void OnJobStateChanged(object? sender, JobState state) =>
        _dispatcher.Post(() =>
        {
            bool running = IsRunning(state);

            if (running && !IsJobRunning)
            {
                _reportedLineNumber = 0;
                int startLine = _runner.CurrentLine + 1;
                if (startLine > 1)
                    _progress.JumpToSegment(FindFirstSegmentAtOrAfterLine(startLine));
                else
                    _progress.Reset();
                UpdateMachineLine();
            }

            IsJobRunning = running;
        });

    /// <summary>
    /// Follow the machine: the reported position is where the tool is, and the path progress is whatever
    /// it has passed.
    /// </summary>
    /// <remarks>
    /// Reports arrive on the receive thread, so everything they touch is marshalled to the UI thread —
    /// the renderer reads the marker and the highlight from there.
    /// </remarks>
    private void OnStatusReportReceived(object? sender, ControllerState report)
    {
        Point6D position = report.MachinePosition;
        var reported = new Point3D(position.X, position.Y, position.Z);
        int lineNumber = report.LineNumber;

        _dispatcher.Post(() =>
        {
            try
            {
                _reportedLineNumber = lineNumber > 0 ? lineNumber : 0;
                FollowMachine(reported);
            }
            catch (Exception ex)
            {
                // A redraw must never take the app down; trace it and carry on.
                System.Diagnostics.Trace.TraceError($"ViewerFollow: progress update failed: {ex}");
            }
        });
    }

    /// <summary>Take one reported machine position and move the highlight and the marker to it.</summary>
    private void FollowMachine(Point3D reported)
    {
        // A lathe program in diameter mode names X as a diameter while the path was built at the radius,
        // so the report is put in the same frame before it is matched to the path — and before the marker
        // is moved to it, or the tool would draw twice as far out as the part.
        if (_geometry.LatheMode == LatheMode.Diameter)
            reported = new Point3D(reported.X * 0.5d, reported.Y, reported.Z);

        // A stationary machine keeps reporting the same position (every 250 ms in the app): there is
        // nothing to follow, and the path must go back to being drawn in full.
        bool moved = !SamePosition(reported, ToolPosition);

        ToolPosition = reported;
        ExecutedSegmentCount = _progress.Advance(reported);
        UpdateMachineLine();

        // The marker follows the machine with or without a program loaded: it is where the tool is, and a
        // jog moves it just as a program does.
        if (moved && !IsToolMoving)
            StartFollow();
    }

    /// <summary>Work the machine's line out of where it is along the path.</summary>
    private void UpdateMachineLine()
    {
        if (IsJobRunning && _reportedLineNumber > 0)
        {
            MachineLine = _reportedLineNumber;
            return;
        }

        if (_geometry.IsEmpty)
        {
            MachineLine = 0;
            return;
        }

        int count = _progress.ExecutedSegmentCount;

        // Nothing has been reported that puts the machine on the path and no run is under way (the tool
        // is parked at the start of the first move): no line has been reached yet.
        if (count == 0 && !IsJobRunning)
        {
            MachineLine = 0;
            return;
        }

        // The machine is off the path (the operator jogged away): keep the last line rather than
        // pretending nothing has run.
        if (!_progress.IsOnPath)
            return;

        MachineLine = count >= _geometry.SegmentCount
            ? (int)_geometry.LineNumbers[^1] + 1
            : (int)_geometry.LineNumbers[count];
    }

    private int FindFirstSegmentAtOrAfterLine(int line)
    {
        for (int i = 0; i < _geometry.SegmentCount; i++)
        {
            if (_geometry.LineNumbers[i] >= line)
                return i;
        }

        return _geometry.SegmentCount;
    }

    /// <summary>True when two positions are the same point (Point3D has no equality operator).</summary>
    private static bool SamePosition(Point3D a, Point3D b) =>
        a.X == b.X && a.Y == b.Y && a.Z == b.Z;

    /// <summary>
    /// Move the marker from where it is to the position the controller reported, at the pace of the
    /// reports: the next report re-anchors it, so the marker trails the machine by at most one report
    /// instead of guessing at the move that was sent.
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
                // Arrived. A report that arrives now starts a follow of its own; until then the marker
                // stands where the machine said it was.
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

    public void Dispose()
    {
        _runner.StateChanged -= OnJobStateChanged;
        _controller.StateChanged -= OnStatusReportReceived;

        // Ends any follow still running.
        _motionGeneration++;
    }
}
