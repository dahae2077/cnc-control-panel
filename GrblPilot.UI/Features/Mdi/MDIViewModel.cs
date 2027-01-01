/*
 * MDIViewModel.cs - part of ioSender UI library
 *
 * Manual Data Input (MDI) command entry and transmission.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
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

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.GCode.Editing;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Mdi;

/// <summary>
/// MDI (Manual Data Input) — allows users to type and send individual GCode/M-code
/// commands to the controller and see responses.
/// <para>
/// The box behaves like a command line: the commands sent from here are remembered, ↑/↓ walk
/// back and forward through them, and what is typed is completed from them (Tab takes the hint).
/// </para>
/// </summary>
public partial class MDIViewModel : ObservableObject
{
    /// <summary>How many sent commands are kept for recall and completion.</summary>
    private const int MaxHistory = 50;

    private readonly IControllerProtocol _controller;
    private readonly IJobRunner? _jobRunner;
    private readonly ILocalizationService? _localization;
    private readonly IMachineOperationState? _operationState;

    /// <summary>Commands sent from here, oldest first — the raw material for the command line.</summary>
    private readonly List<string> _history = [];

    /// <summary>Where recall stands in <see cref="_history"/>; the count means "not recalling".</summary>
    private int _recallIndex;

    /// <summary>What was in the box before recall started, so ↓ can bring it back.</summary>
    private string _draft = string.Empty;

    /// <summary>Cancels the currently running MDI command when the operator presses Stop.</summary>
    private CancellationTokenSource? _sendCts;

    /// <summary>Latest controller status reported by the link.</summary>
    private ControllerStatus _lastControllerState = ControllerStatus.Unknown;

    /// <summary>Latest controller sub-state (e.g. Hold:0 = stopped, Hold:1 = decelerating).</summary>
    private int _lastControllerSubstate;

    /// <summary>Completed when the controller finishes decelerating and is safe to soft-reset.</summary>
    private TaskCompletionSource<bool>? _decelerationWaiter;

    /// <summary>Guards <see cref="StopMDIAsync"/> against overlapping stop/ESC presses.</summary>
    private int _stopInProgress;

    public MDIViewModel(
        IControllerProtocol controller,
        ILocalizationService? localization = null,
        IJobRunner? jobRunner = null,
        IMachineOperationState? operationState = null)
    {
        _controller = controller;
        _localization = localization;
        _jobRunner = jobRunner;
        _operationState = operationState;
        _controller.StateChanged += OnStateChanged;

        if (_operationState is not null)
        {
            _operationState.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(IMachineOperationState.CanSendMdi)
                    or nameof(IMachineOperationState.CanStopMdi)
                    or nameof(IMachineOperationState.Current))
                {
                    OnPropertyChanged(nameof(CanSendMdi));
                    OnPropertyChanged(nameof(CanSendOrStopMdi));
                    SendMDICommand.NotifyCanExecuteChanged();
                    SendOrStopMDICommand.NotifyCanExecuteChanged();
                }
            };
        }
    }

    private void OnStateChanged(object? sender, ControllerState report)
    {
        _lastControllerState = report.State;
        _lastControllerSubstate = report.Substate;

        if (IsStoppedForReset(report.State, report.Substate))
            Interlocked.Exchange(ref _decelerationWaiter, null)?.TrySetResult(true);

        bool noActiveJob = _jobRunner is null
            || _jobRunner.State is JobState.Idle or JobState.Completed or JobState.Error;

        bool motion = noActiveJob
            && report.State is ControllerStatus.Run or ControllerStatus.Hold or ControllerStatus.Jog;

        IsMotionActive = motion;
    }

    private static bool IsStoppedForReset(ControllerStatus state, int substate) =>
        state is ControllerStatus.Idle or ControllerStatus.Alarm or ControllerStatus.Check
        || (state == ControllerStatus.Hold && substate == 0);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Suggestion))]
    [NotifyPropertyChangedFor(nameof(HasSuggestion))]
    private string _mdiText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStop))]
    [NotifyPropertyChangedFor(nameof(CanSendMdi))]
    [NotifyPropertyChangedFor(nameof(CanSendOrStopMdi))]
    [NotifyCanExecuteChangedFor(nameof(SendMDICommand))]
    [NotifyCanExecuteChangedFor(nameof(SendOrStopMDICommand))]
    private bool _isSending;

    partial void OnIsSendingChanged(bool value)
    {
        _operationState?.SetMdiSending(value);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStop))]
    [NotifyPropertyChangedFor(nameof(CanSendOrStopMdi))]
    [NotifyCanExecuteChangedFor(nameof(SendOrStopMDICommand))]
    private bool _isMotionActive;

    /// <summary>True while an MDI command is in flight or the controller is still moving from it.</summary>
    public bool CanStop => IsSending || IsMotionActive;

    /// <summary>True when a new MDI command is allowed to start under the current operation state.</summary>
    public bool CanSendMdi => !IsSending && (_operationState?.CanSendMdi ?? true);

    /// <summary>True when the combined Send/Stop button can either send a new MDI command or stop an active one.</summary>
    public bool CanSendOrStopMdi => CanStop || CanSendMdi;

    [ObservableProperty]
    private bool _isHistoryOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string _lastErrorMessage = string.Empty;

    /// <summary>True when the last MDI command failed or timed out.</summary>
    public bool HasError => !string.IsNullOrEmpty(LastErrorMessage);

    partial void OnMdiTextChanged(string value)
    {
        if (HasError && !IsSending)
            LastErrorMessage = string.Empty;
    }

    /// <summary>Response history from MDI commands.</summary>
    public ObservableCollection<string> ResponseHistory { get; } = new();

    /// <summary>Successfully executed commands, newest first (for the history dropdown).</summary>
    public ObservableCollection<string> CommandHistory { get; } = new();

    /// <summary>True when at least one command has succeeded and can be picked from the dropdown.</summary>
    public bool HasCommandHistory => CommandHistory.Count > 0;

    // ── Command line ────────────────────────────────────

    /// <summary>
    /// The newest command that starts with what is typed — the completion Tab would insert.
    /// Empty while nothing is typed, when nothing matches, and when the text is already a whole
    /// command; a hint that repeats what is in the box would be noise.
    /// </summary>
    public string Suggestion =>
        MdiText.Length == 0
            ? string.Empty
            : _history.FindLast(command => command.Length > MdiText.Length
                && command.StartsWith(MdiText, StringComparison.OrdinalIgnoreCase)) ?? string.Empty;

    /// <summary>True while there is a completion to offer.</summary>
    public bool HasSuggestion => Suggestion.Length > 0;

    /// <summary>↑ — walk back through the commands sent from here.</summary>
    [RelayCommand]
    private void RecallPrevious()
    {
        if (_history.Count == 0)
            return;

        if (_recallIndex == _history.Count)
            _draft = MdiText;   // the first ↑ remembers what was being typed

        _recallIndex = Math.Max(0, _recallIndex - 1);
        MdiText = _history[_recallIndex];
    }

    /// <summary>↓ — walk forward again, and back to the draft past the newest command.</summary>
    [RelayCommand]
    private void RecallNext()
    {
        if (_recallIndex >= _history.Count)
            return;

        _recallIndex++;
        MdiText = _recallIndex == _history.Count ? _draft : _history[_recallIndex];
    }

    /// <summary>Tab — take the completion hint into the box.</summary>
    [RelayCommand]
    private void AcceptSuggestion()
    {
        if (HasSuggestion)
            MdiText = Suggestion;
    }

    /// <summary>Opens or closes the dropdown of successfully executed commands.</summary>
    [RelayCommand]
    private void ToggleHistory()
    {
        IsHistoryOpen = !IsHistoryOpen;
    }

    /// <summary>Fills the MDI box with a command chosen from the history dropdown.</summary>
    [RelayCommand]
    private void SelectHistoryCommand(string? command)
    {
        if (string.IsNullOrEmpty(command))
            return;

        MdiText = GCodeFormatter.Format(command);
        _recallIndex = _history.Count;
        IsHistoryOpen = false;
    }

    /// <summary>
    /// Runs the current MDI text when idle, or stops the running MDI command/motion when active.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSendOrStopMdi))]
    private async Task SendOrStopMDIAsync()
    {
        if (CanStop)
        {
            await StopMDIAsync();
            return;
        }

        await SendMDIAsync(CancellationToken.None);
    }

    /// <summary>
    /// Stops an in-flight MDI command or jog motion only when active (bound to Escape).
    /// </summary>
    [RelayCommand]
    private async Task StopMDIIfActiveAsync()
    {
        if (CanStop)
            await StopMDIAsync();
    }

    /// <summary>
    /// Stops an in-flight MDI command safely: jog moves use jog cancel (0x85);
    /// active motion decelerates via feed hold (!) until fully stopped (Hold:0)
    /// before soft-resetting to Idle so grblHAL never raises ALARM:3.
    /// </summary>
    [RelayCommand]
    private async Task StopMDIAsync()
    {
        if (Interlocked.CompareExchange(ref _stopInProgress, 1, 0) != 0)
            return;

        try
        {
            if (_lastControllerState == ControllerStatus.Jog)
            {
                _sendCts?.Cancel();
                await _controller.JogCancelAsync();
                return;
            }

            if (_lastControllerState == ControllerStatus.Run
                || (_lastControllerState == ControllerStatus.Hold && _lastControllerSubstate != 0))
            {
                var waiter = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                Interlocked.Exchange(ref _decelerationWaiter, waiter);

                try
                {
                    if (_lastControllerState == ControllerStatus.Run)
                        await _controller.FeedHoldAsync();

                    if (!IsStoppedForReset(_lastControllerState, _lastControllerSubstate))
                    {
                        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                        try
                        {
                            await waiter.Task.WaitAsync(timeoutCts.Token);
                        }
                        catch (OperationCanceledException)
                        {
                            // Timed out waiting for Hold:0 — do not force a soft reset while still moving.
                            return;
                        }
                    }
                }
                finally
                {
                    Interlocked.CompareExchange(ref _decelerationWaiter, null, waiter);
                }
            }

            _sendCts?.Cancel();

            if (_lastControllerState == ControllerStatus.Run
                || (_lastControllerState == ControllerStatus.Hold && _lastControllerSubstate != 0))
            {
                // Still moving; leave it in Feed Hold instead of triggering ALARM:3.
                return;
            }

            if (_jobRunner is not null && _jobRunner.State is JobState.Running or JobState.Paused or JobState.AwaitingToolChange)
                await _jobRunner.StopAsync();
            else
                await _controller.SoftResetAsync();
        }
        catch (Exception ex)
        {
            LastErrorMessage = ex.Message;
        }
        finally
        {
            Interlocked.Exchange(ref _stopInProgress, 0);
        }
    }

    /// <summary>
    /// Send the current MDI text to the controller.
    /// Supports single commands (G0, G1, M3, etc.) and multi-line input.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSendMdi))]
    private async Task SendMDIAsync(CancellationToken ct)
    {
        string text = MdiText.Trim();
        if (string.IsNullOrEmpty(text))
            return;

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _sendCts = linkedCts;
        CancellationToken runToken = linkedCts.Token;

        IsSending = true;
        LastErrorMessage = string.Empty;
        bool hadError = false;

        try
        {
            // Split multi-line input
            string[] lines = text.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0)
                .ToArray();

            bool isActiveJob = _jobRunner?.State is JobState.Running or JobState.Paused or JobState.AwaitingToolChange;
            bool hasSystemQuery = lines.Any(l => l.StartsWith('$') || l == "?");
            if (_jobRunner is not null && hasSystemQuery && isActiveJob)
            {
                hadError = true;
                LastErrorMessage = _localization?.GetString("MDI_JobRunning", "A job is running. Stop it before sending MDI commands.")
                                   ?? "A job is running. Stop it before sending MDI commands.";
                return;
            }

            if (_jobRunner is not null && !hasSystemQuery)
            {
                if (_jobRunner.State is JobState.Running or JobState.Paused or JobState.AwaitingToolChange)
                {
                    hadError = true;
                    LastErrorMessage = _localization?.GetString("MDI_JobRunning", "A job is running. Stop it before sending MDI commands.")
                                       ?? "A job is running. Stop it before sending MDI commands.";
                    return;
                }

                await _jobRunner.RunAdHocAsync(lines, runToken);
                foreach (string line in lines)
                {
                    ResponseHistory.Add($"> {line}");
                    if (_jobRunner.State == JobState.Idle)
                        Remember(line);
                }

                if (_jobRunner.State == JobState.Idle)
                {
                    ResponseHistory.Add("ok");
                }
                else if (_jobRunner.State == JobState.Error)
                {
                    hadError = true;
                    LastErrorMessage = _localization?.GetString("MDI_CommandError", "Controller reported an error.")
                                       ?? "Controller reported an error.";
                }
                return;
            }

            foreach (string trimmed in lines)
            {
                string response = await _controller.SendAndWaitAsync(trimmed, runToken);
                ResponseHistory.Add($"> {trimmed}");

                if (!string.IsNullOrEmpty(response))
                    ResponseHistory.Add(response);

                if (string.IsNullOrWhiteSpace(response))
                {
                    hadError = true;
                    LastErrorMessage = _localization?.GetString("MDI_NoResponse", "No response from controller.")
                                       ?? "No response from controller.";
                    break;
                }

                if (IsSuccessResponse(response))
                {
                    Remember(trimmed);
                }
                else
                {
                    hadError = true;
                    LastErrorMessage = FormatProtocolError(response);
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            hadError = true;
            ResponseHistory.Add("MDI cancelled.");
            LastErrorMessage = _localization?.GetString("MDI_Cancelled", "MDI cancelled.")
                               ?? "MDI cancelled.";
        }
        catch (Exception ex)
        {
            hadError = true;
            ResponseHistory.Add($"Error: {ex.Message}");
            LastErrorMessage = ex.Message;
        }
        finally
        {
            if (ReferenceEquals(_sendCts, linkedCts))
                _sendCts = null;
            IsSending = false;
            if (!hadError)
                MdiText = string.Empty;
        }
    }

    /// <summary>
    /// Clear the response history.
    /// </summary>
    [RelayCommand]
    private void ClearHistory()
    {
        ResponseHistory.Clear();
    }

    // ── Internal ────────────────────────────────────────

    /// <summary>
    /// Remembers a successfully executed command for ↑/↓ recall, completion, and the dropdown.
    /// Re-running a command moves it to the most recent slot so the list stays duplicate-free.
    /// </summary>
    private void Remember(string command)
    {
        string formatted = GCodeFormatter.Format(command);

        int existingIndex = _history.IndexOf(formatted);
        if (existingIndex >= 0)
            _history.RemoveAt(existingIndex);

        _history.Add(formatted);

        while (_history.Count > MaxHistory)
            _history.RemoveAt(0);

        int existingDropdownIndex = CommandHistory.IndexOf(formatted);
        if (existingDropdownIndex >= 0)
            CommandHistory.RemoveAt(existingDropdownIndex);

        CommandHistory.Insert(0, formatted);

        while (CommandHistory.Count > MaxHistory)
            CommandHistory.RemoveAt(CommandHistory.Count - 1);

        OnPropertyChanged(nameof(HasCommandHistory));
        _recallIndex = _history.Count;
    }

    private string FormatProtocolError(string response)
    {
        string trimmed = response.Trim();
        if (GrblMessageCatalog.TryDescribeProtocolLine(trimmed, out string key, out string fallback))
        {
            string description = _localization?.GetString(key, fallback) ?? fallback;
            return $"{trimmed} — {description}";
        }

        return trimmed;
    }

    private static bool IsSuccessResponse(string? response)
    {
        if (string.IsNullOrWhiteSpace(response))
            return false;

        string trimmed = response.Trim();
        return !trimmed.StartsWith("error", StringComparison.OrdinalIgnoreCase)
               && !trimmed.StartsWith("ALARM", StringComparison.OrdinalIgnoreCase);
    }
}
