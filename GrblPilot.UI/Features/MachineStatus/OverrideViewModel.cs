/*
 * OverrideViewModel.cs - part of ioSender UI library
 *
 * Feature: the operator's override dials (feed, rapid, spindle) and the live feed rate.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.MachineStatus;

/// <summary>
/// The three overrides — feed, rapid and spindle — plus the live feed rate, as one widget.
/// </summary>
/// <remarks>
/// <para>
/// A controller has no "set the override to 150%" command; everything it takes is relative — reset
/// to 100%, or step up/down. A dial therefore cannot state its value, it can only walk the
/// controller to it — <see cref="IControllerProtocol.StepFeedOverrideAsync"/> sends the run of
/// steps, except at 100% where <see cref="IControllerProtocol.ResetFeedOverrideAsync"/> is one
/// byte (the controller's own reset, not a walk back). Skipping that is what makes an override feel
/// broken: the slider moves, nothing goes out, and the next status report puts the value straight
/// back.
/// </para>
/// <para>
/// The steps are worked out from the dial's <em>previous</em> value, not from the last report. Ours
/// are the only override commands on the link, so the previous value is where the controller already
/// is (or is about to be), which makes each edit a plain difference and keeps two quick drags from
/// sending the same steps twice.
/// </para>
/// <para>
/// Reports are still the truth about the machine — that is the only way an outside change (a panel
/// button, a reset, another sender) shows up here — so they are mirrored onto the dials, except while
/// a run of steps is unconfirmed (<see cref="OverridePending"/>). The ranges are the controller's:
/// 10–200% for feed and spindle, 25/50/100% for rapid, and the dials clamp to them so every run ends
/// somewhere the controller can reach.
/// </para>
/// </remarks>
public partial class OverrideViewModel : ObservableObject
{
    /// <summary>Lowest override the controller takes for feed and spindle, in percent.</summary>
    private const int MinPercent = 10;

    /// <summary>Highest override the controller takes for feed and spindle, in percent.</summary>
    private const int MaxPercent = 200;

    /// <summary>The dial position that needs no stepping — the controller resets there in one byte.</summary>
    private const int FullPercent = 100;

    /// <summary>The only rapid overrides there are: 25%, 50% and 100%.</summary>
    private static readonly int[] RapidStops = [25, 50, 100];

    private readonly IControllerProtocol _controller;
    private readonly IMachineOperationState? _operationState;

    private OverridePending _feedPending, _rapidPending, _spindlePending;
    private bool _mirroring;

    private int _feedOverride = 100, _rapidOverride = 100, _spindleOverride = 100;

    public OverrideViewModel(IControllerProtocol controller, IMachineOperationState? operationState = null)
    {
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _operationState = operationState;

        if (_operationState is not null)
        {
            _operationState.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(IMachineOperationState.CanAdjustOverrides)
                    or nameof(IMachineOperationState.Current))
                {
                    OnPropertyChanged(nameof(CanAdjustOverrides));
                    StepFeedOverrideCommand.NotifyCanExecuteChanged();
                    ResetFeedOverrideCommand.NotifyCanExecuteChanged();
                    SetRapidOverrideCommand.NotifyCanExecuteChanged();
                    StepSpindleOverrideCommand.NotifyCanExecuteChanged();
                    ResetSpindleOverrideCommand.NotifyCanExecuteChanged();
                }
            };
        }
    }

    /// <summary>True when feed/rapid/spindle overrides may be adjusted in the current operation state.</summary>
    public bool CanAdjustOverrides => _operationState?.CanAdjustOverrides ?? true;

    /// <summary>Feed rate the controller reports: mm/min, or in/min while it is in G20.</summary>
    [ObservableProperty]
    private double _feedRate;

    /// <summary>Feed override in percent, as the operator dialled it.</summary>
    public int FeedOverride
    {
        get => _feedOverride;
        set
        {
            int dialled = Math.Clamp(value, MinPercent, MaxPercent);
            int previous = _feedOverride;

            if (!SetProperty(ref _feedOverride, dialled, nameof(FeedOverride)))
            {
                if (dialled != value)
                    OnPropertyChanged(nameof(FeedOverride));
                return;
            }

            OnPropertyChanged(nameof(IsFeedOverridden));

            if (_mirroring)
                return;

            _feedPending.Request(dialled);
            _ = SendAsync(() => dialled == FullPercent
                ? _controller.ResetFeedOverrideAsync()
                : _controller.StepFeedOverrideAsync(dialled - previous));
        }
    }

    /// <summary>True when feed override is not at the default 100%.</summary>
    public bool IsFeedOverridden => _feedOverride != FullPercent;

    /// <summary>Rapid override in percent. The controller knows three stops: 25, 50 and 100.</summary>
    public int RapidOverride
    {
        get => _rapidOverride;
        set
        {
            int dialled = NearestRapidStop(value);
            int previous = _rapidOverride;

            if (!SetProperty(ref _rapidOverride, dialled, nameof(RapidOverride)))
                return;

            OnPropertyChanged(nameof(IsRapid25));
            OnPropertyChanged(nameof(IsRapid50));
            OnPropertyChanged(nameof(IsRapid100));

            if (_mirroring)
                return;

            _rapidPending.Request(dialled);

            if (dialled == previous)
                return;

            _ = SendAsync(() => _controller.SetRapidOverrideAsync(dialled));
        }
    }

    /// <summary>True when rapid override is 25%.</summary>
    public bool IsRapid25 => _rapidOverride == 25;

    /// <summary>True when rapid override is 50%.</summary>
    public bool IsRapid50 => _rapidOverride == 50;

    /// <summary>True when rapid override is 100%.</summary>
    public bool IsRapid100 => _rapidOverride == 100;

    /// <summary>Spindle override in percent, as the operator dialled it.</summary>
    public int SpindleOverride
    {
        get => _spindleOverride;
        set
        {
            int dialled = Math.Clamp(value, MinPercent, MaxPercent);
            int previous = _spindleOverride;

            if (!SetProperty(ref _spindleOverride, dialled, nameof(SpindleOverride)))
            {
                if (dialled != value)
                    OnPropertyChanged(nameof(SpindleOverride));
                return;
            }

            OnPropertyChanged(nameof(IsSpindleOverridden));

            if (_mirroring)
                return;

            _spindlePending.Request(dialled);
            _ = SendAsync(() => dialled == FullPercent
                ? _controller.ResetSpindleOverrideAsync()
                : _controller.StepSpindleOverrideAsync(dialled - previous));
        }
    }

    /// <summary>True when spindle override is not at the default 100%.</summary>
    public bool IsSpindleOverridden => _spindleOverride != FullPercent;

    [RelayCommand(CanExecute = nameof(CanAdjustOverrides))]
    private void StepFeedOverride(string? delta)
    {
        if (int.TryParse(delta, out int step))
            FeedOverride += step;
    }

    [RelayCommand(CanExecute = nameof(CanAdjustOverrides))]
    private void ResetFeedOverride() => FeedOverride = FullPercent;

    [RelayCommand(CanExecute = nameof(CanAdjustOverrides))]
    private void SetRapidOverride(string? value)
    {
        if (int.TryParse(value, out int target))
            RapidOverride = target;
    }

    [RelayCommand(CanExecute = nameof(CanAdjustOverrides))]
    private void StepSpindleOverride(string? delta)
    {
        if (int.TryParse(delta, out int step))
            SpindleOverride += step;
    }

    [RelayCommand(CanExecute = nameof(CanAdjustOverrides))]
    private void ResetSpindleOverride() => SpindleOverride = FullPercent;

    /// <summary>
    /// Fold a status report in: the machine's truth, except for a dial that is still waiting for its
    /// steps to land. Called on the UI thread by the status ViewModel.
    /// </summary>
    public void ApplyReport(ControllerState report)
    {
        ArgumentNullException.ThrowIfNull(report);

        FeedRate = report.FeedRate;

        if (_feedPending.ShouldMirror(report.FeedOverride))
            Mirror(() => FeedOverride = report.FeedOverride);

        if (_rapidPending.ShouldMirror(report.RapidOverride))
            Mirror(() => RapidOverride = report.RapidOverride);

        if (_spindlePending.ShouldMirror(report.SpindleOverride))
            Mirror(() => SpindleOverride = report.SpindleOverride);
    }

    /// <summary>Set a dial from a report without treating the assignment as an operator edit.</summary>
    private void Mirror(Action assign)
    {
        _mirroring = true;

        try
        {
            assign();
        }
        finally
        {
            _mirroring = false;
        }
    }

    /// <summary>The rapid stop closest to what was dialled.</summary>
    private static int NearestRapidStop(int value)
    {
        int nearest = RapidStops[0];

        foreach (int stop in RapidStops)
        {
            if (Math.Abs(stop - value) < Math.Abs(nearest - value))
                nearest = stop;
        }

        return nearest;
    }

    /// <summary>
    /// Send a run of override commands, swallowing what a dead link throws. The dial keeps the
    /// operator's value and the next status report puts it back where the machine really is.
    /// </summary>
    private static async Task SendAsync(Func<Task> send)
    {
        try
        {
            await send();
        }
        catch (Exception)
        {
        }
    }
}
