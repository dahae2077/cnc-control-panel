/*
 * JobViewModel.cs - part of ioSender UI library
 *
 * Job execution ViewModel: load, start, pause, stop.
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

using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ioSender.Core.Job;

namespace ioSender.UI.ViewModels;

/// <summary>
/// Manages GCode job lifecycle: load, start, pause, resume, stop.
/// Wraps <see cref="IJobRunner"/> and exposes UI-bound state.
/// </summary>
public partial class JobViewModel : ObservableObject, IDisposable
{
    private readonly IJobRunner _runner;
    private readonly Stopwatch _elapsed = new();
    private bool _disposed;

    public JobViewModel(IJobRunner runner)
    {
        _runner = runner;

        // Subscribe to runner events
        _runner.StateChanged += OnRunnerStateChanged;
        _runner.LineCompleted += OnLineCompleted;
        _runner.FileChanged += OnRunnerFileChanged;
    }

    // ── Job state ───────────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    [NotifyPropertyChangedFor(nameof(CanPause))]
    [NotifyPropertyChangedFor(nameof(CanResume))]
    [NotifyPropertyChangedFor(nameof(CanStop))]
    [NotifyPropertyChangedFor(nameof(CanLoad))]
    [NotifyPropertyChangedFor(nameof(IsNotRunning))]
    private JobState _state = JobState.Idle;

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
    private string _filePath = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressPercent))]
    [NotifyPropertyChangedFor(nameof(Title))]
    private int _totalLines;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressPercent))]
    [NotifyPropertyChangedFor(nameof(Title))]
    private int _currentLine;

    [ObservableProperty]
    private int _toolIndex;

    // ── Elapsed time ────────────────────────────────────

    [ObservableProperty]
    private TimeSpan _elapsedTime;

    // ── Progress (0.0 – 100.0) ──────────────────────────

    public double ProgressPercent =>
        TotalLines > 0 ? (double)CurrentLine / TotalLines * 100.0 : 0.0;

    /// <summary>Window title fragment showing file name and progress.</summary>
    public string Title =>
        string.IsNullOrEmpty(FileName)
            ? "ioSender"
            : $"{FileName} ({ProgressPercent:F0}%)";

    public bool IsNotRunning => State != JobState.Running;

    // ── GCode display ───────────────────────────────────

    /// <summary>Console output / response log.</summary>
    public ObservableCollection<string> ConsoleOutput { get; } = new();

    public bool CanStart => State == JobState.Idle && !string.IsNullOrEmpty(FilePath);
    public bool CanPause => State == JobState.Running;
    public bool CanResume => State == JobState.Paused;
    public bool CanStop => State is JobState.Running or JobState.Paused;
    public bool CanLoad => State == JobState.Idle;

    // ── Commands ────────────────────────────────────────

    /// <summary>
    /// Load a GCode file into the job runner.
    /// </summary>
    [RelayCommand]
    private async Task LoadFileAsync(string? filePath, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return;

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
    /// Start or resume job execution.
    /// </summary>
    [RelayCommand]
    private async Task StartJobAsync(CancellationToken ct)
    {
        if (State == JobState.Paused)
        {
            await _runner.ResumeAsync(ct);
            _elapsed.Start();
        }
        else
        {
            _elapsed.Restart();
            await _runner.StartAsync(ct);
        }
    }

    /// <summary>
    /// Pause (feed-hold) the running job.
    /// </summary>
    [RelayCommand]
    private async Task PauseJobAsync(CancellationToken ct)
    {
        await _runner.PauseAsync(ct);
        _elapsed.Stop();
        ElapsedTime = _elapsed.Elapsed;
    }

    /// <summary>
    /// Stop the current job entirely.
    /// </summary>
    [RelayCommand]
    private async Task StopJobAsync(CancellationToken ct)
    {
        await _runner.StopAsync(ct);
        _elapsed.Stop();
        ElapsedTime = _elapsed.Elapsed;
    }

    /// <summary>
    /// Unload the current file and reset state. The runner clears the program, which
    /// raises <see cref="IJobRunner.FileChanged"/> so the progress display and the program
    /// listing drop the file together.
    /// </summary>
    [RelayCommand]
    private void UnloadFile()
    {
        FileName = string.Empty;
        FilePath = string.Empty;
        CurrentLine = 0;
        TotalLines = 0;
        ElapsedTime = TimeSpan.Zero;
        _elapsed.Reset();
        _runner.Unload();
    }

    /// <summary>
    /// Rewind the loaded job to its first line without unloading the file.
    /// Stops the runner first when a job is running or paused.
    /// </summary>
    [RelayCommand]
    private async Task ResetAsync(CancellationToken ct)
    {
        // StopAsync always returns the runner to Idle (and rewinds), so a job
        // that already Completed or Failed can be re-run after Reset.
        await _runner.StopAsync(ct);

        CurrentLine = 0;
        ElapsedTime = TimeSpan.Zero;
        _elapsed.Reset();
        OnPropertyChanged(nameof(ProgressPercent));
        OnPropertyChanged(nameof(Title));
    }

    // ── Event handlers ──────────────────────────────────

    /// <summary>
    /// The loaded program changed (load or unload). Taking the line count from the runner
    /// is what makes the progress bar and the "current/total" readout real: nothing used to
    /// set <see cref="TotalLines"/>, so progress stayed at 0% for every job.
    /// </summary>
    private void OnRunnerFileChanged(object? sender, EventArgs e)
    {
        TotalLines = _runner.TotalLines;
        CurrentLine = _runner.CurrentLine;
        _elapsed.Reset();
        ElapsedTime = TimeSpan.Zero;
    }

    private void OnRunnerStateChanged(object? sender, JobState newState)
    {
        State = newState;

        if (newState == JobState.Completed || newState == JobState.Error)
        {
            _elapsed.Stop();
            ElapsedTime = _elapsed.Elapsed;
        }
    }

    private void OnLineCompleted(object? sender, int line)
    {
        CurrentLine = line;
        ElapsedTime = _elapsed.Elapsed;
        OnPropertyChanged(nameof(ProgressPercent));
        OnPropertyChanged(nameof(Title));
    }

    // ── IDisposable ─────────────────────────────────────

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _runner.StateChanged -= OnRunnerStateChanged;
        _runner.LineCompleted -= OnLineCompleted;
        _runner.FileChanged -= OnRunnerFileChanged;
    }
}
