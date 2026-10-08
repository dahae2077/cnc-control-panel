/*
 * StatusViewModel.cs - part of ioSender UI library
 *
 * Machine status display ViewModel.
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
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
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Services;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.UI.Features.MachineStatus;

/// <summary>
/// Displays parsed Grbl status: state, positions, overrides, signals, buffers.
/// Updates via <see cref="OnStatusReportReceived"/> called by the status polling loop.
/// </summary>
public partial class StatusViewModel : ObservableObject
{
    private readonly IGrblProtocol _grbl;

    /// <summary>
    /// The machine model, for the values only the controller's settings carry — the travel limits and
    /// the spindle speed range.
    /// </summary>
    private readonly IMachineState _machine;

    /// <summary>
    /// Reports arrive on the link's receive thread. Bound state is only ever touched through this,
    /// so the UI thread owns every change the DRO, the signals and the buffers show.
    /// </summary>
    private readonly IUiDispatcher _dispatcher;

    public StatusViewModel(IGrblProtocol grbl, IMachineState machine, OverrideViewModel overrides,
                           ICommunicationService commService, IUiDispatcher? dispatcher = null,
                           DroViewModel? dro = null)
    {
        _grbl = grbl;
        _machine = machine;
        Overrides = overrides;

        // Applied straight away when no UI framework registered one (unit tests, headless services).
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();

        // The host registers one (MachineStatusFeature) so the whole app shares a single follower;
        // a container built by hand — or a ViewModel constructed straight up — gets its own.
        Dro = dro ?? new DroViewModel(_dispatcher);

        // Subscribe to Grbl push events
        _grbl.StatusReportReceived += (_, report) => OnStatusReportReceived(report);

        // The controller names its axes once per link, in the $I+ handshake ("[AXS:4:XYZA]"). That is
        // the only place the count comes from, so it is read when a link comes up rather than at
        // construction — see ReportAxes for what the panels do with the answer.
        commService.Connected += (_, _) => _ = DetectAxesAsync();

        // Home / Unlock / Reset only mean something at the controller. They follow the link so they
        // read dead instead of looking alive while no command can reach the machine.
        IsControllerConnected = commService.ActiveStream?.IsOpen == true;
        commService.Connected += (_, _) => _dispatcher.Post(() => IsControllerConnected = true);
        commService.Disconnected += (_, _) => _dispatcher.Post(() => IsControllerConnected = false);
    }

    /// <summary>
    /// The override dials and the live feed rate. They are their own widget, so they are their own
    /// ViewModel — reports are handed over rather than copied, because only it knows whether a dial
    /// is still waiting for the steps it sent to land.
    /// </summary>
    public OverrideViewModel Overrides { get; }

    /// <summary>
    /// The coordinates the DRO draws. The values the controller reported stay on this ViewModel
    /// (<see cref="PosX"/>, <see cref="MposX"/>…); this one moves them between reports so the readout
    /// runs at frame rate instead of at the report rate. Every report is handed to it from
    /// <see cref="ApplyStatusReport"/>.
    /// </summary>
    public DroViewModel Dro { get; }

    /// <summary>
    /// The link is open. Home / Unlock / Reset only mean something at the controller, so they are
    /// enabled by this rather than looking alive while nothing can reach the machine. Maintained from
    /// <see cref="ICommunicationService"/>'s Connected/Disconnected events.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanControl))]
    [NotifyCanExecuteChangedFor(nameof(SoftResetCommand))]
    private bool _isControllerConnected;

    /// <summary>Gate for the controller controls in the bar: Home, Unlock, Reset.</summary>
    public bool CanControl => IsControllerConnected;

    // ── Grbl state ──────────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCheckMode))]
    private GrblStates _grblState = GrblStates.Unknown;

    [ObservableProperty]
    private string _message = string.Empty;

    [ObservableProperty]
    private TimeSpan _elapsedTime;

    [ObservableProperty]
    private int _substate;

    [ObservableProperty]
    private HomedState _homedState = HomedState.Unknown;

    // ── Positions (individual axis properties for XAML binding) ──

    [ObservableProperty]
    private double _posX, _posY, _posZ, _posA, _posB, _posC, _posU, _posV, _posW;

    [ObservableProperty]
    private double _mposX, _mposY, _mposZ, _mposA, _mposB, _mposC, _mposU, _mposV, _mposW;

    // ── Which axes the machine has ──────────────────────

    /// <summary>
    /// Axis letters the controller reported, or empty while it has not said. Empty is a real answer:
    /// a controller that reports no axis list (plain Grbl) has no rotary axes to lay out.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAxisA))]
    [NotifyPropertyChangedFor(nameof(HasAxisB))]
    [NotifyPropertyChangedFor(nameof(HasAxisC))]
    private string _reportedAxes = string.Empty;

    /// <remarks>
    /// The DRO's and the jog panel's A/B/C rows are built on these: the letters decide whether a row
    /// exists at all, so a machine without the axis never shows — and never reserves — anything for
    /// it. Letters are what counts, not the count: six axes reported as XYZUVW have no A to show.
    /// </remarks>
    public bool HasAxisA => ReportedAxes.Contains('A');

    /// <inheritdoc cref="HasAxisA" />
    public bool HasAxisB => ReportedAxes.Contains('B');

    /// <inheritdoc cref="HasAxisA" />
    public bool HasAxisC => ReportedAxes.Contains('C');

    /// <summary>
    /// Reads the axis list out of the controller's handshake and publishes it as
    /// <see cref="ReportedAxes"/>.
    /// </summary>
    /// <remarks>
    /// <see cref="GrblFirmwareInfo.NumAxes"/> stays 0 until something actually reports a count —
    /// <c>[AXS:n:letters]</c> always sets it, and only GrblHAL's <c>[OPT:...]</c> carries one — so a
    /// zero here means "no answer", not "no axes". Without that test the default
    /// <see cref="GrblFirmwareInfo.AxisLetters"/> ("XYZABCUVW") would read as a six-axis machine.
    /// </remarks>
    private async Task DetectAxesAsync()
    {
        try
        {
            GrblFirmwareInfo? info = await _grbl.GetFirmwareInfoAsync().ConfigureAwait(false);

            string axes = info is { NumAxes: > 0 }
                ? info.AxisLetters[..Math.Min(info.NumAxes, info.AxisLetters.Length)]
                : string.Empty;

            _dispatcher.Post(() => ReportedAxes = axes);
        }
        catch (Exception)
        {
            // A controller that will not answer leaves the axes unknown, so the rotary rows stay out
            // of the layout. Failing the connect over it would be worse.
        }
    }

    // ── Feed / spindle ──────────────────────────────────

    [ObservableProperty]
    private double _spindleRPM;

    [ObservableProperty]
    private double _actualSpindleRPM = double.NaN;

    // ── Spindle speed: the range the controller allows, and the speed dialled in ──

    /// <summary>
    /// Spindle speed range the controller allows, from its settings (<c>$31</c> minimum, <c>$30</c>
    /// maximum). Zero until the machine model has read them on connect.
    /// </summary>
    [ObservableProperty]
    private double _spindleMinRpm;

    /// <summary>
    /// Upper end of that range. Also the flag for "the range is known": a controller that reports no
    /// <c>$30</c> has no variable spindle for a slider to scale against.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSpindleRange))]
    private double _spindleMaxRpm;

    /// <summary>True once the controller has told us its spindle speed range.</summary>
    public bool HasSpindleRange => SpindleMaxRpm > 0d;

    /// <summary>
    /// The speed the operator dialled in, in RPM — what the slider shows and what the direction
    /// buttons start the spindle at.
    /// </summary>
    /// <remarks>
    /// The readout follows the slider as it is dragged (it is the same bound value), and the write to
    /// the controller waits for the drop (<see cref="CommitSpindleSpeedCommand"/>). What goes out is a
    /// bare <c>S</c> word, which is modal: it sets the speed without starting anything, so dialling
    /// while the spindle is stopped is safe and turning it up while it runs takes effect at once.
    /// </remarks>
    [ObservableProperty]
    private double _spindleRpmTarget;

    /// <summary>
    /// The operator let go of the speed slider: tell the controller the speed they ended up on.
    /// </summary>
    /// <remarks>
    /// Dialling sends nothing — a 420 px track would put a line on the link for every pixel, and every
    /// speed between two positions the operator never meant to stop at. One <c>S</c> word on the drop
    /// says the same thing.
    /// </remarks>
    [RelayCommand]
    private async Task CommitSpindleSpeedAsync() => await SendSpindleSpeedAsync(SpindleRpmTarget);

    /// <summary>Tells the controller the new speed. Neither starts nor stops the spindle.</summary>
    private async Task SendSpindleSpeedAsync(double rpm)
    {
        // Nothing to say to a controller that is not answering; the next commit tries again, which is
        // better than failing the panel over a speed the operator can re-dial.
        if (rpm <= 0d)
            return;

        try
        {
            await _grbl.SendLineAsync($"S{rpm:F0}", CancellationToken.None);
        }
        catch (Exception)
        {
        }
    }

    // ── Signals ─────────────────────────────────────────

    [ObservableProperty]
    private Signals _signals = Signals.Off;

    [ObservableProperty]
    private bool _isLimitX, _isLimitY, _isLimitZ;

    [ObservableProperty]
    private bool _isEStop;

    [ObservableProperty]
    private bool _isProbe;

    [ObservableProperty]
    private bool _isSafetyDoor;

    [ObservableProperty]
    private bool _isHold;

    [ObservableProperty]
    private bool _isCycleStart;

    // ── Buffer ──────────────────────────────────────────

    [ObservableProperty]
    private int _planBufferAvailable;

    [ObservableProperty]
    private int _rxBufferAvailable;

    // ── Accessory ───────────────────────────────────────

    [ObservableProperty]
    private string _accessoryState = string.Empty;

    [ObservableProperty]
    private bool _isMist;

    [ObservableProperty]
    private bool _isFlood;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSpindleOff))]
    [NotifyPropertyChangedFor(nameof(IsSpindleCW))]
    [NotifyPropertyChangedFor(nameof(IsSpindleCCW))]
    private char _spindleDirection = ' ';

    [ObservableProperty]
    private int _lineNumber;

    // ── Work coordinate system ──────────────────────────

    [ObservableProperty]
    private string _workCoordinateSystem = string.Empty;

    // ── Check mode ─────────────────────────────────────

    /// <summary>
    /// True while the controller is running a check-mode pass.
    /// </summary>
    /// <remarks>
    /// Taken from the reported state rather than remembered from the last command sent: a reset, the
    /// operator's reset button or another sender can turn check mode off without this app hearing
    /// about it, and a checkbox that disagreed with the controller would be worse than none.
    /// </remarks>
    public bool IsCheckMode => GrblState == GrblStates.Check;

    /// <summary>
    /// Called when a new Grbl status report is received (e.g. from ? or auto-report).
    /// Updates all bound properties at once.
    /// </summary>
    public void OnStatusReportReceived(GrblStateReport report) =>
        _dispatcher.Post(() => ApplyStatusReport(report));

    /// <summary>Updates all bound properties at once. Runs on the UI thread.</summary>
    private void ApplyStatusReport(GrblStateReport report)
    {
        GrblState = report.State;
        Substate = report.Substate;
        HomedState = report.HomedState;

        // Work position (individual axes for XAML)
        var wp = report.ComputedWorkPosition;
        PosX = wp.X; PosY = wp.Y; PosZ = wp.Z;
        PosA = wp.A; PosB = wp.B; PosC = wp.C;
        PosU = wp.U; PosV = wp.V; PosW = wp.W;

        // Machine position
        var mp = report.MachinePosition;
        MposX = mp.X; MposY = mp.Y; MposZ = mp.Z;
        MposA = mp.A; MposB = mp.B; MposC = mp.C;
        MposU = mp.U; MposV = mp.V; MposW = mp.W;

        // Overrides and the live feed rate belong to the override widget, which decides for itself
        // which of them a report may move (see OverrideViewModel).
        Overrides.ApplyReport(report);

        // The DRO draws the same two positions, at frame rate: its follower travels to each reported
        // position instead of jumping to it, and lands exactly on it (see DroViewModel).
        Dro.ApplyReport(report);

        // Feed / spindle
        SpindleRPM = report.SpindleRPM;
        ActualSpindleRPM = report.ActualSpindleRPM;

        // Signals
        Signals = report.InputSignals;
        IsLimitX = report.InputSignals.HasFlag(Signals.LimitX);
        IsLimitY = report.InputSignals.HasFlag(Signals.LimitY);
        IsLimitZ = report.InputSignals.HasFlag(Signals.LimitZ);
        IsEStop = report.InputSignals.HasFlag(Signals.EStop);
        IsProbe = report.InputSignals.HasFlag(Signals.Probe);
        IsSafetyDoor = report.InputSignals.HasFlag(Signals.SafetyDoor);
        IsHold = report.InputSignals.HasFlag(Signals.Hold);
        IsCycleStart = report.InputSignals.HasFlag(Signals.CycleStart);

        // Buffers
        PlanBufferAvailable = report.PlanBufferAvailable;
        RxBufferAvailable = report.RxBufferAvailable;

        // Accessory
        AccessoryState = report.AccessoryState;
        IsMist = report.Mist;
        IsFlood = report.Flood;
        SpindleDirection = report.SpindleState;

        // Only the settings carry the spindle range, so the machine model is the source; it stays
        // zero until MachineModelUpdater has read $30/$31 after a connect.
        SpindleMinRpm = _machine.SpindleMinRPM;
        SpindleMaxRpm = _machine.SpindleMaxRPM;

        LineNumber = report.LineNumber;

        // WCS
        WorkCoordinateSystem = report.WorkCoordinateSystem;
    }

    /// <summary>
    /// Request an immediate status report from Grbl.
    /// </summary>
    [RelayCommand]
    private async Task RefreshStatusAsync(CancellationToken ct)
    {
        await _grbl.StatusReportAsync(ct);
    }

    /// <summary>
    /// Send a soft-reset (Ctrl-X) to the controller.
    /// </summary>
    /// <remarks>
    /// The gate is on the command, not only on the button: Ctrl-X invokes this command directly
    /// (MainWindow's key binding), and a shortcut that resets a machine with no link is a press the
    /// operator would never be told about.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanControl))]
    private async Task SoftResetAsync(CancellationToken ct)
    {
        await _grbl.SoftResetAsync(ct);
    }

    // ── Home / Unlock ──────────────────────────────────

    /// <summary>$H — 원점 복귀</summary>
    [RelayCommand]
    private async Task HomeAsync(CancellationToken ct)
    {
        await _grbl.HomeAsync(ct);
    }

    /// <summary>$X — 알람 잠금 해제</summary>
    [RelayCommand]
    private async Task UnlockAsync(CancellationToken ct)
    {
        await _grbl.UnlockAsync(ct);
    }

    // ── Zero axes ──────────────────────────────────────
    //
    // G10 L20 P0 writes the *active work coordinate system* (G54 unless the operator picked another),
    // so the value the DRO shows and the value a program reads are the same one — the DRO is the
    // origin GCode works from. G92 would leave only a temporary offset that the next program does not
    // see. P0 means "the active system", and the legacy ioSender zeroed the same way
    // (CNC Controls/DROControl.xaml.cs: "G10L20P0" + axis + "0").
    //
    // None of these touch the machine coordinates: only homing can move that origin.

    /// <summary>G10 L20 P0 X0 — X축을 지금 위치로 (활성 工件좌표계의 원점)</summary>
    [RelayCommand]
    private async Task ZeroXAsync(CancellationToken ct)
    {
        await _grbl.SendLineAsync("G10 L20 P0 X0", ct);
    }

    /// <summary>G10 L20 P0 Y0 — Y축을 지금 위치로</summary>
    [RelayCommand]
    private async Task ZeroYAsync(CancellationToken ct)
    {
        await _grbl.SendLineAsync("G10 L20 P0 Y0", ct);
    }

    /// <summary>G10 L20 P0 Z0 — Z축을 지금 위치로</summary>
    [RelayCommand]
    private async Task ZeroZAsync(CancellationToken ct)
    {
        await _grbl.SendLineAsync("G10 L20 P0 Z0", ct);
    }

    /// <summary>G10 L20 P0 A0 — A축(회전)을 지금 위치로</summary>
    [RelayCommand]
    private async Task ZeroAAsync(CancellationToken ct)
    {
        await _grbl.SendLineAsync("G10 L20 P0 A0", ct);
    }

    /// <summary>G10 L20 P0 B0 — B축(회전)을 지금 위치로</summary>
    [RelayCommand]
    private async Task ZeroBAsync(CancellationToken ct)
    {
        await _grbl.SendLineAsync("G10 L20 P0 B0", ct);
    }

    /// <summary>G10 L20 P0 C0 — C축(회전)을 지금 위치로</summary>
    [RelayCommand]
    private async Task ZeroCAsync(CancellationToken ct)
    {
        await _grbl.SendLineAsync("G10 L20 P0 C0", ct);
    }

    // ── Spindle direction ──────────────────────────────

    /// <summary>M5 — 스핀들 정지</summary>
    [RelayCommand]
    private async Task SpindleOffAsync(CancellationToken ct)
    {
        await _grbl.SendLineAsync("M5", ct);
    }

    /// <summary>M3 — 스핀들 정회전 (CW)</summary>
    [RelayCommand]
    private async Task SpindleCWAsync(CancellationToken ct)
    {
        await _grbl.SendLineAsync("M3", ct);
    }

    /// <summary>M4 — 스핀들 역회전 (CCW)</summary>
    [RelayCommand]
    private async Task SpindleCCWAsync(CancellationToken ct)
    {
        await _grbl.SendLineAsync("M4", ct);
    }

    // ── Coolant ────────────────────────────────────────

    /// <summary>Flood 절삭유 토글 (M8/M9)</summary>
    [RelayCommand]
    private async Task CoolantFloodToggleAsync(CancellationToken ct)
    {
        await _grbl.CoolantFloodToggleAsync(ct);
    }

    /// <summary>Mist 절삭유 토글 (M7/M9)</summary>
    [RelayCommand]
    private async Task CoolantMistToggleAsync(CancellationToken ct)
    {
        await _grbl.CoolantMistToggleAsync(ct);
    }

    // ── Check mode ─────────────────────────────────────

    /// <summary>
    /// $C — 드라이런 토글. 컨트롤러가 프로그램을 해석·검증만 하고 움직이지 않는다.
    /// </summary>
    /// <remarks>
    /// 상태는 여기서 뒤집지 않는다: 컨트롤러가 다음 상태보고에서 <c>Check</c> 로 알려주고
    /// <see cref="IsCheckMode"/> 가 그것을 읽는다.
    /// </remarks>
    [RelayCommand]
    private async Task CheckModeToggleAsync(CancellationToken ct)
    {
        await _grbl.CheckModeToggleAsync(ct);
    }

    // ── Spindle direction computed properties ──────────

    /// <summary>스핀들이 정지 상태인가?</summary>
    public bool IsSpindleOff => SpindleDirection == ' ';
    /// <summary>스핀들이 정회전(CW) 상태인가?</summary>
    public bool IsSpindleCW => SpindleDirection == 'S';
    /// <summary>스핀들이 역회전(CCW) 상태인가?</summary>
    public bool IsSpindleCCW => SpindleDirection == 'C';
}
