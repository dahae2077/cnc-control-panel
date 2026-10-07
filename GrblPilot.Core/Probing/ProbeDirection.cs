/*
 * ProbeDirection.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Probing;

/// <summary>
/// Which way the probe travels: one of the six axis directions, the same set the jog pad offers.
/// </summary>
/// <remarks>
/// The direction carries both the axis and the sign, because they are never chosen separately — a
/// touch-off on the top of the work is <see cref="ZMinus"/> and nothing else. It is also what the
/// operator's pad labels: the codes it prints are [+X] … [−Z].
/// </remarks>
public enum ProbeDirection
{
    /// <summary>Towards positive X — an edge finder against the left-hand face of the work.</summary>
    XPlus,

    /// <summary>Towards negative X.</summary>
    XMinus,

    /// <summary>Towards positive Y.</summary>
    YPlus,

    /// <summary>Towards negative Y.</summary>
    YMinus,

    /// <summary>Towards positive Z — a tool setter underneath the tool.</summary>
    ZPlus,

    /// <summary>Towards negative Z — touching off the top of the work.</summary>
    ZMinus,
}
