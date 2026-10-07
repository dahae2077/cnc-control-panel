/*
 * ProbeKind.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Probing;

/// <summary>
/// What the probe is looking for: contact, or the loss of it.
/// </summary>
/// <remarks>
/// Two machine actions, and they are not the same button: touching off the top of the work drives the
/// tool <b>into</b> the surface and stops the moment the probe closes (<c>G38.2</c>); releasing a tool
/// setter or backing off a face drives it <b>away</b> and stops the moment the probe opens
/// (<c>G38.4</c>). The direction and the kind are chosen separately because one direction serves both —
/// a <c>-Z</c> move is a touch-off onto the work or a release off the top of a stack.
/// </remarks>
public enum ProbeKind
{
    /// <summary>Travel until the probe signals — <c>G38.2</c>.</summary>
    Toward,

    /// <summary>Travel until the probe stops signalling — <c>G38.4</c>.</summary>
    Away,
}
