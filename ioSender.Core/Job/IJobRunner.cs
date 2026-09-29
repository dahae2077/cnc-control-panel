/*
 * IJobRunner.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

namespace ioSender.Core.Job;

public enum JobState
{
    Idle,
    Running,
    Paused,
    AwaitingToolChange,
    Completed,
    Error
}

/// <summary>
/// Job execution state machine.
/// </summary>
public interface IJobRunner
{
    JobState State { get; }
    int CurrentLine { get; }

    Task LoadFileAsync(string path, CancellationToken ct = default);

    /// <summary>
    /// Run the loaded program from its first line until it completes, errors,
    /// or is stopped. Awaits the whole run.
    /// </summary>
    Task StartAsync(CancellationToken ct = default);

    /// <summary>
    /// Run the loaded program starting at <paramref name="fromLine"/> (1-based)
    /// until it completes, errors, or is stopped. Awaits the whole run.
    /// </summary>
    Task StartAsync(int fromLine, CancellationToken ct = default);
    /// <summary>Feed-hold the running program and stop sending new lines.</summary>
    Task PauseAsync(CancellationToken ct = default);

    /// <summary>Cycle-start a paused program and resume sending.</summary>
    Task ResumeAsync(CancellationToken ct = default);

    /// <summary>Abort the program (soft reset) and return to <see cref="JobState.Idle"/>.</summary>
    Task StopAsync(CancellationToken ct = default);

    event EventHandler<JobState>? StateChanged;
    event EventHandler<int>? LineCompleted;
}
