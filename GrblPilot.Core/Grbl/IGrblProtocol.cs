/*
 * IGrblProtocol.cs - part of ioSender Core library
 *
 * v0.02 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;

namespace GrblPilot.Core.Grbl;

/// <summary>
/// High-level Grbl protocol abstraction with push events for status, alarms, errors.
/// </summary>
public interface IGrblProtocol
{
    // --- Firmware info ---
    Task<GrblFirmwareInfo?> GetFirmwareInfoAsync(CancellationToken ct = default);

    // --- Settings ---
    Task<IReadOnlyList<GrblSettingDetail>> LoadSettingsAsync(CancellationToken ct = default);
    Task SaveSettingAsync(int index, double value, CancellationToken ct = default);

    // --- Real-time commands (core) ---
    Task SendRealTimeCommandAsync(byte command, CancellationToken ct = default);
    Task SoftResetAsync(CancellationToken ct = default);
    Task FeedHoldAsync(CancellationToken ct = default);
    Task CycleStartAsync(CancellationToken ct = default);
    Task StatusReportAsync(CancellationToken ct = default);
    Task StopAsync(CancellationToken ct = default);

    // --- Real-time commands (extended) ---
    Task JogCancelAsync(CancellationToken ct = default);
    Task SafetyDoorToggleAsync(CancellationToken ct = default);
    Task OptionalStopToggleAsync(CancellationToken ct = default);
    Task SingleBlockToggleAsync(CancellationToken ct = default);
    Task MpgModeToggleAsync(CancellationToken ct = default);
    Task AutoReportingToggleAsync(CancellationToken ct = default);
    Task FanToggleAsync(CancellationToken ct = default);
    Task ProbeConnectedToggleAsync(CancellationToken ct = default);
    Task ToolAckAsync(CancellationToken ct = default);

    // --- Override commands ---
    Task FeedOverrideResetAsync(CancellationToken ct = default);
    Task FeedOverrideCoarsePlusAsync(CancellationToken ct = default);
    Task FeedOverrideCoarseMinusAsync(CancellationToken ct = default);
    Task FeedOverrideFinePlusAsync(CancellationToken ct = default);
    Task FeedOverrideFineMinusAsync(CancellationToken ct = default);
    Task RapidOverrideResetAsync(CancellationToken ct = default);
    Task RapidOverride50Async(CancellationToken ct = default);
    Task RapidOverride25Async(CancellationToken ct = default);
    Task SpindleOverrideResetAsync(CancellationToken ct = default);
    Task SpindleOverrideCoarsePlusAsync(CancellationToken ct = default);
    Task SpindleOverrideCoarseMinusAsync(CancellationToken ct = default);
    Task SpindleOverrideFinePlusAsync(CancellationToken ct = default);
    Task SpindleOverrideFineMinusAsync(CancellationToken ct = default);
    Task SpindleOverrideStopAsync(CancellationToken ct = default);
    Task CoolantFloodToggleAsync(CancellationToken ct = default);
    Task CoolantMistToggleAsync(CancellationToken ct = default);

    // --- System commands ---
    Task HomeAsync(CancellationToken ct = default);
    Task UnlockAsync(CancellationToken ct = default);
    Task CheckModeToggleAsync(CancellationToken ct = default);

    // --- GCode transmission ---
    Task SendLineAsync(string line, CancellationToken ct = default);
    Task<string> SendAndWaitAsync(string command, CancellationToken ct = default);

    /// <summary>
    /// Send a command and collect all response lines until "ok" or idle timeout.
    /// Used for multi-line responses like $$, $ES, $I+.
    /// </summary>
    Task<IReadOnlyList<string>> SendAndCollectAsync(string command, CancellationToken ct = default);

    // --- Push events ---
    /// <summary>Fired when a status report is received (spontaneous or requested).</summary>
    event EventHandler<GrblStateReport>? StatusReportReceived;

    /// <summary>Fired when an ALARM:N is received.</summary>
    event EventHandler<int>? AlarmReceived;

    /// <summary>
    /// Fired when the controller resets: the app asked for one, or the controller announced itself
    /// again — its banner is the only notice an external reset gives (an operator's reset button,
    /// the E-stop, another sender).
    /// </summary>
    /// <remarks>
    /// Whatever program was in flight is gone by the time this arrives: nothing it sent will be
    /// acknowledged any more.
    /// </remarks>
    event EventHandler? ResetReceived;

    /// <summary>Fired when an error:N is received.</summary>
    event EventHandler<int>? ErrorReceived;

    /// <summary>Fired when a [PRB:...] response is received.</summary>
    event EventHandler<string>? ProbeCompleted;

    /// <summary>Fired when a [MSG:...] message is received.</summary>
    event EventHandler<string>? MessageReceived;

    /// <summary>Fired when a [GC:...] parser state is received.</summary>
    event EventHandler<string>? ParserStateReceived;

    /// <summary>Fired for EVERY response line received from Grbl (welcome, ok, etc.).</summary>
    event EventHandler<string>? ResponseReceived;

    /// <summary>Fired for EVERY command sent to Grbl ("&gt; G0 X10" or "[RT:0x87]").</summary>
    event EventHandler<string>? CommandSent;

    /// <summary>
    /// Replace the underlying communication stream (called by ICommunicationService on connect).
    /// Old stream events are unsubscribed; new stream events are subscribed.
    /// </summary>
    void SetStream(ICommunicationStream stream);
}
