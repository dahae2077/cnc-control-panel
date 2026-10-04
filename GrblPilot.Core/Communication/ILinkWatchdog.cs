/*
 * ILinkWatchdog.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Communication;

/// <summary>
/// Watches the link while a program is active. A controller that stops answering — because it was
/// reset, because the cable came out, or because it is simply misbehaving — must never leave the
/// sender waiting forever: the operator has to be told that the link went quiet, and the run has to
/// end by itself instead of looking like a program that is still cutting.
/// </summary>
public interface ILinkWatchdog
{
    /// <summary>
    /// Seconds since the controller last said anything (0 while the link is answering). While a
    /// program is paused this stays 0 — a held controller still reports status, so silence is
    /// never mistaken for a feed hold.
    /// </summary>
    int SilentSeconds { get; }

    /// <summary>
    /// Raised once a second while the link is silent, with the seconds since the last word, and
    /// once with 0 when the controller answers again.
    /// </summary>
    event EventHandler<int>? SilenceChanged;

    /// <summary>Raised once when the link has been silent long enough to give up on the controller.</summary>
    event EventHandler? LinkLost;

    /// <summary>Start watching: a program is running, paused or parked on a tool change.</summary>
    void Start();

    /// <summary>Stop watching: no program is active, so silence means nothing.</summary>
    void Stop();
}
