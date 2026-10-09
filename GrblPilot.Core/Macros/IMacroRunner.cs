/*
 * IMacroRunner.cs - part of ioSender Core library
 *
 * Runs a macro's GCode as an operator command, not as a program.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Macros;

/// <summary>How a macro's lines fared on the link.</summary>
public enum MacroRunOutcome
{
    /// <summary>Every line went out and was acknowledged.</summary>
    Completed,

    /// <summary>The controller refused a line (an error or an alarm). The rest is not sent.</summary>
    Rejected,

    /// <summary>A line was not acknowledged in time. The rest is not sent.</summary>
    TimedOut
}

/// <summary>
/// Sends the GCode a macro holds.
/// </summary>
/// <remarks>
/// <para>
/// A macro is a command the operator presses, not a program they run: it does not become the loaded
/// program and it has no progress or viewer of its own. What it must have is the sender's flow
/// control — a macro line and a job's line can never be outstanding together, or one line's
/// acknowledgement would be counted as the other's (see <see cref="Job.GCodeStreamer"/>).
/// </para>
/// <para>
/// A macro body of several lines is sent a line at a time: the controller refuses what comes after a
/// line it rejected, so running on after one would send the rest of a macro whose beginning did not
/// happen.
/// </para>
/// </remarks>
public interface IMacroRunner
{
    /// <summary>
    /// Send <paramref name="code"/>, one line at a time, waiting for each line's acknowledgement.
    /// Blank lines are skipped (nothing could acknowledge one).
    /// </summary>
    /// <param name="code">The macro's GCode, as the operator typed it (any line endings).</param>
    /// <param name="ct">Cancels the run.</param>
    /// <exception cref="OperationCanceledException">The run was cancelled.</exception>
    Task<MacroRunOutcome> RunAsync(string code, CancellationToken ct = default);
}
