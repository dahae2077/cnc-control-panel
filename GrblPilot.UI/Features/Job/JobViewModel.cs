/*
 * JobViewModel.cs - part of ioSender UI library
 *
 * Job execution ViewModel: load, start, pause, stop.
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
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Job;

/// <summary>
/// Manages GCode job lifecycle: load, start, pause, resume, stop.
/// Wraps <see cref="IJobRunner"/> and exposes UI-bound state.
/// </summary>
public partial class JobViewModel : ObservableObject, IDisposable
{
    private readonly IJobRunner _runner;
    private readonly IControllerProtocol _controller;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILocalizationService? _localization;
    private readonly IWindowService _windowService;
    private readonly IFileDialogService _fileDialogs;
    private readonly IMessageBoxService? _messageBox;
    private readonly IMachineOperationState? _operationState;
    private readonly ToolChangePromptViewModel _toolChangePrompt;
    private readonly Stopwatch _elapsed = new();
    private bool _disposed;

    public JobViewModel(IJobRunner runner, IControllerProtocol controller, ICommunicationService? commService = null,
                        IUiDispatcher? dispatcher = null,
                        ILocalizationService? localization = null,
                        IWindowService? windowService = null,
                        ToolChangePromptViewModel? toolChangePrompt = null,
                        JobEtaViewModel? eta = null,
                        IFileDialogService? fileDialogs = null,
                        IMessageBoxService? messageBox = null,
                        IMachineOperationState? operationState = null)
    {
        _runner = runner;
        _controller = controller;
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();
        _localization = localization;
        _operationState = operationState;

        // Applied straight away where no UI framework registered a host (unit tests, headless
        // services): the prompt is skipped, and the job bar still says what is happening.
        _windowService = windowService ?? new NullWindowService();
        _fileDialogs = fileDialogs ?? new NullFileDialogService();
        _messageBox = messageBox;
        _toolChangePrompt = toolChangePrompt ?? new ToolChangePromptViewModel(localization);

        // With no estimator registered there is nothing to predict from, and the read-out stays quiet —
        // a headless host must not have to know about program timing to run a job.
        Eta = eta ?? new JobEtaViewModel();

        // Subscribe to runner events
        _runner.StateChanged += OnRunnerStateChanged;
        _runner.LineCompleted += OnLineCompleted;
        _runner.FileChanged += OnRunnerFileChanged;

        // Raised from the link watchdog's timer thread, so it has to be marshalled like any other
        // off-thread report before it touches bound state.
        _runner.ControllerSilence += OnControllerSilence;

        // Cycle start and feed hold only mean something at the controller: with the link down they
        // would be buttons that do nothing, so they follow the link's own state. No service means no
        // link, which is the safe reading for a host that registered none.
        IsControllerConnected = commService?.ActiveStream?.IsOpen == true;

        if (commService is not null)
        {
            commService.Connected += (_, _) => _dispatcher.Post(() => IsControllerConnected = true);
            commService.Disconnected += (_, _) => _dispatcher.Post(() => IsControllerConnected = false);
        }

        if (_operationState is not null)
        {
            _operationState.SetJobState(_runner.State, _runner.IsAdHocRun);
            _operationState.PropertyChanged += OnOperationStateChanged;
        }
    }

    private void OnOperationStateChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IMachineOperationState.CanStartJob)
            or nameof(IMachineOperationState.CanLoadFile)
            or nameof(IMachineOperationState.Current))
        {
            OnPropertyChanged(nameof(CanCycleStart));
            OnPropertyChanged(nameof(CanLoad));
            OnPropertyChanged(nameof(CanSeek));
            StartJobCommand.NotifyCanExecuteChanged();
            LoadFileCommand.NotifyCanExecuteChanged();
            UnloadFileCommand.NotifyCanExecuteChanged();
        }
    }

    // ── Job state ───────────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    [NotifyPropertyChangedFor(nameof(CanCycleStart))]
    [NotifyPropertyChangedFor(nameof(CanResume))]
    [NotifyPropertyChangedFor(nameof(CanStop))]
    [NotifyPropertyChangedFor(nameof(CanLoad))]
    [NotifyPropertyChangedFor(nameof(IsNotRunning))]
    [NotifyPropertyChangedFor(nameof(CanSeek))]
    [NotifyPropertyChangedFor(nameof(IsAwaitingToolChange))]
    [NotifyPropertyChangedFor(nameof(IsRunning))]
    [NotifyPropertyChangedFor(nameof(IsPaused))]
    [NotifyPropertyChangedFor(nameof(CanRewindFromCurrent))]
    [NotifyPropertyChangedFor(nameof(PrimaryActionText))]
    [NotifyCanExecuteChangedFor(nameof(StartJobCommand))]
    private JobState _state = JobState.Idle;

    /// <summary>
    /// True while the controller has stopped answering during a run. Nothing on the UI thread ever
    /// waits on the link, so this is what keeps "the machine went quiet" from looking like "the app
    /// stopped responding".
    /// </summary>
    [ObservableProperty]
    private bool _isControllerSilent;

    /// <summary>Seconds since the controller last said anything (0 while it is answering).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ControllerSilenceText))]
    private int _controllerSilentSeconds;

    /// <summary>Localised "no response from controller (N s)" line, shown by the status bar.</summary>
    public string ControllerSilenceText =>
        string.Format(_localization?.GetString("Job_ControllerSilentFormat",
            "No response from controller ({0}s)") ?? "No response from controller ({0}s)",
            ControllerSilentSeconds);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    private string _fileName = string.Empty;

    /// <summary>
    /// Path of the loaded program. Loading sets this while the runner stays in
    /// <c>Idle</c>, so <see cref="CanStart"/> has to be notified from here as well —
    /// otherwise the cycle-start button stays disabled after a file is loaded.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    [NotifyPropertyChangedFor(nameof(CanCycleStart))]
    [NotifyCanExecuteChangedFor(nameof(StartJobCommand))]
    private string _filePath = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressPercent))]
    [NotifyPropertyChangedFor(nameof(Title))]
    [NotifyPropertyChangedFor(nameof(LineProgressBadge))]
    [NotifyPropertyChangedFor(nameof(CanSeek))]
    [NotifyPropertyChangedFor(nameof(SliderMaximum))]
    private int _totalLines;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressPercent))]
    [NotifyPropertyChangedFor(nameof(Title))]
    [NotifyPropertyChangedFor(nameof(LineProgressBadge))]
    [NotifyPropertyChangedFor(nameof(CanRewindFromCurrent))]
    [NotifyPropertyChangedFor(nameof(SeekLine))]
    private int _currentLine;

    public string LineProgressBadge => TotalLines > 0 ? $"{CurrentLine} / {TotalLines}" : "0 / 0";

    public bool IsRunning => State == JobState.Running;
    public bool IsPaused => State == JobState.Paused;
    public bool CanSeek => IsNotRunning && TotalLines > 0 && (_operationState?.CanLoadFile ?? true);
    public double SliderMaximum => TotalLines > 0 ? TotalLines : 1;
    public bool CanRewindFromCurrent =>
        State is JobState.Idle or JobState.Paused or JobState.Completed or JobState.Error && CurrentLine > 1;

    /// <summary>
    /// Raised when the operator seeks via the progress slider or rewinds, asking the NC viewer
    /// to select and scroll to the given 1-based line number.
    /// </summary>
    public event EventHandler<int>? SeekRequested;

    /// <summary>
    /// Slider position bound to the job progress control. Interactive only when <see cref="CanSeek"/> is true.
    /// </summary>
    public double SeekLine
    {
        get => CurrentLine;
        set => SeekToLine((int)Math.Round(value));
    }

    /// <summary>
    /// Move the start position to <paramref name="line"/> (0..TotalLines) from the progress slider
    /// and notify listeners (the NC code view) to follow.
    /// </summary>
    public void SeekToLine(int line)
    {
        if (!CanSeek)
            return;

        int clamped = Math.Clamp(line, 0, TotalLines);
        if (clamped == CurrentLine)
            return;

        CurrentLine = clamped;
        SeekRequested?.Invoke(this, clamped == 0 ? 1 : clamped);
    }

    /// <summary>
    /// Update the slider position to match the line selected in the NC code view while the job is
    /// not running, without raising <see cref="SeekRequested"/> back.
    /// </summary>
    public void SyncLineFromEditor(int line)
    {
        if (!IsNotRunning || TotalLines <= 0)
            return;

        int clamped = Math.Clamp(line, 0, TotalLines);
        if (clamped == CurrentLine)
            return;

        CurrentLine = clamped;
    }

    /// <summary>Forwards the active executing line to the job runner for dynamic breakpoints.</summary>
    public void NotifyExecutingLine(int line) => _runner.NotifyExecutingLine(line);

    public string PrimaryActionText => State switch
    {
        JobState.Running => "⏸ 일시정지",
        JobState.Paused => "▶ 재개",
        JobState.AwaitingToolChange => "▶ 공구 교체 확인",
        _ => "▶ 시작",
    };

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ToggleStartPauseResumeAsync()
    {
        if (State == JobState.Running)
            return PauseJobCommand.ExecuteAsync(null);
        return StartJobCommand.ExecuteAsync(null);
    }

    [ObservableProperty]
    private int _toolIndex;

    // ── Elapsed and estimated time ──────────────────────

    [ObservableProperty]
    private TimeSpan _elapsedTime;

    /// <summary>
    /// The program's run time as the operator reads it — the estimate for the whole loaded program and how
    /// much of it is left. Kept apart from this view model because the estimating and the predicting are a
    /// subject of their own (see <see cref="JobEtaViewModel"/>).
    /// </summary>
    public JobEtaViewModel Eta { get; }

    // ── Progress (0.0 – 100.0) ──────────────────────────

    public double ProgressPercent =>
        TotalLines > 0 ? (double)CurrentLine / TotalLines * 100.0 : 0.0;

    /// <summary>Window title fragment showing file name and progress.</summary>
    public string Title =>
        string.IsNullOrEmpty(FileName)
            ? "GrblPilot"
            : $"{FileName} ({ProgressPercent:F0}%)";

    /// <summary>
    /// A job is in flight — running, feed-held, or parked on a manual tool change. The file menu
    /// keys off this, so a program cannot be swapped in while the controller is mid-job.
    /// </summary>
    private bool IsJobInFlight =>
        State is JobState.Running or JobState.Paused or JobState.AwaitingToolChange;

    public bool IsNotRunning => !IsJobInFlight;

    /// <summary>
    /// The controller is holding the program at a manual tool change (M6). The job bar prompts the
    /// operator, and cycle start (see <see cref="CanStart"/>) acknowledges the change.
    /// </summary>
    public bool IsAwaitingToolChange => State == JobState.AwaitingToolChange;

    // ── GCode display ───────────────────────────────────

    /// <summary>Console output / response log.</summary>
    public ObservableCollection<string> ConsoleOutput { get; } = new();

    /// <summary>
    /// Cycle start is available at the start of a job and while a manual tool change is pending —
    /// pressing it there is what tells the controller that the tool has been changed.
    /// </summary>
    public bool CanStart =>
        (State is JobState.Idle or JobState.AwaitingToolChange or JobState.Completed or JobState.Error)
        && !string.IsNullOrEmpty(FilePath);

    public bool CanResume => State == JobState.Paused;
    public bool CanStop => State is JobState.Running or JobState.Paused or JobState.AwaitingToolChange;
    public bool CanLoad =>
        (State is JobState.Idle or JobState.Completed or JobState.Error)
        && (_operationState?.CanLoadFile ?? true);

    /// <summary>
    /// The link is open, so a realtime command can reach the controller. Maintained from
    /// <see cref="ICommunicationService"/>'s Connected/Disconnected events.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCycleStart))]
    [NotifyPropertyChangedFor(nameof(CanFeedHold))]
    [NotifyCanExecuteChangedFor(nameof(StartJobCommand))]
    private bool _isControllerConnected;

    /// <summary>
    /// Feed hold goes to the controller, so the button follows the link: with it down the
    /// press would be silently dropped.
    /// </summary>
    public bool CanFeedHold => IsControllerConnected;

    /// <summary>
    /// The main cycle-start control: it starts the loaded program, resumes one the controller is
    /// holding (an operator's feed hold, the safety door, a pending manual tool change), and — with
    /// nothing loaded here — tells the controller to carry on from a hold this app did not raise.
    /// </summary>
    /// <remarks>
    /// Gating it on <see cref="CanStart"/> alone left it <b>disabled</b> while the job was held, so
    /// the operator could not resume from the main control at all — the program stood still, every
    /// cycle button looked dead, and the only way out was to unload the job. Gating it on the job
    /// alone left a controller-side hold (safety door, a physical hold switch, a run another sender
    /// started) with no way out; that case used to be covered by a second, duplicate pair of buttons
    /// in the MDI panel, which is why those are gone. The command itself always handled the resume
    /// (<c>StartJobAsync</c>); only the gate was wrong. With the link down there is nothing to start
    /// or resume, so the link is the last part of the gate.
    /// </remarks>
    public bool CanCycleStart =>
        IsControllerConnected
        && State != JobState.Running
        && (_operationState?.CanStartJob ?? true);

    // ── Commands ────────────────────────────────────────

    /// <summary>
    /// Load a GCode file into the job runner.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanLoad))]
    private async Task LoadFileAsync(string? filePath, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            filePath = _fileDialogs.OpenFile(
                _localization?.GetString("Job_OpenFileTitle", "Open G-code file") ?? "Open G-code file",
                _localization?.GetString("Job_OpenFileFilter",
                    "G-code files (*.nc;*.gcode;*.ngc;*.tap;*.txt)|*.nc;*.gcode;*.ngc;*.tap;*.txt|All files (*.*)|*.*")
                ?? "G-code files (*.nc;*.gcode;*.ngc;*.tap;*.txt)|*.nc;*.gcode;*.ngc;*.tap;*.txt|All files (*.*)|*.*");

            if (string.IsNullOrWhiteSpace(filePath))
                return;
        }

        FilePath = filePath;
        FileName = System.IO.Path.GetFileName(filePath);

        try
        {
            await _runner.LoadFileAsync(filePath, ct);
        }
        catch (Exception)
        {
            FileName = string.Empty;
            FilePath = string.Empty;
            throw;
        }
    }

    /// <summary>
    /// Start the loaded program, cycle-start one that is paused / waiting for a tool change, or —
    /// with nothing loaded — cycle-start the controller itself (a hold this app did not raise).
    /// <para>
    /// Concurrent executions are allowed because this command awaits the whole run: an
    /// <see cref="AsyncRelayCommand"/> that waits disables itself while it executes, so the
    /// button went grey exactly when a manual tool change had to be acknowledged with it.
    /// </para>
    /// <para>
    /// The command carries the gate (<see cref="CanCycleStart"/>) and the button binds only to the
    /// command. A button with <b>both</b> a command and an <c>IsEnabled</c> binding was measured dead
    /// after a controller reset: the gate's value and <c>CanExecute</c> were both true while the button
    /// still measured disabled, and removing either one alone did not fix it — one gate per control is
    /// what the framework can keep straight.
    /// </para>
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCycleStart), AllowConcurrentExecutions = true)]
    private async Task StartJobAsync()
    {
        // No per-invocation token: a cancelable async command cancels its previous execution when
        // it is invoked again, and this one awaits the whole run — that turned the second cycle
        // start (the one that acknowledges a tool change) into an abort of the job it was meant to
        // resume. The run's lifetime belongs to the runner, which StopAsync ends.
        if (State is JobState.Paused or JobState.AwaitingToolChange)
        {
            await _runner.ResumeAsync(CancellationToken.None);
            _elapsed.Start();
        }
        else if (CanStart)
        {
            int startLine = CurrentLine > 1 && CurrentLine <= TotalLines ? CurrentLine : 1;
            if (startLine > 1 && _messageBox is not null)
            {
                bool confirmed = await _messageBox.ConfirmAsync(
                    "여기서부터 실행",
                    $"{startLine}번 라인부터 작업을 실행하시겠습니까?");
                if (!confirmed)
                    return;
            }

            _elapsed.Restart();

            // The program runs from its chosen line, so the previous run's measured rate is not this run's.
            Eta.Restart();

            if (startLine > 1)
                await _runner.StartAsync(startLine, CancellationToken.None);
            else
                await _runner.StartAsync(CancellationToken.None);
        }
        else
        {
            // Nothing loaded here, so there is no run of ours to start: the controller is holding a
            // run of its own (the door, a physical hold switch, another sender), and cycle start is
            // the only way to release it.
            await _controller.CycleStartAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// Feed hold: hold where we are. It pauses the streaming job when this app is the one running
    /// it, and otherwise holds the controller directly — a jog, or a run another sender started.
    /// </summary>
    [RelayCommand]
    private async Task PauseJobAsync()
    {
        if (State != JobState.Running)
        {
            await _controller.FeedHoldAsync(CancellationToken.None);
            return;
        }

        await _runner.PauseAsync(CancellationToken.None);
        _elapsed.Stop();
        ElapsedTime = _elapsed.Elapsed;
    }

    /// <summary>
    /// Stop the current job entirely. Not cancelable: it waits for the run to unwind, and
    /// cancelling it half way would leave the job state behind.
    /// </summary>
    [RelayCommand]
    private async Task StopJobAsync()
    {
        await _runner.StopAsync(CancellationToken.None);
        _elapsed.Stop();
        ElapsedTime = _elapsed.Elapsed;
    }

    /// <summary>
    /// Unload the current file and reset state. The runner clears the program, which
    /// raises <see cref="IJobRunner.FileChanged"/> so the progress display and the program
    /// listing drop the file together.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanLoad))]
    private void UnloadFile()
    {
        FileName = string.Empty;
        FilePath = string.Empty;
        CurrentLine = 0;
        TotalLines = 0;
        ElapsedTime = TimeSpan.Zero;
        _elapsed.Reset();

        // Cleared here and not only through the runner's FileChanged: a runner that reports nothing (a
        // stand-in in a test, a headless host) must not leave the previous program's prediction on screen.
        Eta.Clear();

        _runner.Unload();
    }

    /// <summary>
    /// Rewind the loaded job to its first line without unloading the file.
    /// Stops the runner first when a job is running or paused.
    /// </summary>
    [RelayCommand]
    private async Task ResetAsync()
    {
        // StopAsync always returns the runner to Idle (and rewinds), so a job
        // that already Completed or Failed can be re-run after Reset.
        await _runner.StopAsync(CancellationToken.None);

        CurrentLine = 0;
        ElapsedTime = TimeSpan.Zero;
        _elapsed.Reset();
        OnPropertyChanged(nameof(ProgressPercent));
        OnPropertyChanged(nameof(Title));
        if (TotalLines > 0)
            SeekRequested?.Invoke(this, 1);
    }

    // ── Event handlers ──────────────────────────────────

    /// <summary>
    /// The loaded program changed (load or unload). Taking the line count from the runner
    /// is what makes the progress bar and the "current/total" readout real: nothing used to
    /// set <see cref="TotalLines"/>, so progress stayed at 0% for every job.
    /// </summary>
    /// <remarks>
    /// Marshalled like the silence handler below: the runner reports from its own thread, and these
    /// properties drive bindings <b>and</b> the cycle-start command's gate. Setting them off the UI
    /// thread left that button disabled after a controller reset — the command notification went out
    /// from a thread that did not own the button, the write was rejected, and the button kept the
    /// stale state (measured; the harness caught the cross-thread write it had been swallowing).
    /// </remarks>
    private void OnRunnerFileChanged(object? sender, EventArgs e) =>
        _dispatcher.Post(() =>
        {
            TotalLines = _runner.TotalLines;
            CurrentLine = _runner.CurrentLine;

            // Where the program came from, whoever loaded it: the file menu, a drag-and-drop, or a
            // wizard that generated it. Reading it back from the runner is what keeps the job bar's name
            // — and the cycle-start gate that keys off it — in step with the program that is really
            // loaded, instead of only with the last file this view model was handed.
            if (_runner.ProgramName is { Length: > 0 } program)
            {
                FilePath = program;
                FileName = System.IO.Path.GetFileName(program);
            }
            else
            {
                FilePath = string.Empty;
                FileName = string.Empty;
            }

            _elapsed.Reset();
            ElapsedTime = TimeSpan.Zero;

            // Every path that loads a program comes through here (the file menu, drag-and-drop, a wizard
            // handing over its own output), so this is the one place the run time is estimated from.
            Eta.Begin(_runner.Lines);
        });

    private void OnRunnerStateChanged(object? sender, JobState newState) =>
        _dispatcher.Post(() =>
        {
            // A park that starts here is what needs an answer from the operator; a state report that
            // repeats it (every report while the change is pending) must not raise a second dialog.
            bool parked = newState == JobState.AwaitingToolChange && State != newState;

            State = newState;
            _operationState?.SetJobState(newState, _runner.IsAdHocRun);

            // The prediction only means something while the job is in flight; the read-out follows the
            // state rather than being left on screen after a stop or a finish.
            Eta.IsActive = IsJobInFlight;

            if (newState == JobState.Completed || newState == JobState.Error)
            {
                _elapsed.Stop();
                ElapsedTime = _elapsed.Elapsed;
            }

            if (parked)
                AskForTheToolChange();
        });

    /// <summary>
    /// Ask the operator for the tool change the controller is holding the program for.
    /// </summary>
    /// <remarks>
    /// Modal on purpose: the machine is standing still until someone acts, and a status line was easy
    /// to miss. Both of the dialog's answers go through this view model's own commands, so the
    /// acknowledgement the controller waits for (and the abort) have one path each.
    /// </remarks>
    private void AskForTheToolChange()
    {
        _toolChangePrompt.ToolNumber = ToolNumberForTheHeldLine();
        _toolChangePrompt.ContinueRequested = () => StartJobCommand.Execute(null);
        _toolChangePrompt.AbortRequested = () => StopJobCommand.Execute(null);

        // A modal show blocks here until it is answered - WPF's nested loop keeps the UI and the
        // status reports running meanwhile - and there is nothing to do with the result afterwards.
        _ = _windowService.ShowDialogAsync(_toolChangePrompt);
    }

    /// <summary>Tool the block the controller is holding asks for; 0 when it names none.</summary>
    private int ToolNumberForTheHeldLine()
    {
        IReadOnlyList<string> lines = _runner.Lines;

        // The runner is waiting for this line's acknowledgement, and CurrentLine is how many lines it
        // has taken so far - which is this one's index.
        int index = CurrentLine;

        return index >= 0 && index < lines.Count ? GCodeUtils.ToolNumber(lines[index]) : 0;
    }

    /// <summary>
    /// Progress moved, so the prediction moves with it. Hung off the line count rather than off the
    /// runner's event so the read-out is derived from bound state: the elapsed time is assigned before
    /// the count (<see cref="OnLineCompleted"/>), which makes one observation per line enough.
    /// </summary>
    partial void OnCurrentLineChanged(int value)
    {
        if (Eta.IsActive)
            Eta.Update(ElapsedTime, value);
        else
            Eta.SetPreviewLine(value);
    }

    private void OnLineCompleted(object? sender, int line) =>
        _dispatcher.Post(() =>
        {
            // Elapsed before the count: the read-out reads both, and only the count asks it to.
            ElapsedTime = _elapsed.Elapsed;
            CurrentLine = line;
            OnPropertyChanged(nameof(ProgressPercent));
            OnPropertyChanged(nameof(Title));
        });

    /// <summary>
    /// The link watchdog reports silence from its own timer thread, so the bound state is set
    /// through the dispatcher. Zero means the controller answered again and the warning goes away.
    /// </summary>
    private void OnControllerSilence(object? sender, int seconds) =>
        _dispatcher.Post(() =>
        {
            ControllerSilentSeconds = seconds;
            IsControllerSilent = seconds > 0;
        });

    // ── IDisposable ─────────────────────────────────────

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _runner.StateChanged -= OnRunnerStateChanged;
        _runner.LineCompleted -= OnLineCompleted;
        _runner.FileChanged -= OnRunnerFileChanged;
        _runner.ControllerSilence -= OnControllerSilence;
        if (_operationState is not null)
            _operationState.PropertyChanged -= OnOperationStateChanged;
    }
}
