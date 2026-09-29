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
    Task StartAsync(CancellationToken ct = default);
    Task PauseAsync(CancellationToken ct = default);
    Task ResumeAsync(CancellationToken ct = default);
    Task StopAsync(CancellationToken ct = default);

    event EventHandler<JobState>? StateChanged;
    event EventHandler<int>? LineCompleted;
}
