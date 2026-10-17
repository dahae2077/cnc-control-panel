/*
 * LatheThread.cs - part of ioSender Core library
 *
 * A standard metric thread: the size and pitch a turner names instead of measuring.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// One thread of the standard table — the nominal diameter and the pitch it is cut at.
/// </summary>
/// <remarks>
/// The pitch is what the console needs and what nobody remembers for every size: M16 coarse is 2.0,
/// M16×1.5 is fine, and the operator should be able to say either. Threads are all the table holds —
/// the depth of cut and the passes stay the operator's own numbers.
/// </remarks>
public sealed record LatheThread
{
    /// <summary>The thread as it is written and bought — <c>M16×2</c>.</summary>
    public required string Name { get; init; }

    /// <summary>The nominal outside diameter, in millimetres.</summary>
    public required double Diameter { get; init; }

    /// <summary>The pitch, in millimetres.</summary>
    public required double Pitch { get; init; }

    /// <summary>Whether this is the coarse thread for its size — the one a bare "M16" means.</summary>
    public bool IsCoarse { get; init; }
}
