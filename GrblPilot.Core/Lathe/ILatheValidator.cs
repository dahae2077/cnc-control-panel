/*
 * ILatheValidator.cs - part of ioSender Core library
 *
 * Reads a sequence against the bar and the machine, and says what does not fit.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// Checks a sequence against the material it is cut from and the stroke the controller reports.
/// </summary>
/// <remarks>
/// <para>
/// The console is the operator's own hand-movement written down, and a hand-movement can run into the
/// chuck. This is the check a careful turner makes before pressing start: is the cut inside the bar,
/// does the slide reach that far, and can the spindle be told a ceiling. Nothing here refuses a
/// program — a warning is said, not enforced — because the operator knows their machine's holding and
/// the console does not.
/// </para>
/// <para>
/// Pure: it reads Core's own types and answers, so the same sequence and the same travel always raise
/// the same warnings.
/// </para>
/// </remarks>
public interface ILatheValidator
{
    /// <summary>
    /// The warnings a sequence raises, in step order; empty when nothing is doubtful.
    /// </summary>
    /// <param name="sequence">The steps to check, and the settings they share.</param>
    /// <param name="travel">How far the machine's slides go, or <see cref="LatheTravel.None"/> when unknown.</param>
    IReadOnlyList<LatheWarning> Check(LatheSequence sequence, LatheTravel travel);
}
