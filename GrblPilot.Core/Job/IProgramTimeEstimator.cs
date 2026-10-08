/*
 * IProgramTimeEstimator.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Job;

/// <summary>
/// Reads a loaded program and says how long it should take, line by line.
/// </summary>
/// <remarks>
/// Estimating walks the whole program — parse every line, then emulate the moves — so a caller with a
/// window in front of it runs this off its own thread. The result is a weight per line, not a promise:
/// see <see cref="JobTimeEstimate"/> for what it does and does not include.
/// </remarks>
public interface IProgramTimeEstimator
{
    /// <summary>Estimate the run time of <paramref name="lines"/> (a program's lines, in file order).</summary>
    JobTimeEstimate Estimate(IReadOnlyList<string> lines);
}
