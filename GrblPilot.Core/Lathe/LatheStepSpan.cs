/*
 * LatheStepSpan.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// The lines one step of a sequence wrote into a program: where its block starts, and how many lines
/// it takes.
/// </summary>
/// <remarks>
/// A step is one line in the operator's script and a block of lines in the program — a single facing
/// pass is four moves, and a convenience cut (a chamfer, say) more still. This is what ties the two
/// together: selecting the script's line selects the program's lines, and the machine getting to one
/// of the program's lines lights up the script's line.
/// </remarks>
public sealed record LatheStepSpan(int Start, int Count)
{
    /// <summary>Whether the program line (counted from zero) is one of this step's.</summary>
    public bool Contains(int line) => line >= Start && line < Start + Count;

    /// <summary>The last line the step wrote — the same as <see cref="Start"/> when it wrote none.</summary>
    public int Last => Start + Math.Max(0, Count - 1);
}
