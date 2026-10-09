/*
 * MacroRunner.cs - part of ioSender Core library
 *
 * A macro's lines, sent down the app's one streaming path.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Job;

namespace GrblPilot.Core.Macros;

/// <summary>
/// Runs a macro through <see cref="GCodeStreamer"/> — the same stop-and-wait sender a job uses.
/// </summary>
/// <remarks>
/// Going through the streamer's gate is what makes a macro pressed while a job is streaming safe on
/// the wire: the macro's line is written between two of the job's lines and its acknowledgement is
/// the one that follows it, instead of the two conversations counting each other's answers. The
/// machine may still do the wrong thing if the operator asks it to (a home mid-cut is a home
/// mid-cut) — that decision belongs to the panel, which asks before it sends.
/// </remarks>
public sealed class MacroRunner : IMacroRunner
{
    private readonly GCodeStreamer _streamer;

    public MacroRunner(GCodeStreamer streamer) => _streamer = streamer;

    /// <inheritdoc />
    public async Task<MacroRunOutcome> RunAsync(string code, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(code))
            return MacroRunOutcome.Completed;

        // Listening for acknowledgements is the streamer's own attach: a job that is streaming is
        // already attached, and the count keeps either of them from stopping the other's listening.
        _streamer.Attach();

        try
        {
            foreach (string line in Split(code))
            {
                ct.ThrowIfCancellationRequested();

                GCodeStreamer.LineAck ack = await _streamer
                    .SendAndAwaitAckAsync(line, ct)
                    .ConfigureAwait(false);

                if (ack == GCodeStreamer.LineAck.Rejected)
                    return MacroRunOutcome.Rejected;

                if (ack == GCodeStreamer.LineAck.TimedOut)
                    return MacroRunOutcome.TimedOut;
            }

            return MacroRunOutcome.Completed;
        }
        finally
        {
            _streamer.Detach();
        }
    }

    /// <summary>
    /// The macro's lines, without the blanks: what a text box holding a multi-line body produces, on
    /// whatever line endings the operator's clipboard used.
    /// </summary>
    private static IEnumerable<string> Split(string code) =>
        code.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
