/*
 * DroViewModel.cs - part of ioSender UI library
 *
 * DRO 표시: 컨트롤러가 보고한 좌표로, 보고 사이는 프레임 단위로 움직인다.
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2026, Io Engineering (Terje Io)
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
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Grbl;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.MachineStatus;

/// <summary>
/// The coordinates the DRO draws: the positions the controller reported, moved by the app between
/// two reports so the readout runs at frame rate instead of stepping at the status polling rate.
/// </summary>
/// <remarks>
/// <para>
/// The link is untouched — <c>StatusPollingService</c> still asks for a report every 250 ms and this
/// class sends nothing at all. What changes is how often the numbers on screen are written: a report
/// re-aims them, and the frames in between carry them there. The value they land on is always a
/// position the controller reported, so the display is at most one report behind — never ahead of
/// the machine.
/// </para>
/// <para>
/// The reported values themselves stay on <see cref="StatusViewModel"/> unchanged
/// (<c>MposX</c>/<c>PosX</c>…): those are what the controller said, and what tests, diagnostics and
/// anything else that needs the truth reads. This is the display on top of them.
/// </para>
/// <para>
/// <see cref="ApplyReport"/> and every frame run on the UI thread; the frame clock arrives through
/// <see cref="IUiDispatcher"/>, and reports are handed over from the link's receive thread by
/// <see cref="StatusViewModel"/>.
/// </para>
/// </remarks>
public sealed partial class DroViewModel : ObservableObject
{
    /// <summary>
    /// How long a report takes to fall between two frames — 33 ms is 30 FPS.
    /// </summary>
    /// <remarks>
    /// The point of the frames is smooth movement on a 60 Hz display; the reported data underneath
    /// is still one position per <see cref="TravelMilliseconds"/>.
    /// </remarks>
    private const int FrameMilliseconds = 33;

    /// <summary>
    /// How long the numbers take to travel to a reported position, in milliseconds.
    /// </summary>
    /// <remarks>
    /// It is the status polling interval (<c>StatusPollingService.Interval</c>, 250 ms): a report
    /// re-aims the display, which reaches it just as the next report lands. Travelling faster would
    /// leave the numbers standing still waiting for the next one; travelling slower would make the
    /// display lag more than one report behind the machine.
    /// </remarks>
    public const int TravelMilliseconds = 250;

    private readonly IUiDispatcher _dispatcher;

    /// <summary>Where the numbers are, where they came from and where they are going.</summary>
    private readonly DroMotion _motion = new(TravelMilliseconds);

    /// <summary>True while a frame is already on its way, so a report does not queue a second one.</summary>
    private bool _frameQueued;

    /// <summary>False until the first report of a link, whose position is set rather than travelled to.</summary>
    private bool _hasPosition;

    public DroViewModel(IUiDispatcher? dispatcher = null)
    {
        // Applied straight away when no UI framework registered one (unit tests, headless services).
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();
    }

    // ── Work coordinates as the DRO draws them ──────────

    [ObservableProperty]
    private double _posX, _posY, _posZ, _posA, _posB, _posC, _posU, _posV, _posW;

    // ── Machine coordinates as the DRO draws them ───────

    [ObservableProperty]
    private double _mposX, _mposY, _mposZ, _mposA, _mposB, _mposC, _mposU, _mposV, _mposW;

    /// <summary>
    /// Take one status report: the new position is either shown at once or travelled to, depending on
    /// whether the machine is moving.
    /// </summary>
    /// <remarks>
    /// A standing machine that reports a new position is not moving — the work origin was set, a
    /// homing move ended, the controller was reset. Those are jumps, and animating them would draw
    /// movement the machine never made. Only Run, Jog and Home are motion, and only they are smoothed.
    /// </remarks>
    public void ApplyReport(GrblStateReport report)
    {
        Point6D work = report.ComputedWorkPosition;
        Point6D machine = report.MachinePosition;

        if (!_hasPosition || !IsMoving(report.State))
        {
            _hasPosition = true;
            _motion.Snap(work, machine);
            Publish();
            return;
        }

        _motion.MoveTo(work, machine, Environment.TickCount64);

        if (_motion.IsMoving)
            ScheduleFrame();
    }

    /// <summary>The states in which the controller is driving the axes.</summary>
    private static bool IsMoving(GrblStates state) =>
        state is GrblStates.Run or GrblStates.Jog or GrblStates.Home;

    /// <summary>
    /// Queue the frame after this one. Called from the UI thread only, so a report arriving while a
    /// frame is in flight re-aims the travel instead of racing the loop for it.
    /// </summary>
    private void ScheduleFrame()
    {
        if (_frameQueued)
            return;

        _frameQueued = true;
        _ = FrameDueAsync();
    }

    private async Task FrameDueAsync()
    {
        await Task.Delay(FrameMilliseconds).ConfigureAwait(false);
        _dispatcher.Post(OnFrame);
    }

    /// <summary>Write one frame. Runs on the UI thread.</summary>
    private void OnFrame()
    {
        _frameQueued = false;

        // Still travelling: carry on. Arrived: the numbers are the reported position, and the next
        // report starts the next travel — a standing machine has nothing to redraw.
        if (_motion.Advance(Environment.TickCount64))
            ScheduleFrame();

        Publish();
    }

    /// <summary>Publish where the numbers are now. Unchanged values raise nothing.</summary>
    private void Publish()
    {
        Point6D work = _motion.Work;
        Point6D machine = _motion.Machine;

        PosX = work.X; PosY = work.Y; PosZ = work.Z;
        PosA = work.A; PosB = work.B; PosC = work.C;
        PosU = work.U; PosV = work.V; PosW = work.W;

        MposX = machine.X; MposY = machine.Y; MposZ = machine.Z;
        MposA = machine.A; MposB = machine.B; MposC = machine.C;
        MposU = machine.U; MposV = machine.V; MposW = machine.W;
    }
}
