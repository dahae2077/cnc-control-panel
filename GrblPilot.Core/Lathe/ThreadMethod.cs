/*
 * ThreadMethod.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// How the lathe wizard writes a threading program.
/// </summary>
/// <remarks>
/// Threading is the one lathe operation that cannot be done without the controller's help: the feed
/// has to be locked to the spindle, or the tool cuts a new groove on every pass. Both choices here
/// hand that job to the controller — <c>G76</c> asks it to work the passes out from one block, and
/// <c>G33</c> is one synchronised pass per block with the passes worked out here. Which one a
/// controller accepts depends on its build (a plain Grbl has neither), so the operator picks.
/// </remarks>
public enum ThreadMethod
{
    /// <summary>
    /// One <c>G76</c> block: the controller is given the pitch, the end of the thread, the first cut
    /// and the full depth, and it works out the rest. The fewest lines, and the infeed schedule is
    /// the controller's own.
    /// </summary>
    CannedCycle,

    /// <summary>
    /// One <c>G33</c> synchronised pass per block, from the first cut to the full depth. More lines,
    /// but the schedule is the one shown in the preview and it needs no canned-cycle support.
    /// </summary>
    RepeatedPasses,
}
