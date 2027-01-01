/*
 * MachineOperationState.cs - part of GrblPilot UI library
 *
 * Single source of truth for application-level operation state and MVVM interlock flags.
 */

using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;

namespace GrblPilot.UI.Services;

/// <summary>
/// Unified application operation mode derived from connection, controller status,
/// job runner state, MDI execution, jogging, and probing.
/// </summary>
public enum AppOperationState
{
    Disconnected,
    Alarm,
    Door,
    Sleep,
    Homing,
    JobRunning,
    JobPaused,
    AwaitingToolChange,
    MdiRunning,
    Jogging,
    Probing,
    CheckMode,
    Idle
}

/// <summary>
/// Coordinates mutual interlocks between NC jobs, MDI, jogging, DRO zeroing, probing,
/// homing, and manual machine controls via derived boolean gates.
/// </summary>
public interface IMachineOperationState : System.ComponentModel.INotifyPropertyChanged
{
    AppOperationState Current { get; }

    bool IsConnected { get; }
    ControllerStatus ControllerStatus { get; }
    JobState JobState { get; }
    bool IsAdHocJob { get; }
    bool IsMdiSending { get; }
    bool IsJogging { get; }
    bool IsProbing { get; }

    // ── Derived interlock gates ─────────────────────────

    bool CanStartJob { get; }
    bool CanPauseJob { get; }
    bool CanStopJob { get; }
    bool CanLoadFile { get; }
    bool CanJog { get; }
    bool CanSendMdi { get; }
    bool CanStopMdi { get; }
    bool CanZeroDro { get; }
    bool CanZeroDroZ { get; }
    bool CanChangeWcs { get; }
    bool CanHome { get; }
    bool CanProbe { get; }
    bool CanControlSpindle { get; }
    bool CanControlCoolant { get; }
    bool CanAdjustOverrides { get; }
    bool CanUnlock { get; }
    bool CanSoftReset { get; }
    bool CanWriteSettings { get; }

    // ── State inputs ────────────────────────────────────

    void SetConnected(bool connected);
    void SetControllerStatus(ControllerStatus status);
    void SetJobState(JobState jobState, bool isAdHoc);
    void SetMdiSending(bool sending);
    void SetJogging(bool jogging);
    void SetProbing(bool probing);
}

/// <summary>
/// Default implementation of <see cref="IMachineOperationState"/>.
/// Evaluates a single deterministic priority order whenever any input changes.
/// </summary>
public sealed class MachineOperationState : ObservableObject, IMachineOperationState
{
    private readonly IUiDispatcher _dispatcher;

    private bool _isConnected;
    private ControllerStatus _controllerStatus = ControllerStatus.Unknown;
    private JobState _jobState = JobState.Idle;
    private bool _isAdHocJob;
    private bool _isMdiSending;
    private bool _isJogging;
    private bool _isProbing;
    private AppOperationState _current = AppOperationState.Disconnected;

    public MachineOperationState(IUiDispatcher? dispatcher = null)
    {
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();
    }

    public AppOperationState Current => _current;
    public bool IsConnected => _isConnected;
    public ControllerStatus ControllerStatus => _controllerStatus;
    public JobState JobState => _jobState;
    public bool IsAdHocJob => _isAdHocJob;
    public bool IsMdiSending => _isMdiSending;
    public bool IsJogging => _isJogging;
    public bool IsProbing => _isProbing;

    // ── Derived interlock gates (confirmed policy) ──────
    //
    // Policy decisions:
    //  1) AwaitingToolChange (M6): Jog (X/Y/Z), Z probing, and Z zeroing allowed.
    //  2) JobPaused: Jog and manual spindle toggle allowed.
    //  3) Coolant (Flood/Mist): Allowed during JobRunning, MdiRunning, Jogging, JobPaused, AwaitingToolChange.

    public bool CanStartJob => _current is
        AppOperationState.Idle or
        AppOperationState.CheckMode or
        AppOperationState.JobPaused or
        AppOperationState.AwaitingToolChange;

    public bool CanPauseJob => _current is
        AppOperationState.JobRunning or
        AppOperationState.MdiRunning;

    public bool CanStopJob => _current is
        AppOperationState.Door or
        AppOperationState.JobRunning or
        AppOperationState.JobPaused or
        AppOperationState.AwaitingToolChange or
        AppOperationState.MdiRunning or
        AppOperationState.Jogging or
        AppOperationState.Probing or
        AppOperationState.CheckMode;

    public bool CanLoadFile => _current is
        AppOperationState.Disconnected or
        AppOperationState.Alarm or
        AppOperationState.Sleep or
        AppOperationState.CheckMode or
        AppOperationState.Idle;

    public bool CanJog => _current is
        AppOperationState.Idle or
        AppOperationState.JobPaused or
        AppOperationState.AwaitingToolChange or
        AppOperationState.Jogging;

    public bool CanSendMdi => _current == AppOperationState.Idle;

    public bool CanStopMdi => _current is
        AppOperationState.MdiRunning or
        AppOperationState.Jogging;

    public bool CanZeroDro => _current == AppOperationState.Idle;

    public bool CanZeroDroZ => _current is
        AppOperationState.Idle or
        AppOperationState.AwaitingToolChange;

    public bool CanChangeWcs => _current == AppOperationState.Idle;

