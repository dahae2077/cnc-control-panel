/*
 * ScriptedJobRunner.cs - part of the GrblPilot viewer harness
 *
 * A job runner that streams nothing: the harness tells it when a line is "done", and it raises
 * LineCompleted just like the real runner does. That is the whole point of the harness — the
 * viewer's progress highlight and marker animation are driven here without a controller, a serial
 * port or a GCode streamer in the way.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.IO;
using GrblPilot.Core.Job;

namespace GrblPilot.ViewerHarness;

/// <summary>
/// The scripted controller of the harness. Same shape as the Avalonia harness runner: it keeps the
/// viewer's real contracts (events, state machine) and only replaces what comes off the wire.
/// </summary>
public sealed class ScriptedJobRunner : IJobRunner
{
    private readonly List<string> _lines = new();
    private readonly HashSet<int> _breakpoints = new();

    /// <inheritdoc />
    public JobState State { get; private set; } = JobState.Idle;

    /// <inheritdoc />
    public bool IsAdHocRun => false;

    /// <inheritdoc />
    public int CurrentLine { get; private set; }

    /// <inheritdoc />
    public int TotalLines => _lines.Count;

    /// <inheritdoc />
    public IReadOnlyList<string> Lines => _lines;

    /// <inheritdoc />
    public IReadOnlyCollection<int> Breakpoints => _breakpoints;

    /// <inheritdoc />
    public void SetBreakpoint(int line, bool enabled)
    {
        if (line < 1)
            return;

        if (enabled)
            _breakpoints.Add(line);
        else
            _breakpoints.Remove(line);
    }

    /// <inheritdoc />
    public void NotifyExecutingLine(int line)
    {
    }

    /// <inheritdoc />
    public event EventHandler<JobState>? StateChanged;

    /// <inheritdoc />
    public event EventHandler<int>? LineCompleted;

    /// <inheritdoc />
    public event EventHandler? FileChanged;

    /// <inheritdoc />
    public event EventHandler<int>? ControllerSilence;

    /// <summary>
    /// Make the scripted controller go quiet (0 clears it) so the harness can show what the app does
    /// with a link that stops answering — the status bar warning comes from here.
    /// </summary>
    public void ReportSilence(int seconds) => ControllerSilence?.Invoke(this, seconds);

    /// <summary>Publish a program. Raises <see cref="FileChanged"/> so the viewer rebuilds.</summary>
    public void Publish(IReadOnlyList<string> lines)
    {
        _lines.Clear();
        _lines.AddRange(lines);
        CurrentLine = 0;
        SetState(JobState.Idle);
        FileChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Report <paramref name="count"/> more lines as executed.</summary>
    /// <returns>The line number the controller is now on.</returns>
    public int Advance(int count = 1)
    {
        for (int i = 0; i < count; i++)
        {
            if (CurrentLine >= TotalLines)
            {
                SetState(JobState.Completed);
                break;
            }

            CurrentLine++;
            LineCompleted?.Invoke(this, CurrentLine);
        }

        return CurrentLine;
    }

    /// <summary>Park on a manual tool change, the way a controller running `M6` does.</summary>
    public void AwaitToolChange() => SetState(JobState.AwaitingToolChange);

    /// <inheritdoc />
    public string? ProgramName { get; private set; }

    /// <inheritdoc />
    public Task LoadFileAsync(string path, CancellationToken ct = default)
    {
        ProgramName = path;
        Publish(File.ReadAllLines(path));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void LoadProgram(IReadOnlyList<string> lines, string name)
    {
        ProgramName = name;
        Publish(lines);
    }

    /// <inheritdoc />
    public void Unload()
    {
        ProgramName = null;
        Publish([]);
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken ct = default) => StartAsync(1, ct);

    /// <inheritdoc />
    public Task StartAsync(int fromLine, CancellationToken ct = default) => StartAsync(fromLine, _lines.Count, ct);

    /// <inheritdoc />
    public Task StartAsync(int fromLine, int toLine, CancellationToken ct = default)
    {
        CurrentLine = Math.Max(1, fromLine) - 1;
        SetState(JobState.Running);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task RunAdHocAsync(IReadOnlyList<string> lines, CancellationToken ct = default)
    {
        SetState(JobState.Running);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task PauseAsync(CancellationToken ct = default)
    {
        SetState(JobState.Paused);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ResumeAsync(CancellationToken ct = default)
    {
        SetState(JobState.Running);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken ct = default)
    {
        CurrentLine = 0;
        SetState(JobState.Idle);
        return Task.CompletedTask;
    }

    private void SetState(JobState state)
    {
        if (State == state)
            return;

        State = state;
        StateChanged?.Invoke(this, state);
    }
}
