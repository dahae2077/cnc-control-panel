/*
 * GrblProtocol.cs - part of ioSender Core library
 *
 * IGrblProtocol implementation over ICommunicationStream.
 *
 * v0.02 / 2025-06-20 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2019-2026, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using GrblPilot.Core.Communication;

namespace GrblPilot.Core.Grbl;

/// <summary>
/// Grbl protocol implementation over an ICommunicationStream.
/// Provides methods for sending real-time commands, GCode lines,
/// querying firmware info / settings, and push events for status/alarms/errors.
/// </summary>
public class GrblProtocol : IGrblProtocol, IDisposable
{
    private ICommunicationStream _stream;
    private readonly ConcurrentQueue<TaskCompletionSource<string?>> _pendingResponses = new();
    private readonly object _lock = new();
    private readonly ICommandArbiter _arbiter;

    /// <summary>설정 목록을 읽는 중이거나 이미 읽은 작업. 연결마다 하나다(아래 설정 영역 참조).</summary>
    private readonly object _settingsGate = new();
    private ICommunicationStream? _settingsLink;
    private Task<IReadOnlyList<GrblSettingDetail>>? _settingsLoad;

    public GrblProtocol(ICommunicationStream stream, ICommandArbiter? arbiter = null)
    {
        _stream = stream ?? throw new ArgumentNullException(nameof(stream));

        // Shared by every component that sends commands (the container passes one instance, so a
        // job and the settings reader cannot talk over each other). A default keeps construction
        // out of the way for a protocol that owns its link by itself.
        _arbiter = arbiter ?? new CommandArbiter();

        _stream.DataReceived += OnDataReceived;
    }

    /// <summary>
    /// Unsubscribe from stream events on disposal.
    /// </summary>
    public void Dispose()
    {
        _stream.DataReceived -= OnDataReceived;
        while (_pendingResponses.TryDequeue(out var tcs))
            tcs.TrySetCanceled();
    }

    /// <inheritdoc />
    public void SetStream(ICommunicationStream stream)
    {
        if (stream == null)
            throw new ArgumentNullException(nameof(stream));

        // Unsubscribe from old stream
        _stream.DataReceived -= OnDataReceived;

        // Swap and subscribe to new stream
        _stream = stream;
        _stream.DataReceived += OnDataReceived;
    }

    #region Events

    /// <inheritdoc />
    public event EventHandler<GrblStateReport>? StatusReportReceived;

    /// <inheritdoc />
    public event EventHandler<int>? AlarmReceived;

    /// <inheritdoc />
    public event EventHandler? ResetReceived;

    /// <inheritdoc />
    public event EventHandler<int>? ErrorReceived;

    /// <inheritdoc />
    public event EventHandler<string>? ProbeCompleted;

    /// <inheritdoc />
    public event EventHandler<string>? MessageReceived;

    /// <inheritdoc />
    public event EventHandler<string>? ParserStateReceived;

    /// <inheritdoc />
    public event EventHandler<string>? ResponseReceived;

    /// <inheritdoc />
    public event EventHandler<string>? CommandSent;

    #endregion

    #region IGrblProtocol – Multi-line response collection

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> SendAndCollectAsync(string command, CancellationToken ct = default) =>
        SendAndCollectAsync(command, includeBracketed: false, ct);

    /// <summary>
    /// Send a command and collect its answer lines until "ok" or the bus goes idle.
    /// </summary>
    /// <param name="command">The command to send.</param>
    /// <param name="includeBracketed">
    /// Keep lines wrapped in <c>[...]</c> as well. A settings dump (<c>$$</c>, <c>$ES</c>) answers
    /// with bare <c>$id=value</c> lines, so a bracketed line during one is somebody else's push and
    /// counting it would keep the collection "busy" for as long as the poller runs. The <c>$I+</c>
    /// handshake is the opposite: it answers with nothing <b>but</b> bracketed lines —
    /// <c>[VER:…]</c>, <c>[AXS:…]</c>, <c>[OPT:…]</c> — so asking for firmware info has to keep them.
    /// </param>
    /// <param name="ct">Cancels the wait.</param>
    public async Task<IReadOnlyList<string>> SendAndCollectAsync(string command, bool includeBracketed, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(command))
            return Array.Empty<string>();

        // Exclusive for the whole collection: the lines coming back belong to this command, and
        // nothing may be sent that would answer in between them.
        using var lease = await _arbiter.AcquireAsync(ct).ConfigureAwait(false);

        var results = new List<string>();

        // Subscribe to capture all non-special response lines
        void handler(object? s, string data)
        {
            string trimmed = data.Trim();

            // Stop on "ok" (typical terminator for many commands)
            if (trimmed == "ok")
                return;

            // A status report is never this command's answer, and counting it would hold the
            // collection open for as long as the poller ran — and with it the link.
            if (trimmed.StartsWith('<'))
                return;

            // A bracketed line is either a push or the answer; only the caller knows which.
            if (!includeBracketed && trimmed.StartsWith('['))
                return;

            results.Add(data);
        }

        ResponseReceived += handler;
        try
        {
            CommandSent?.Invoke(this, $"> {command}");
            lock (_lock)
            {
                if (_stream.IsOpen)
                    _stream.WriteCommand(command);
            }

            // Wait for idle: no new lines for 1 second, or "ok" received
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(3));

            int lastCount = -1;
            while (!cts.IsCancellationRequested)
            {
                await Task.Delay(200, cts.Token);
                if (results.Count == lastCount)
                    break; // idle — no new data in 200ms
                lastCount = results.Count;
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            ResponseReceived -= handler;
        }

        return results.AsReadOnly();
    }

    #endregion

    #region IGrblProtocol – Firmware info

    /// <inheritdoc />
    /// <remarks>
    /// A <c>$I+</c> answer is several <c>[KEY:value]</c> lines, one fact per line, and every one of
    /// them counts: <c>[VER:]</c> the version, <c>[AXS:]</c> the axis letters, <c>[OPT:]</c> the
    /// buffer sizes. Reading only the first line left everything after it unread — measured: a
    /// controller answering <c>[AXS:3:XYZ]</c> on the second line still came back with
    /// <c>NumAxes == 0</c>, so the jog panel's A/B/C pairs had no axis list to work from. A legacy
    /// controller answers with one <c>[$I:...]</c> line instead, which is parsed as a whole.
    /// </remarks>
    public async Task<GrblFirmwareInfo?> GetFirmwareInfoAsync(CancellationToken ct = default)
    {
        var info = new GrblFirmwareInfo();

        IReadOnlyList<string> lines = await SendAndCollectAsync(
            GrblConstants.CMD_GETINFO_EXTENDED, includeBracketed: true, ct).ConfigureAwait(false);

        if (lines.Count == 0)
            lines = await SendAndCollectAsync(
                GrblConstants.CMD_GETINFO, includeBracketed: true, ct).ConfigureAwait(false);

        if (lines.Count == 0)
            return null;

        foreach (string line in lines)
            info.ParseInfoExtended(line);

        // The legacy single-line answer carries version and identity together, and has no
        // [KEY:value] shape for the per-line parse to read.
        if (lines[0].StartsWith("[$I", StringComparison.Ordinal))
            info.ParseIdentity(lines[0]);

        info.IsLoaded = info.Version.Length > 0;
        return info.IsLoaded ? info : null;
    }

    #endregion

    #region IGrblProtocol – Settings

    /// <summary>
    /// Read the controller's settings, asking the controller **once per link**.
    /// </summary>
    /// <remarks>
    /// Two consumers need the same list at the same moment: the settings panel (it loads on connect)
    /// and the machine model (<c>MachineModelUpdater</c> reads the travel limits $130-$132). Asked
    /// separately, `$ES`/`$$`/`$EG` went out twice — about 190 lines twice on every connect, and the
    /// two exchanges interleaved (a lease is per command, not per consumer). The answer is the same
    /// for the whole link, so the load is shared: concurrent callers wait for the same task and later
    /// callers get the same list. A new link (`SetStream`) or a settings write drops it.
    /// </remarks>
    public Task<IReadOnlyList<GrblSettingDetail>> LoadSettingsAsync(CancellationToken ct = default)
    {
        lock (_settingsGate)
        {
            // A different stream is a different controller: its settings are its own.
            if (!ReferenceEquals(_settingsLink, _stream))
            {
                _settingsLink = _stream;
                _settingsLoad = null;
            }

            return _settingsLoad ??= LoadSettingsCoreAsync(ct);
        }
    }

    /// <summary>Ask the controller for the settings and build the list.</summary>
    private async Task<IReadOnlyList<GrblSettingDetail>> LoadSettingsCoreAsync(CancellationToken ct)
    {
        try
        {
            return await ReadSettingsAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            // A load that failed (a timeout, a link that went away while it was reading) must not stay
            // cached: every consumer after it would be handed the failure without asking again.
            lock (_settingsGate)
            {
                _settingsLoad = null;
                _settingsLink = null;
            }

            throw;
        }
    }

    private async Task<IReadOnlyList<GrblSettingDetail>> ReadSettingsAsync(CancellationToken ct)
    {
        // 1. Load setting metadata ($ES)
        var metadata = new Dictionary<int, GrblSettingDetail>();
        var esLines = await SendAndCollectAsync(GrblConstants.CMD_GETSETTINGSDETAILS, ct).ConfigureAwait(false);
        foreach (string line in esLines)
        {
            string trimmed = line.Trim();
            if (trimmed == "ok" || trimmed.Length == 0)
                continue;
            // $ES line format: Id|GroupId|Name|Unit|DataType|Format|Min|Max|...
            var detail = GrblSettingDetail.FromEsLine(trimmed);
            if (detail.Id >= 0)
                metadata[detail.Id] = detail;
        }

        // 2. Load setting values ($$)
        var valueLines = await SendAndCollectAsync(GrblConstants.CMD_GETSETTINGS, ct).ConfigureAwait(false);
        foreach (string line in valueLines)
        {
            string trimmed = line.Trim();
            if (trimmed.Length > 2 && trimmed[0] == '$')
            {
                string[] parts = trimmed.Substring(1).Split('=');
                if (parts.Length == 2 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id))
                {
                    if (metadata.TryGetValue(id, out var detail))
                    {
                        detail.Value = parts[1];
                    }
                    else
                    {
                        metadata[id] = new GrblSettingDetail(id, parts[1]);
                    }
                }
            }
        }

        // 3. Load group names ($EG)
        var groupNames = new Dictionary<int, string>();
        var egLines = await SendAndCollectAsync(GrblConstants.CMD_GETSETTINGSGROUPS, ct).ConfigureAwait(false);
        foreach (string line in egLines)
        {
            string trimmed = line.Trim();
            if (trimmed == "ok" || trimmed.Length == 0)
                continue;
            // $EG line format: GroupId|GroupName
            string[] parts = trimmed.Split('|');
            if (parts.Length >= 2 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int gid))
                groupNames[gid] = parts[1];
        }

        // 4. Assign group names and return sorted list
        foreach (var detail in metadata.Values)
        {
            if (groupNames.TryGetValue(detail.GroupId, out var gname))
                detail.GroupName = gname;
        }

        return metadata.Values.OrderBy(d => d.Id).ToList().AsReadOnly();
    }

    /// <inheritdoc />
    public async Task SaveSettingAsync(int index, double value, CancellationToken ct = default)
    {
        string cmd = $"${index}={value.ToString(CultureInfo.InvariantCulture)}";
        await SendAndWaitAsync(cmd, ct).ConfigureAwait(false);

        // The values just changed under the shared list: the next reader must ask again.
        lock (_settingsGate)
        {
            _settingsLoad = null;
            _settingsLink = null;
        }
    }

    #endregion

    #region IGrblProtocol – Real-time commands (core)

    /// <inheritdoc />
    public Task SendRealTimeCommandAsync(byte command, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        CommandSent?.Invoke(this, $"[RT:0x{command:X2}]");
        lock (_lock)
        {
            if (_stream.IsOpen)
                _stream.WriteByte(command);
        }
        return Task.CompletedTask;
    }

    public Task SoftResetAsync(CancellationToken ct = default)
    {
        Task sending = SendRealTimeCommandAsync(GrblConstants.CMD_RESET, ct);

        // The controller is going into reset right now: announce it before the banner comes back, so
        // a program in flight stops being treated as running even if the link stays quiet.
        ResetReceived?.Invoke(this, EventArgs.Empty);

        return sending;
    }

    public Task FeedHoldAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_FEED_HOLD, ct);

    public Task CycleStartAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_CYCLE_START, ct);

    public Task StatusReportAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_STATUS_REPORT_ALL, ct);

    public Task StopAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_STOP, ct);

    #endregion

    #region IGrblProtocol – Real-time commands (extended)

    public Task JogCancelAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_JOG_CANCEL, ct);

    public Task SafetyDoorToggleAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_SAFETY_DOOR, ct);

    public Task OptionalStopToggleAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OPTIONAL_STOP_TOGGLE, ct);

    public Task SingleBlockToggleAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_SINGLE_BLOCK_TOGGLE, ct);

    public Task MpgModeToggleAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_MPG_MODE_TOGGLE, ct);

    public Task AutoReportingToggleAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_AUTO_REPORTING_TOGGLE, ct);

    public Task FanToggleAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_FAN0_TOGGLE, ct);

    public Task ProbeConnectedToggleAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_PROBE_CONNECTED_TOGGLE, ct);

    public Task ToolAckAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_TOOL_ACK, ct);

    #endregion

    #region IGrblProtocol – Override commands

    public Task FeedOverrideResetAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_FEED_RESET, ct);
    public Task FeedOverrideCoarsePlusAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_FEED_COARSE_PLUS, ct);
    public Task FeedOverrideCoarseMinusAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_FEED_COARSE_MINUS, ct);
    public Task FeedOverrideFinePlusAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_FEED_FINE_PLUS, ct);
    public Task FeedOverrideFineMinusAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_FEED_FINE_MINUS, ct);
    public Task RapidOverrideResetAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_RAPID_RESET, ct);
    public Task RapidOverride50Async(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_RAPID_MEDIUM, ct);
    public Task RapidOverride25Async(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_RAPID_LOW, ct);
    public Task SpindleOverrideResetAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_SPINDLE_RESET, ct);
    public Task SpindleOverrideCoarsePlusAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_SPINDLE_COARSE_PLUS, ct);
    public Task SpindleOverrideCoarseMinusAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_SPINDLE_COARSE_MINUS, ct);
    public Task SpindleOverrideFinePlusAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_SPINDLE_FINE_PLUS, ct);
    public Task SpindleOverrideFineMinusAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_SPINDLE_FINE_MINUS, ct);
    public Task SpindleOverrideStopAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_SPINDLE_STOP, ct);
    public Task CoolantFloodToggleAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_COOLANT_FLOOD_TOGGLE, ct);
    public Task CoolantMistToggleAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_COOLANT_MIST_TOGGLE, ct);

    #endregion

    #region IGrblProtocol – System commands

    public Task HomeAsync(CancellationToken ct = default) =>
        SendLineAsync(GrblConstants.CMD_HOMING, ct);

    public Task UnlockAsync(CancellationToken ct = default) =>
        SendLineAsync(GrblConstants.CMD_UNLOCK, ct);

    public Task CheckModeToggleAsync(CancellationToken ct = default) =>
        SendLineAsync(GrblConstants.CMD_CHECK, ct);

    #endregion

    #region IGrblProtocol – GCode transmission

    /// <inheritdoc />
    public async Task SendLineAsync(string line, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(line))
            return;

        // The write is what has to be exclusive, not the wait for the answer that follows it: with
        // no conversation in flight when the line goes out, the controller's next "ok" is this
        // line's (it answers in order).
        using (await _arbiter.AcquireAsync(ct).ConfigureAwait(false))
        {
            CommandSent?.Invoke(this, $"> {line}");
            lock (_lock)
            {
                if (_stream.IsOpen)
                    _stream.WriteCommand(line);
            }
        }
    }

    /// <inheritdoc />
    public async Task<string> SendAndWaitAsync(string command, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(command))
            return string.Empty;

        // The whole conversation is exclusive: this command's answer is the next one the
        // controller sends, and no line may go out in between.
        using var lease = await _arbiter.AcquireAsync(ct).ConfigureAwait(false);

        var tcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingResponses.Enqueue(tcs);

        CommandSent?.Invoke(this, $"> {command}");
        lock (_lock)
        {
            if (_stream.IsOpen)
                _stream.WriteCommand(command);
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(5));

        try
        {
            var result = await tcs.Task.WaitAsync(cts.Token).ConfigureAwait(false);
            return result ?? string.Empty;
        }
        catch (OperationCanceledException)
        {
            // Nobody is waiting for this answer any more. Leaving the waiter queued would hand the
            // *next* line the controller sends to a dead waiter and starve the command that is
            // actually waiting for it, so every exchange after one lost answer timed out in turn.
            tcs.TrySetCanceled(ct);

            return string.Empty;
        }
    }

    #endregion

    #region Event handling

    private void OnDataReceived(object? sender, string data)
    {
        if (string.IsNullOrEmpty(data))
            return;

        // Fire generic response event for all incoming data (console, logging, etc.)
        ResponseReceived?.Invoke(this, data);

        // Check for push events first (status reports, alarms, errors, etc.)
        string trimmed = data.Trim();

        // Status report: <...>
        if (trimmed.StartsWith('<') && trimmed.EndsWith('>'))
        {
            var report = GrblStateParser.ParseStatus(trimmed);
            StatusReportReceived?.Invoke(this, report);
            return;
        }

        // Banner: "Grbl 1.1f ['$' for help]" on connect and after every reset. It is the only notice
        // an external reset gives (an operator's reset button, the E-stop, another sender), and the
        // program that was running went with it.
        if (trimmed.EndsWith("for help]", StringComparison.Ordinal))
            ResetReceived?.Invoke(this, EventArgs.Empty);

        // Alarm: ALARM:N
        if (trimmed.StartsWith("ALARM:", StringComparison.OrdinalIgnoreCase))
        {
            int alarmCode = GrblStateParser.ParseAlarmCode(trimmed);
            AlarmReceived?.Invoke(this, alarmCode);
            // Also dispatch to pending waiter
            goto dispatch;
        }

        // Error: error:N
        if (trimmed.StartsWith("error:", StringComparison.OrdinalIgnoreCase))
        {
            int errorCode = GrblStateParser.ParseErrorCode(trimmed);
            ErrorReceived?.Invoke(this, errorCode);
            goto dispatch;
        }

        // Probe result: [PRB:...]
        if (trimmed.StartsWith("[PRB:"))
        {
            ProbeCompleted?.Invoke(this, trimmed);
            goto dispatch;
        }

        // Message: [MSG:...]
        if (trimmed.StartsWith("[MSG:"))
        {
            MessageReceived?.Invoke(this, trimmed);
            goto dispatch;
        }

        // Parser state: [GC:...]
        if (trimmed.StartsWith("[GC:"))
        {
            ParserStateReceived?.Invoke(this, trimmed);
            goto dispatch;
        }

    dispatch:
        // Hand the line to the oldest waiter that is still waiting. A command whose wait has been
        // abandoned (it timed out) is skipped rather than fed: it is not going to read the answer,
        // and taking it out of the queue is what keeps the exchange after it in sync.
        while (_pendingResponses.TryDequeue(out var tcs))
        {
            if (tcs.TrySetResult(data))
                break;
        }
    }

    #endregion
}
