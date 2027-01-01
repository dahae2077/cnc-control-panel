/*
 * IControllerProtocol.cs - part of ioSender Core library
 *
 * The protocol-neutral contract between the app and a controller. Grbl/grblHAL is one
 * implementation (GrblProtocol); a custom controller is another.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.Protocol;

/// <summary>
/// High-level controller protocol: the commands the app sends and the push events it reacts to.
/// </summary>
/// <remarks>
/// <para>
/// The surface here is deliberately semantic, not a set of wire frames: a caller asks for a jog, a
/// work zero or a feed-override step, and the implementation decides what that is on its own wire
/// (Grbl's <c>$J=</c> line, its real-time bytes, …). Nothing in this contract names Grbl.
/// </para>
/// <para>
/// Push events carry the neutral <see cref="ControllerState"/>; the <c>RESPONSE</c> stream is raw
/// text for a trace, and the flow-control questions a sender asks (is this line an acknowledgement,
/// is this one a status request) are answered by the protocol rather than by matching strings.
/// </para>
/// </remarks>
public interface IControllerProtocol : IControllerSettings
{
    // --- Job control ---

    /// <summary>Stop the machine where it stands and hold the acknowledgements.</summary>
    Task FeedHoldAsync(CancellationToken ct = default);

    /// <summary>Resume from a feed hold (or release a parked tool change's cycle).</summary>
    Task CycleStartAsync(CancellationToken ct = default);

    /// <summary>Acknowledge a manual tool change so the controller can continue.</summary>
    Task ToolAckAsync(CancellationToken ct = default);

    /// <summary>Reset the controller. Whatever program was in flight is gone.</summary>
    Task SoftResetAsync(CancellationToken ct = default);

    /// <summary>Ask for a status report now.</summary>
    Task StatusReportAsync(CancellationToken ct = default);

    // --- System ---

    Task HomeAsync(CancellationToken ct = default);
    Task UnlockAsync(CancellationToken ct = default);

    /// <summary>Toggle dry-run (check) mode: the controller validates a program without moving.</summary>
    Task ToggleCheckModeAsync(CancellationToken ct = default);

    // --- Motion ---

    /// <summary>Run a jog move.</summary>
    Task JogAsync(JogCommand command, CancellationToken ct = default);

    /// <summary>Cancel a jog in progress (and abort a probe, which is a jog).</summary>
    Task JogCancelAsync(CancellationToken ct = default);

    /// <summary>Zero the given axes at the machine's current position (the active work system).</summary>
    Task SetWorkZeroAsync(AxisFlags axes, CancellationToken ct = default);

    // --- Spindle / coolant ---

    /// <summary>Set the spindle speed. Modal — it neither starts nor stops the spindle.</summary>
    Task SetSpindleSpeedAsync(double rpm, CancellationToken ct = default);

    /// <summary>Start or stop the spindle in the given direction.</summary>
    Task SetSpindleAsync(SpindleDirection direction, CancellationToken ct = default);

    /// <summary>Toggle one coolant (the controller decides how a toggle is expressed).</summary>
    Task ToggleCoolantAsync(CoolantKind kind, CancellationToken ct = default);

    // --- Overrides ---

    /// <summary>
    /// Move the feed override by <paramref name="deltaPercent"/>. The protocol knows its own step
    /// sizes (Grbl has 10% coarse and 1% fine steps), so a caller states a difference, not a frame.
    /// </summary>
    Task StepFeedOverrideAsync(int deltaPercent, CancellationToken ct = default);

    /// <inheritdoc cref="StepFeedOverrideAsync" />
    Task StepSpindleOverrideAsync(int deltaPercent, CancellationToken ct = default);

    /// <summary>
    /// Send the feed override back to 100% in one frame (Grbl's <c>0x90</c>). Walking it back with
    /// negative steps is wrong whenever the current value is not known or not a multiple of 10.
    /// </summary>
    Task ResetFeedOverrideAsync(CancellationToken ct = default);

    /// <summary>Send the spindle override back to 100% in one frame (Grbl's <c>0x99</c>).</summary>
    Task ResetSpindleOverrideAsync(CancellationToken ct = default);

    /// <summary>Set the rapid override to a percentage the controller supports.</summary>
    Task SetRapidOverrideAsync(int percent, CancellationToken ct = default);

    // --- Work offsets ---

    /// <summary>
    /// Read every work-offset system the controller holds, keyed by its code ("G54", "G92", …).
    /// </summary>
    Task<IReadOnlyDictionary<string, Point6D>> LoadWorkOffsetsAsync(CancellationToken ct = default);

    /// <summary>Write one work-offset system.</summary>
    Task SaveWorkOffsetAsync(string system, Point6D offset, CancellationToken ct = default);

    // --- Tool table ---

    /// <summary>
    /// Read the tool table the controller keeps (<c>$#</c>), so the panel can show what the machine
    /// holds rather than only what has been written to it.
    /// </summary>
    Task<IReadOnlyList<ControllerToolEntry>> LoadToolTableAsync(CancellationToken ct = default);

    /// <summary>
    /// Write one tool's length offset into the controller's tool table, where a program's
    /// <c>G43 H…</c> finds it. The table is the controller's to keep: written once, it outlives the
    /// reset a run begins with.
    /// </summary>
    /// <param name="toolNumber">Tool the program names with its H word; 0 writes nothing.</param>
    /// <param name="length">Length offset in millimetres, the unit the rest of the app works in.</param>
    Task SetToolLengthAsync(int toolNumber, double length, CancellationToken ct = default);

    /// <summary>
    /// Apply the length the tool table holds for a tool, or cancel the offset that is in force when
    /// <paramref name="toolNumber"/> is 0. Either way the tool does not move.
    /// </summary>
    Task ApplyToolLengthAsync(int toolNumber, CancellationToken ct = default);

    // --- GCode transmission ---

    /// <summary>Send one GCode line (fire and forget).</summary>
    Task SendLineAsync(string line, CancellationToken ct = default);

    /// <summary>Send a command and return its answer line.</summary>
    Task<string> SendAndWaitAsync(string command, CancellationToken ct = default);

    /// <summary>
    /// Send a command and collect all response lines until the bus goes idle — for multi-line
    /// answers a controller only knows how to give as a burst.
    /// </summary>
    Task<IReadOnlyList<string>> SendAndCollectAsync(string command, CancellationToken ct = default);

    /// <summary>
    /// Send a command and collect all response lines until <c>ok</c>/<c>error:</c> or the bus
    /// goes idle. Pass <paramref name="includeBracketed"/> = <see langword="true"/> for commands
    /// whose answers are <c>[...]</c> lines (such as <c>$I</c>, <c>$G</c>, <c>$#</c>, <c>$DIAG</c>).
    /// </summary>
    Task<IReadOnlyList<string>> SendAndCollectAsync(string command, bool includeBracketed, CancellationToken ct = default);

    // --- Flow-control questions (protocol knows its own wire) ---

    /// <summary>What an incoming line means: an acknowledgement, a rejection, or chatter.</summary>
    ResponseKind ClassifyResponse(string line);

    /// <summary>Whether a line the app sent was its own status polling.</summary>
    SentKind ClassifySent(string line);

    /// <summary>Parse a status-report line into a state; false when the line is not one.</summary>
    bool TryParseStatusLine(string line, out ControllerState state);

    // --- Push events ---

    /// <summary>Fired when a status report is received (spontaneous or requested).</summary>
    event EventHandler<ControllerState>? StateChanged;

    /// <summary>Fired when the controller raises an alarm, with its code.</summary>
    event EventHandler<int>? AlarmReceived;

    /// <summary>
    /// Fired when the controller resets: the app asked for one, or the controller announced itself
    /// again — its banner is the only notice an external reset gives.
    /// </summary>
    event EventHandler? ResetReceived;

    /// <summary>Fired when the controller refuses a command, with its error code.</summary>
    event EventHandler<int>? ErrorReceived;

    /// <summary>Fired when a probe result arrives.</summary>
    event EventHandler<string>? ProbeCompleted;

    /// <summary>Fired when a controller message arrives.</summary>
    event EventHandler<string>? MessageReceived;

    /// <summary>Fired when the controller reports its parser (modal) state.</summary>
    event EventHandler<string>? ParserStateReceived;

    /// <summary>Fired for EVERY response line received (welcome, ok, …).</summary>
    event EventHandler<string>? ResponseReceived;

    /// <summary>Fired for EVERY command sent ("&gt; G0 X10" or "[RT:0x87]").</summary>
    event EventHandler<string>? CommandSent;

    /// <summary>
    /// Replace the underlying communication stream (called by ICommunicationService on connect).
    /// Old stream events are unsubscribed; new stream events are subscribed.
    /// </summary>
    void SetStream(ICommunicationStream stream);
}
