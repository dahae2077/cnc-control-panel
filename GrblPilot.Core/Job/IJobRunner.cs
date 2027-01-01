/*
 * IJobRunner.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Job;

public enum JobState
{
    Idle,
    Running,
    Paused,

    /// <summary>
    /// The controller parked on a manual tool change (M6): it withholds the acknowledgement of
    /// that line until the operator confirms the change. <see cref="IJobRunner.ResumeAsync"/>
    /// (cycle start) releases it.
    /// </summary>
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

    /// <summary>
    /// True when the active run is an ad-hoc MDI execution (<see cref="RunAdHocAsync"/>)
    /// rather than a loaded NC program.
    /// </summary>
    bool IsAdHocRun { get; }

    int CurrentLine { get; }

    /// <summary>Number of lines in the loaded program (0 when nothing is loaded).</summary>
    int TotalLines { get; }

    /// <summary>Lines of the loaded program, in file order (empty when nothing is loaded).</summary>
    IReadOnlyList<string> Lines { get; }

    /// <summary>
    /// Where the loaded program came from: the path it was read from, or the name a wizard generated it
    /// under. Null while nothing is loaded.
    /// </summary>
    string? ProgramName { get; }

    Task LoadFileAsync(string path, CancellationToken ct = default);

    /// <summary>
    /// Load a program that was built in memory rather than read from a file — a milling wizard's own
    /// output — under <paramref name="name"/>. It becomes the loaded program like any other: the same
    /// progress, listing and toolpath follow it, and it runs through the same flow control, so a
    /// generated program is reviewed and started exactly the way a file is.
    /// </summary>
    void LoadProgram(IReadOnlyList<string> lines, string name);

    /// <summary>Discard the loaded program and return to <see cref="JobState.Idle"/>.</summary>
    void Unload();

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

    /// <summary>
    /// Run the loaded program from <paramref name="fromLine"/> through <paramref name="toLine"/>
    /// (both 1-based, inclusive) until it completes, errors, or is stopped. Awaits the whole run.
    /// </summary>
    Task StartAsync(int fromLine, int toLine, CancellationToken ct = default);

    /// <summary>
    /// Run ad-hoc GCode lines (such as MDI commands) through the same state machine and
    /// flow control as a job — enabling Pause (!), Resume (~), and Stop (Ctrl+X) — without
    /// modifying or unloading the loaded program.
    /// </summary>
    Task RunAdHocAsync(IReadOnlyList<string> lines, CancellationToken ct = default);
    /// <summary>Feed-hold the running program and stop sending new lines.</summary>
    Task PauseAsync(CancellationToken ct = default);

    /// <summary>
    /// Cycle-start a program that is paused or parked on a manual tool change, and resume sending.
    /// A pending tool change is acknowledged to the controller, which is what releases the line it
    /// is holding back.
    /// </summary>
    Task ResumeAsync(CancellationToken ct = default);

    /// <summary>1-based line numbers where streaming automatically pauses before sending.</summary>
    IReadOnlyCollection<int> Breakpoints { get; }

    /// <summary>Enable or disable a breakpoint at the given 1-based line number.</summary>
    void SetBreakpoint(int line, bool enabled);

    /// <summary>
    /// Reports the 1-based line the machine is currently executing (e.g. from status <c>Ln:</c>
    /// or viewer path progress) so dynamic breakpoints set for already-buffered lines can trigger
    /// a feed hold as the machine reaches them.
    /// </summary>
    void NotifyExecutingLine(int line);

    /// <summary>Abort the program (soft reset) and return to <see cref="JobState.Idle"/>.</summary>
    Task StopAsync(CancellationToken ct = default);

    event EventHandler<JobState>? StateChanged;
    event EventHandler<int>? LineCompleted;

    /// <summary>
    /// Raised after the loaded program changes (load or unload). Consumers that mirror the
    /// file — the progress display and the program listing — refresh from
    /// <see cref="TotalLines"/> / <see cref="Lines"/> instead of reading the file again,
    /// so every path that loads a file (menu, toolbar, drag-and-drop) stays in sync.
    /// </summary>
    event EventHandler? FileChanged;

    /// <summary>
    /// Raised while the controller has gone quiet during a run — with the seconds since its last
    /// word — and once with 0 when it answers again. A slow or dead link has to be visible to the
    /// operator instead of looking like an app that stopped responding.
    /// </summary>
    event EventHandler<int>? ControllerSilence;
}
