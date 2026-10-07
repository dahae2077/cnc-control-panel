/*
 * ProbeOutcome.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Probing;

/// <summary>
/// How a probe ended. Only <see cref="Contact"/> is a success; the rest are the ways a probe tells the
/// operator something about the setup.
/// </summary>
/// <remarks>
/// The two failures the controller reports are worth telling apart, because the fix is different:
/// <see cref="AlreadyTripped"/> means the probe was signalling before the move started (the tool is
/// already touching, or the probe is disconnected/shorted), <see cref="NoContact"/> means it travelled
/// its whole length without ever signalling (the surface is further away than the travel).
/// </remarks>
public enum ProbeOutcome
{
    /// <summary>The probe signalled, and the position in the result is where it stopped.</summary>
    Contact,

    /// <summary>No signal within the travel — the controller raised <c>ALARM:5</c>.</summary>
    NoContact,

    /// <summary>The probe was signalling before the move — the controller raised <c>ALARM:4</c>.</summary>
    AlreadyTripped,

    /// <summary>The controller refused the line (an <c>error:</c> response): not idle, alarm, bad word.</summary>
    Rejected,

    /// <summary>The operator cancelled it, the controller reset, or the answer never came.</summary>
    Aborted,
}