    public bool CanHome => _current is
        AppOperationState.Idle or
        AppOperationState.Alarm;

    public bool CanProbe => _current is
        AppOperationState.Idle or
        AppOperationState.AwaitingToolChange;

    public bool CanControlSpindle => _current is
        AppOperationState.Idle or
        AppOperationState.JobPaused;

    public bool CanControlCoolant => _current is
        AppOperationState.Idle or
        AppOperationState.JobRunning or
        AppOperationState.JobPaused or
        AppOperationState.AwaitingToolChange or
        AppOperationState.MdiRunning or
        AppOperationState.Jogging;

    public bool CanAdjustOverrides => _current is
        AppOperationState.Idle or
        AppOperationState.JobRunning or
        AppOperationState.JobPaused or
        AppOperationState.MdiRunning;

    public bool CanUnlock => _current == AppOperationState.Alarm;

    public bool CanSoftReset => _current is
        AppOperationState.Idle or
        AppOperationState.Alarm or
        AppOperationState.Door or
        AppOperationState.Sleep or
        AppOperationState.CheckMode;

    public bool CanWriteSettings => _current == AppOperationState.Idle;

    // ── State inputs ────────────────────────────────────

    public void SetConnected(bool connected) =>
        _dispatcher.Post(() =>
        {
            if (_isConnected == connected)
                return;
            _isConnected = connected;
            if (!connected)
            {
                _controllerStatus = ControllerStatus.Unknown;
                _isMdiSending = false;
                _isJogging = false;
                _isProbing = false;
            }
            Recompute();
        });

    public void SetControllerStatus(ControllerStatus status) =>
        _dispatcher.Post(() =>
        {
            if (_controllerStatus == status)
                return;
            _controllerStatus = status;
            Recompute();
        });

    public void SetJobState(JobState jobState, bool isAdHoc) =>
        _dispatcher.Post(() =>
        {
            if (_jobState == jobState && _isAdHocJob == isAdHoc)
                return;
            _jobState = jobState;
            _isAdHocJob = isAdHoc;
            Recompute();
        });

    public void SetMdiSending(bool sending) =>
        _dispatcher.Post(() =>
        {
            if (_isMdiSending == sending)
                return;
            _isMdiSending = sending;
            Recompute();
        });

    public void SetJogging(bool jogging) =>
        _dispatcher.Post(() =>
        {
            if (_isJogging == jogging)
                return;
            _isJogging = jogging;
            Recompute();
        });

    public void SetProbing(bool probing) =>
        _dispatcher.Post(() =>
        {
            if (_isProbing == probing)
                return;
            _isProbing = probing;
            Recompute();
        });

    private void Recompute()
    {
        AppOperationState next = ComputeState();
        if (next == _current)
            return;

        _current = next;
        OnPropertyChanged(nameof(Current));
        OnPropertyChanged(nameof(CanStartJob));
        OnPropertyChanged(nameof(CanPauseJob));
        OnPropertyChanged(nameof(CanStopJob));
        OnPropertyChanged(nameof(CanLoadFile));
        OnPropertyChanged(nameof(CanJog));
        OnPropertyChanged(nameof(CanSendMdi));
        OnPropertyChanged(nameof(CanStopMdi));
        OnPropertyChanged(nameof(CanZeroDro));
        OnPropertyChanged(nameof(CanZeroDroZ));
        OnPropertyChanged(nameof(CanChangeWcs));
        OnPropertyChanged(nameof(CanHome));
        OnPropertyChanged(nameof(CanProbe));
        OnPropertyChanged(nameof(CanControlSpindle));
        OnPropertyChanged(nameof(CanControlCoolant));
        OnPropertyChanged(nameof(CanAdjustOverrides));
        OnPropertyChanged(nameof(CanUnlock));
        OnPropertyChanged(nameof(CanSoftReset));
        OnPropertyChanged(nameof(CanWriteSettings));
    }

    private AppOperationState ComputeState()
    {
        if (!_isConnected)
            return AppOperationState.Disconnected;

        if (_controllerStatus == ControllerStatus.Alarm)
            return AppOperationState.Alarm;

        if (_controllerStatus == ControllerStatus.Door)
            return AppOperationState.Door;

        if (_controllerStatus == ControllerStatus.Sleep)
            return AppOperationState.Sleep;

        if (_controllerStatus == ControllerStatus.Home)
            return AppOperationState.Homing;

        if (_jobState == JobState.AwaitingToolChange || _controllerStatus == ControllerStatus.Tool)
            return AppOperationState.AwaitingToolChange;

        if (_isProbing)
            return AppOperationState.Probing;

        if (_isMdiSending || (_isAdHocJob && _jobState is JobState.Running or JobState.Paused))
            return AppOperationState.MdiRunning;

        if (_jobState == JobState.Running)
            return AppOperationState.JobRunning;

        if (_jobState == JobState.Paused || _controllerStatus == ControllerStatus.Hold)
            return AppOperationState.JobPaused;

        if (_isJogging || _controllerStatus == ControllerStatus.Jog)
            return AppOperationState.Jogging;

        if (_controllerStatus == ControllerStatus.Run)
            return AppOperationState.JobRunning;

        if (_controllerStatus == ControllerStatus.Check)
            return AppOperationState.CheckMode;

        return AppOperationState.Idle;
    }
}
