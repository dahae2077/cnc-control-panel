/*
 * GrblProtocol.cs - part of ioSender Core library
 *
 * IControllerProtocol implementation over ICommunicationStream. Everything Grbl-shaped about the
 * wire — real-time bytes, $ commands, the [KEY:value] handshake — lives behind this class.
 *
 * v0.03 / 2026-10-09 / Io Engineering (Terje Io)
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
using GrblPilot.Core.Communication;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.Protocol;
using GrblPilot.Core.Safety;

namespace GrblPilot.Core.Grbl;

/// <summary>
/// Grbl/grblHAL implementation of <see cref="IControllerProtocol"/> over an
/// <see cref="ICommunicationStream"/>. The one place that knows Grbl's real-time bytes, its
/// <c>$</c> commands and its <c>[KEY:value]</c> handshake.
/// </summary>
public class GrblProtocol : IControllerProtocol, IDisposable
{
    /// <summary>Coarse override step, in percent. Grbl also has a 1% fine step.</summary>
    private const int OverrideCoarseStep = 10;

    private ICommunicationStream _stream;
    private readonly ConcurrentQueue<TaskCompletionSource<string?>> _pendingResponses = new();
    private readonly object _lock = new();
    private readonly ICommandArbiter _arbiter;

    /// <summary>
    /// Optional motion guard for a real machine. Null in the app; real-hardware tests pass one so
    /// that no jog can leave the ±5 mm envelope, whichever caller builds it.
    /// </summary>
    private readonly IMotionSafetyGuard? _motionGuard;

    /// <summary>The settings half ($ES/$$/$EG), cached per link.</summary>
    private readonly GrblSettingsReader _settings;

    public GrblProtocol(ICommunicationStream stream, ICommandArbiter? arbiter = null,
                        IMotionSafetyGuard? motionGuard = null)
    {
        _stream = stream ?? throw new ArgumentNullException(nameof(stream));
        _motionGuard = motionGuard;

        // Shared by every component that sends commands (the container passes one instance, so a
        // job and the settings reader cannot talk over each other).
        _arbiter = arbiter ?? new CommandArbiter();
        _settings = new GrblSettingsReader((command, ct) => SendAndCollectAsync(command, false, ct));

        _stream.DataReceived += OnDataReceived;
    }

    /// <summary>Unsubscribe from stream events on disposal.</summary>
    public void Dispose()
    {
        _stream.DataReceived -= OnDataReceived;
        DrainPendingResponses();
    }

    /// <inheritdoc />
    public void SetStream(ICommunicationStream stream)
    {
        if (stream == null)
            throw new ArgumentNullException(nameof(stream));

        _stream.DataReceived -= OnDataReceived;
        DrainPendingResponses();
        _stream = stream;
        _settings.Invalidate(); // a different link is a different controller's settings
        _stream.DataReceived += OnDataReceived;
    }

    private void DrainPendingResponses()
    {
        while (_pendingResponses.TryDequeue(out var tcs))
            tcs.TrySetCanceled();
    }

    #region Push events

    public event EventHandler<ControllerState>? StateChanged;
    public event EventHandler<int>? AlarmReceived;
    public event EventHandler? ResetReceived;
    public event EventHandler<int>? ErrorReceived;
    public event EventHandler<string>? ProbeCompleted;
    public event EventHandler<string>? MessageReceived;
    public event EventHandler<string>? ParserStateReceived;
    public event EventHandler<string>? ResponseReceived;
    public event EventHandler<string>? CommandSent;

    #endregion

    #region Identity / settings

    /// <inheritdoc />
    /// <remarks>
    /// A <c>$I+</c> answer is several <c>[KEY:value]</c> lines, one fact per line, and every one of
    /// them counts: <c>[VER:]</c> the version, <c>[AXS:]</c> the axis letters, <c>[OPT:]</c> the
    /// buffer sizes. A legacy controller answers with one <c>[$I:…]</c> line instead, which is
    /// parsed as a whole.
    /// </remarks>
    public async Task<ControllerIdentity?> GetIdentityAsync(CancellationToken ct = default)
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

    /// <inheritdoc />
    public Task<IReadOnlyList<ControllerSetting>> LoadSettingsAsync(CancellationToken ct = default) =>
        _settings.LoadAsync(_stream, ct);

    /// <inheritdoc />
    public async Task SaveSettingAsync(int index, double value, CancellationToken ct = default)
    {
        string cmd = $"${index}={value.ToString(CultureInfo.InvariantCulture)}";
        await SendAndWaitAsync(cmd, ct).ConfigureAwait(false);

        // The values just changed under the shared list: the next reader must ask again.
        _settings.Invalidate();
    }

    /// <inheritdoc />
    public async Task SaveSettingAsync(int index, string value, CancellationToken ct = default)
    {
        string cmd = $"${index}={value}";
        await SendAndWaitAsync(cmd, ct).ConfigureAwait(false);

        // The values just changed under the shared list: the next reader must ask again.
        _settings.Invalidate();
    }

    /// <inheritdoc />
    /// <remarks>The <c>$N=V</c> text file is Grbl's own; the format stays in this assembly.</remarks>
    public string ExportSettings(IEnumerable<ControllerSetting> settings, ControllerIdentity? identity) =>
        GrblSettingSerializer.Export(settings, identity);

    /// <inheritdoc />
    public List<ControllerSetting> ImportSettings(string text) => GrblSettingSerializer.Import(text);

    #endregion

    #region Job control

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

    public Task ToolAckAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_TOOL_ACK, ct);

    public Task StatusReportAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_STATUS_REPORT_ALL, ct);

    #endregion

    #region System

    public Task HomeAsync(CancellationToken ct = default) => SendLineAsync(GrblConstants.CMD_HOMING, ct);
    public Task UnlockAsync(CancellationToken ct = default) => SendLineAsync(GrblConstants.CMD_UNLOCK, ct);
    public Task ToggleCheckModeAsync(CancellationToken ct = default) => SendLineAsync(GrblConstants.CMD_CHECK, ct);

    #endregion

    #region Motion

    /// <remarks>
    /// When a motion guard is attached it is consulted <em>before</em> the line is built, so a
    /// refused move never reaches the wire. The jog line itself skips the raw-line check that
    /// <see cref="SendLineAsync"/> applies — it was already validated here, and <c>$J=</c> is a
    /// motion word the raw-line check refuses.
    /// </remarks>
    public Task JogAsync(JogCommand command, CancellationToken ct = default)
    {
        _motionGuard?.EnsureAllowed(command);
        return SendLineCoreAsync(GrblCommandBuilder.Jog(command), ct);
    }

    public Task JogCancelAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_JOG_CANCEL, ct);

    public Task SetWorkZeroAsync(AxisFlags axes, CancellationToken ct = default)
    {
        string line = GrblCommandBuilder.WorkZero(axes);
        return line.Length == 0 ? Task.CompletedTask : SendLineAsync(line, ct);
    }

    #endregion

    #region Spindle / coolant

    public Task SetSpindleSpeedAsync(double rpm, CancellationToken ct = default) =>
        SendLineAsync(GrblCommandBuilder.SpindleSpeed(rpm), ct);

    public Task SetSpindleAsync(SpindleDirection direction, CancellationToken ct = default) =>
        SendLineAsync(GrblCommandBuilder.Spindle(direction), ct);

    public Task ToggleCoolantAsync(CoolantKind kind, CancellationToken ct = default) =>
        SendRealTimeCommandAsync(
            kind == CoolantKind.Flood
                ? GrblConstants.CMD_OVERRIDE_COOLANT_FLOOD_TOGGLE
                : GrblConstants.CMD_OVERRIDE_COOLANT_MIST_TOGGLE,
            ct);

    #endregion

    #region Overrides

    public Task StepFeedOverrideAsync(int deltaPercent, CancellationToken ct = default) =>
        StepOverrideAsync(deltaPercent,
            GrblConstants.CMD_OVERRIDE_FEED_COARSE_PLUS, GrblConstants.CMD_OVERRIDE_FEED_COARSE_MINUS,
            GrblConstants.CMD_OVERRIDE_FEED_FINE_PLUS, GrblConstants.CMD_OVERRIDE_FEED_FINE_MINUS, ct);

    public Task StepSpindleOverrideAsync(int deltaPercent, CancellationToken ct = default) =>
        StepOverrideAsync(deltaPercent,
            GrblConstants.CMD_OVERRIDE_SPINDLE_COARSE_PLUS, GrblConstants.CMD_OVERRIDE_SPINDLE_COARSE_MINUS,
            GrblConstants.CMD_OVERRIDE_SPINDLE_FINE_PLUS, GrblConstants.CMD_OVERRIDE_SPINDLE_FINE_MINUS, ct);

    public Task ResetFeedOverrideAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_FEED_RESET, ct);

    public Task ResetSpindleOverrideAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_SPINDLE_RESET, ct);

    public Task SetRapidOverrideAsync(int percent, CancellationToken ct = default) =>
        SendRealTimeCommandAsync(percent switch
        {
            50 => GrblConstants.CMD_OVERRIDE_RAPID_MEDIUM,
            25 => GrblConstants.CMD_OVERRIDE_RAPID_LOW,
            _ => GrblConstants.CMD_OVERRIDE_RAPID_RESET,
        }, ct);

    /// <summary>Walk an override to its target in Grbl's coarse (10%) and fine (1%) steps.</summary>
    private async Task StepOverrideAsync(int deltaPercent, byte coarsePlus, byte coarseMinus,
                                         byte finePlus, byte fineMinus, CancellationToken ct)
    {
        if (deltaPercent == 0)
            return;

        bool plus = deltaPercent > 0;
        int magnitude = Math.Abs(deltaPercent);

        for (int i = 0; i < magnitude / OverrideCoarseStep; i++)
            await SendRealTimeCommandAsync(plus ? coarsePlus : coarseMinus, ct).ConfigureAwait(false);

        for (int i = 0; i < magnitude % OverrideCoarseStep; i++)
            await SendRealTimeCommandAsync(plus ? finePlus : fineMinus, ct).ConfigureAwait(false);
    }

    #endregion

    #region Work offsets

    public async Task<IReadOnlyDictionary<string, Point6D>> LoadWorkOffsetsAsync(CancellationToken ct = default)
    {
        IReadOnlyList<string> lines = await ReadNgcParametersAsync(ct).ConfigureAwait(false);
        return GrblWorkOffsetParser.Parse(string.Join('\n', lines));
    }

    public Task SaveWorkOffsetAsync(string system, Point6D offset, CancellationToken ct = default)
    {
        string line = GrblCommandBuilder.WorkOffset(system, offset);
        return line.Length == 0 ? Task.CompletedTask : SendLineAsync(line, ct);
    }

    #endregion

    #region Tool table

    public async Task<IReadOnlyList<ControllerToolEntry>> LoadToolTableAsync(CancellationToken ct = default)
    {
        // A grblHAL controller lists its tool table on the same $# response (agent/specs/
        // grblhal-protocol.md §6.6), so one exchange answers the offsets and the table together.
        IReadOnlyList<string> lines = await ReadNgcParametersAsync(ct).ConfigureAwait(false);
        return GrblToolTableParser.Parse(string.Join('\n', lines));
    }

    /// <summary>The lines a <c>$#</c> request answers with — the whole burst.</summary>
    /// <remarks>
    /// <c>$#</c> answers with one line per coordinate system, then the tool table, then <c>ok</c>.
    /// Waiting for a single answer line (as <see cref="SendAndWaitAsync"/> does) returns the first
    /// line only, which leaves every system but G54 and the whole tool table unread. Bracketed lines
    /// are the answer here, the opposite of a settings dump.
    /// </remarks>
    private Task<IReadOnlyList<string>> ReadNgcParametersAsync(CancellationToken ct) =>
        SendAndCollectAsync(GrblConstants.CMD_GETNGCPARAMETERS, includeBracketed: true, ct);

    public Task SetToolLengthAsync(int toolNumber, double length, CancellationToken ct = default)
    {
        string line = GrblCommandBuilder.ToolLengthOffset(toolNumber, length);
        return line.Length == 0 ? Task.CompletedTask : SendLineAsync(line, ct);
    }

    public Task ApplyToolLengthAsync(int toolNumber, CancellationToken ct = default)
    {
        // A tool number of 0 names none: that is the caller asking for the offset in force to be
        // cancelled, which is a line of its own rather than something that can be left out.
        string line = toolNumber > 0
            ? GrblCommandBuilder.ToolLengthApply(toolNumber)
            : GrblCommandBuilder.ToolLengthCancel;

        return SendLineAsync(line, ct);
    }

    #endregion

    #region Extended Grbl real-time toggles (not part of the neutral contract)

    // §4.1 — grblHAL 확장 실시간 영역(0x80 이상). 클래식 Grbl 은 이 바이트들을 모른다(§4.2 호환 주의).
    // 지금 화면에 이 토글들을 노출하는 표면이 없어 호출자가 0건이지만, 프로토콜이 정의한 동작 그대로
    // 남긴다 — 지우면 앱이 어느 실시간 명령을 할 수 있는지가 코드에서 사라진다.

    // `0x84` — 세이프티 도어(도어 열림/닫힘을 컨트롤러가 처리)
    public Task SafetyDoorToggleAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_SAFETY_DOOR, ct);

    // `0x88` — 옵셔널 스톱(M1) 토글
    public Task OptionalStopToggleAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OPTIONAL_STOP_TOGGLE, ct);

    // `0x89` — 싱글 블록(M0 정지 없이 한 줄씩) 토글
    public Task SingleBlockToggleAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_SINGLE_BLOCK_TOGGLE, ct);

    // `0x8B` — MPG 모드 토글
    public Task MpgModeToggleAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_MPG_MODE_TOGGLE, ct);

    // `0x8C` — 자동 보고(주기적 상태 push) 토글 — §9 의 "자동 보고" 절
    public Task AutoReportingToggleAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_AUTO_REPORTING_TOGGLE, ct);

    // `0x8A` — 팬(냉각팬 0) 오버라이드 토글
    public Task FanToggleAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_OVERRIDE_FAN0_TOGGLE, ct);

    // `0xA4` — 프로브 연결 상태 토글(grblHAL)
    public Task ProbeConnectedToggleAsync(CancellationToken ct = default) =>
        SendRealTimeCommandAsync(GrblConstants.CMD_PROBE_CONNECTED_TOGGLE, ct);

    #endregion

    #region Flow-control questions

    /// <inheritdoc />
    public ResponseKind ClassifyResponse(string line) => GrblResponseClassifier.Classify(line);

    /// <inheritdoc />
    public SentKind ClassifySent(string line) =>
        line == $"[RT:0x{GrblConstants.CMD_STATUS_REPORT:X2}]" ||
        line == $"[RT:0x{GrblConstants.CMD_STATUS_REPORT_ALL:X2}]"
            ? SentKind.StatusRequest
            : SentKind.Other;

    /// <inheritdoc />
    public bool TryParseStatusLine(string line, out ControllerState state)
    {
        string trimmed = line.Trim();

        if (trimmed.StartsWith('<') && trimmed.EndsWith('>'))
        {
            state = GrblStateParser.ParseStatus(trimmed);
            return true;
        }

        state = null!;
        return false;
    }

    #endregion

    #region Transmission

    /// <inheritdoc />
    public Task SendLineAsync(string line, CancellationToken ct = default)
    {
        _motionGuard?.EnsureSentLineAllowed(line);
        return SendLineCoreAsync(line, ct);
    }

    /// <summary>
    /// The write, without the motion-guard check. Only <see cref="JogAsync"/> (already validated as
    /// a jog) and <see cref="SendLineAsync"/> (which checks first) may call this.
    /// </summary>
    private async Task SendLineCoreAsync(string line, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(line))
            return;

        // The write is what has to be exclusive, not the wait for the answer that follows it.
        using (await _arbiter.AcquireAsync(ct).ConfigureAwait(false))
        {
            bool sent = false;
            lock (_lock)
            {
                if (_stream.IsOpen)
                {
                    _stream.WriteCommand(line);
                    sent = true;
                }
            }

            if (sent)
                CommandSent?.Invoke(this, $"> {line}");
        }
    }

    /// <inheritdoc />
    public async Task<string> SendAndWaitAsync(string command, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(command))
            return string.Empty;

        _motionGuard?.EnsureSentLineAllowed(command);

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
            // actually waiting for it.
            tcs.TrySetCanceled(ct);
            return string.Empty;
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> SendAndCollectAsync(string command, CancellationToken ct = default) =>
        SendAndCollectAsync(command, includeBracketed: false, ct);

    /// <summary>
    /// Send a command and collect its answer lines until "ok" or the bus goes idle.
    /// </summary>
    /// <param name="command">The command to send.</param>
    /// <param name="includeBracketed">
    /// Keep lines wrapped in <c>[…]</c> as well. A settings dump (<c>$$</c>, <c>$ES</c>) answers
    /// with bare <c>$id=value</c> lines, so a bracketed line during one is somebody else's push.
    /// The <c>$I+</c> handshake is the opposite: it answers with nothing <b>but</b> bracketed lines.
    /// </param>
    /// <param name="ct">Cancels the wait.</param>
    public async Task<IReadOnlyList<string>> SendAndCollectAsync(string command, bool includeBracketed,
                                                                 CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(command))
            return Array.Empty<string>();

        _motionGuard?.EnsureSentLineAllowed(command);

        // Exclusive for the whole collection: the lines coming back belong to this command, and
        // nothing may be sent that would answer in between them.
        using var lease = await _arbiter.AcquireAsync(ct).ConfigureAwait(false);

        var results = new List<string>();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        void handler(object? s, string data)
        {
            string trimmed = data.Trim();

            if (trimmed == "ok" || trimmed.StartsWith("error:", StringComparison.OrdinalIgnoreCase))
            {
                completed.TrySetResult();
                return;
            }

            // A status report is never this command's answer, and counting it would hold the
            // collection open for as long as the poller ran.
            if (trimmed.StartsWith('<'))
                return;

            // A bracketed line is either a push or the answer; only the caller knows which.
            if (!includeBracketed && trimmed.StartsWith('['))
                return;

            lock (results)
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

            // Wait for "ok"/"error:" (immediate release of the arbiter) or fall back to idle:
            // no new lines for 200 ms, or 3 s at the outside.
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(3));

            int lastCount = -1;
            while (!cts.IsCancellationRequested && !completed.Task.IsCompleted)
            {
                Task delay = Task.Delay(200, cts.Token);
                await Task.WhenAny(completed.Task, delay).ConfigureAwait(false);
                if (completed.Task.IsCompleted)
                    break;
                cts.Token.ThrowIfCancellationRequested();

                int currentCount;
                lock (results)
                    currentCount = results.Count;

                if (currentCount == lastCount)
                    break; // idle — no new data in 200ms
                lastCount = currentCount;
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            ResponseReceived -= handler;
        }

        lock (results)
            return results.ToList().AsReadOnly();
    }

    /// <summary>Send one real-time byte. Grbl's own channel; not on the neutral contract.</summary>
    public Task SendRealTimeCommandAsync(byte command, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        bool sent = false;
        lock (_lock)
        {
            if (_stream.IsOpen)
            {
                _stream.WriteByte(command);
                sent = true;
            }
        }

        if (sent)
            CommandSent?.Invoke(this, $"[RT:0x{command:X2}]");

        return Task.CompletedTask;
    }

    #endregion

    #region Event handling

    private void OnDataReceived(object? sender, string data)
    {
        if (string.IsNullOrEmpty(data))
            return;

        // Fire generic response event for all incoming data (console, logging, etc.)
        ResponseReceived?.Invoke(this, data);

        string trimmed = data.Trim();

        // Status report: <...>
        if (trimmed.StartsWith('<') && trimmed.EndsWith('>'))
        {
            StateChanged?.Invoke(this, GrblStateParser.ParseStatus(trimmed));
            return;
        }

        // Banner: "Grbl 1.1f ['$' for help]" on connect and after every reset. It is the only notice
        // an external reset gives (an operator's reset button, the E-stop, another sender).
        if (trimmed.EndsWith("for help]", StringComparison.Ordinal))
            ResetReceived?.Invoke(this, EventArgs.Empty);

        // Alarm: ALARM:N
        if (trimmed.StartsWith("ALARM:", StringComparison.OrdinalIgnoreCase))
        {
            AlarmReceived?.Invoke(this, GrblStateParser.ParseAlarmCode(trimmed));
            goto dispatch;
        }

        // Error: error:N
        if (trimmed.StartsWith("error:", StringComparison.OrdinalIgnoreCase))
        {
            ErrorReceived?.Invoke(this, GrblStateParser.ParseErrorCode(trimmed));
            goto dispatch;
        }

        // Probe result: [PRB:...] — the terminating ok/error follows on its own line.
        if (trimmed.StartsWith("[PRB:"))
        {
            ProbeCompleted?.Invoke(this, trimmed);
            return;
        }

        // Message: [MSG:...] — unsolicited or advisory push, never terminates a command.
        if (trimmed.StartsWith("[MSG:"))
        {
            MessageReceived?.Invoke(this, trimmed);
            return;
        }

        // Parser state: [GC:...] — accompanied by ok, never terminates a command on its own.
        if (trimmed.StartsWith("[GC:"))
        {
            ParserStateReceived?.Invoke(this, trimmed);
            return;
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
