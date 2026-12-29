/*
 * StreamOtaFirmwareTransport.cs - part of GrblPilot Infrastructure library
 *
 * Line-based OTA transport over ICommunicationService / ICommandArbiter.
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Updates;

namespace GrblPilot.Infrastructure.Updates;

/// <summary>Implements <see cref="IFirmwareOtaTransport"/> directly over the active communication stream.</summary>
public sealed class StreamOtaFirmwareTransport : IFirmwareOtaTransport
{
    private readonly ICommunicationService _comms;
    private readonly ICommandArbiter _arbiter;

    public StreamOtaFirmwareTransport(ICommunicationService comms, ICommandArbiter arbiter)
    {
        _comms = comms ?? throw new ArgumentNullException(nameof(comms));
        _arbiter = arbiter ?? throw new ArgumentNullException(nameof(arbiter));
    }

    public bool IsConnected => _comms.ActiveStream?.IsOpen == true;

    public Task<IReadOnlyList<string>> QueryIdentityLinesAsync(CancellationToken ct = default) =>
        SendAndCollectUntilAckAsync("$I+", 5000, ct);

    public async Task<FirmwareOtaStatus> QueryOtaStatusAsync(CancellationToken ct = default)
    {
        var lines = await SendAndCollectUntilAckAsync("$OTA:STATUS", 5000, ct).ConfigureAwait(false);
        if (!FirmwareOtaStatus.TryParse(lines, out var status) || status is null)
            throw new InvalidOperationException($"컨트롤러 $OTA:STATUS 응답을 파싱할 수 없습니다: {string.Join(" | ", lines)}");
        return status;
    }

    public Task<IReadOnlyList<string>> QuerySettingsAsync(CancellationToken ct = default) =>
        SendAndCollectUntilAckAsync("$$", 5000, ct);

    public Task<IReadOnlyList<string>> QueryOffsetsAsync(CancellationToken ct = default) =>
        SendAndCollectUntilAckAsync("$#", 5000, ct);

    public Task<IReadOnlyList<string>> QueryStartupAsync(CancellationToken ct = default) =>
        SendAndCollectUntilAckAsync("$N", 5000, ct);

    public async Task<string> QueryStatusReportAsync(CancellationToken ct = default)
    {
        var stream = _comms.ActiveStream ?? throw new InvalidOperationException("컨트롤러가 연결되어 있지 않습니다.");
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnData(object? _, string line)
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith('<') && trimmed.EndsWith('>'))
                tcs.TrySetResult(trimmed);
        }

        stream.DataReceived += OnData;
        try
        {
            stream.WriteByte((byte)'?');
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(3000);
            using var reg = timeoutCts.Token.Register(() => tcs.TrySetCanceled(timeoutCts.Token));
            return await tcs.Task.ConfigureAwait(false);
        }
        finally
        {
            stream.DataReceived -= OnData;
        }
    }

    public async Task<(string FinalLine, IReadOnlyList<string> InfoLines)> SendOtaCommandAsync(
        string command,
        int timeoutMs,
        CancellationToken ct = default)
    {
        using var lease = await _arbiter.AcquireAsync(ct).ConfigureAwait(false);
        var stream = _comms.ActiveStream ?? throw new InvalidOperationException("컨트롤러가 연결되어 있지 않습니다.");

        var infoLines = new List<string>();
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnData(object? _, string line)
        {
            string trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed) || (trimmed.StartsWith('<') && trimmed.EndsWith('>')))
                return;

            if (trimmed.StartsWith("ok", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("error:", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("ALARM:", StringComparison.OrdinalIgnoreCase))
            {
                tcs.TrySetResult(trimmed);
            }
            else
            {
                lock (infoLines)
                    infoLines.Add(trimmed);
            }
        }

        stream.DataReceived += OnData;
        try
        {
            stream.WriteCommand(command);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(Math.Clamp(timeoutMs, 500, 30000));
            using var reg = timeoutCts.Token.Register(() => tcs.TrySetCanceled(timeoutCts.Token));
            string finalLine = await tcs.Task.ConfigureAwait(false);
            lock (infoLines)
                return (finalLine, infoLines.ToArray());
        }
        finally
        {
            stream.DataReceived -= OnData;
        }
    }

    public async Task<string> WriteLineAndWaitAsync(string line, int timeoutMs = 3000, CancellationToken ct = default)
    {
        var (finalLine, _) = await SendOtaCommandAsync(line, timeoutMs, ct).ConfigureAwait(false);
        return finalLine;
    }

    public async Task<bool> WaitForReconnectAsync(TimeSpan timeout, CancellationToken ct = default)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;

        // Allow brief moment for the controller reboot disconnect to propagate.
        await Task.Delay(Math.Min(500, (int)Math.Max(50, timeout.TotalMilliseconds / 10)), ct).ConfigureAwait(false);

        while (DateTimeOffset.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            if (_comms.ActiveStream?.IsOpen == true)
            {
                try
                {
                    await QueryStatusReportAsync(ct).ConfigureAwait(false);
                    return true;
                }
                catch
                {
                    // Link is still stabilizing; keep polling.
                }
            }

            await Task.Delay(300, ct).ConfigureAwait(false);
        }

        return false;
    }

    private async Task<IReadOnlyList<string>> SendAndCollectUntilAckAsync(
        string command,
        int timeoutMs,
        CancellationToken ct)
    {
        var (finalLine, infoLines) = await SendOtaCommandAsync(command, timeoutMs, ct).ConfigureAwait(false);
        if (finalLine.StartsWith("error:", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"{command} 실패 ({finalLine}): {string.Join(" ", infoLines)}");

        return infoLines;
    }
}
