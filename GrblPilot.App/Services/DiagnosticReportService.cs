/*
 * DiagnosticReportService.cs - part of GrblPilot App (WPF)
 *
 * Collects unified firmware ($I, $$, $DIAG) + control-panel logs/exceptions,
 * writes portable crash snapshots under <AppBaseDirectory>/logs/, and opens
 * the shared DiagnosticReportWindow.
 */

using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using GrblPilot.App.Features.Diagnostics;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;

namespace GrblPilot.App.Services;

public sealed class DiagnosticReportService
{
    private readonly IDiagnosticsService? _diagnostics;
    private readonly ICommunicationService? _communication;
    private readonly IControllerProtocol? _protocol;
    private readonly string _logDir;
    private readonly object _traceLock = new();
    private readonly Queue<string> _commTrace = new();
    private const int MaxCommTraceEntries = 1000;
    private Func<string?>? _activeJobProvider;
    private int _isShowing;

    public DiagnosticReportService(
        IDiagnosticsService? diagnostics,
        ICommunicationService? communication,
        IControllerProtocol? protocol,
        string? logDirectory = null)
    {
        _diagnostics = diagnostics;
        _communication = communication;
        _protocol = protocol;
        _logDir = logDirectory ?? Path.Combine(AppContext.BaseDirectory, "logs");

        if (_protocol is not null)
        {
            _protocol.CommandSent += OnCommandSent;
            _protocol.ResponseReceived += OnResponseReceived;
        }
    }

    public void SetActiveJobProvider(Func<string?> provider) => _activeJobProvider = provider;

    private void OnCommandSent(object? sender, string line)
    {
        AppendCommTrace("TX", line);
    }

    private void OnResponseReceived(object? sender, string line)
    {
        AppendCommTrace("RX", line);
    }

    private void AppendCommTrace(string dir, string line)
    {
        string stamped = $"[{DateTime.Now:HH:mm:ss.fff}] {dir} {line}";
        lock (_traceLock)
        {
            if (_commTrace.Count >= MaxCommTraceEntries)
                _commTrace.Dequeue();
            _commTrace.Enqueue(stamped);
        }
    }

    public IReadOnlyList<string> GetCommTraceSnapshot()
    {
        lock (_traceLock)
            return _commTrace.ToArray();
    }

    public string? GetActiveJobSnapshot()
    {
        try { return _activeJobProvider?.Invoke(); }
        catch { return null; }
    }

    public bool IsControllerConnected => _communication?.ActiveStream?.IsOpen == true;

    public async Task<DiagnosticReportBundle> CollectAsync(
        DiagnosticReportSource source,
        string title,
        string summary,
        Exception? exception = null,
        CancellationToken ct = default)
    {
        var bundle = new DiagnosticReportBundle
        {
            Source = source,
            CreatedAt = DateTime.Now,
            Title = title,
            Summary = summary,
            AppVersion = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "0.1.0",
            OsVersion = Environment.OSVersion.VersionString,
            UnhandledExceptionText = exception?.ToString(),
            AppLogEntries = _diagnostics?.GetEntries() ?? Array.Empty<string>(),
            CommTraceEntries = GetCommTraceSnapshot(),
            ActiveJobInfo = GetActiveJobSnapshot(),
            ControllerConnected = IsControllerConnected
        };

        if (bundle.ControllerConnected && _protocol is not null)
        {
            var errors = new List<string>();
            bundle.FirmwareBuildInfo = await TryCollectCommandAsync("$I", includeBracketed: true, errors, ct);
            bundle.FirmwareDiag = await TryCollectCommandAsync("$DIAG", includeBracketed: true, errors, ct);
            bundle.FirmwareBlackboxBin = await TryCollectBlackboxBinAsync(errors, ct);
            bundle.FirmwareSnapshot = await TryCollectSnapshotAsync(errors, ct);
            bundle.FirmwareSettings = await TryCollectCommandAsync("$$", includeBracketed: false, errors, ct);
            if (errors.Count > 0)
                bundle.FirmwareCollectError = string.Join("; ", errors);
        }

        return bundle;
    }

    private async Task<byte[]?> TryCollectBlackboxBinAsync(List<string> errors, CancellationToken ct)
    {
        string? raw = await TryCollectCommandAsync("$DIAG=BIN", includeBracketed: true, errors, ct);
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        try
        {
            bool inBlock = false;
            var b64 = new StringBuilder();
            foreach (string line in raw.Replace("\r\n", "\n").Split('\n'))
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("[DIAGBIN:BEGIN", StringComparison.Ordinal))
                {
                    inBlock = true;
                    continue;
                }
                if (trimmed.Equals("[DIAGBIN:END]", StringComparison.Ordinal))
                {
                    break;
                }
                if (inBlock && trimmed.Length > 0 && !trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed != "ok")
                {
                    b64.Append(trimmed);
                }
            }

            if (b64.Length == 0)
            {
                errors.Add("$DIAG=BIN: empty payload");
                return null;
            }
            return Convert.FromBase64String(b64.ToString());
        }
        catch (Exception ex)
        {
            errors.Add($"$DIAG=BIN decode: {ex.Message}");
            return null;
        }
    }

    private async Task<string?> TryCollectSnapshotAsync(List<string> errors, CancellationToken ct)
    {
        string? status = await TryCollectStatusLineAsync(errors, ct);
        string? modal = await TryCollectCommandAsync("$G", includeBracketed: true, errors, ct);
        string? offsets = await TryCollectCommandAsync("$#", includeBracketed: true, errors, ct);

        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(status))
        {
            sb.AppendLine("--- ? ---");
            sb.AppendLine(status.Trim());
        }
        if (!string.IsNullOrWhiteSpace(modal))
        {
            sb.AppendLine("--- $G ---");
            sb.AppendLine(modal.Trim());
        }
        if (!string.IsNullOrWhiteSpace(offsets))
        {
            sb.AppendLine("--- $# ---");
            sb.AppendLine(offsets.Trim());
        }

        return sb.Length > 0 ? sb.ToString().TrimEnd() : null;
    }

    private async Task<string?> TryCollectStatusLineAsync(List<string> errors, CancellationToken ct)
    {
        if (_protocol is null)
            return null;

        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Handler(object? _, string line)
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith('<') && trimmed.EndsWith('>'))
                tcs.TrySetResult(trimmed);
        }

        _protocol.ResponseReceived += Handler;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromMilliseconds(1500));
            await _protocol.StatusReportAsync(timeoutCts.Token).ConfigureAwait(false);
            return await tcs.Task.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            errors.Add($"?: {ex.Message}");
            return null;
        }
        finally
        {
            _protocol.ResponseReceived -= Handler;
        }
    }

    private async Task<string?> TryCollectCommandAsync(string command, bool includeBracketed, List<string> errors, CancellationToken ct)
    {
        if (_protocol is null)
            return null;

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromMilliseconds(2500));
            IReadOnlyList<string> lines = await _protocol.SendAndCollectAsync(command, includeBracketed, timeoutCts.Token).ConfigureAwait(false);
            return lines.Count > 0 ? string.Join(Environment.NewLine, lines) : null;
        }
        catch (Exception ex)
        {
            errors.Add($"{command}: {ex.Message}");
            return null;
        }
    }

    public string? WriteSnapshotToLogs(DiagnosticReportBundle bundle, string prefix = "diag")
    {
        try
        {
            Directory.CreateDirectory(_logDir);
            string fileName = $"{prefix}-{DateTime.Now:yyyyMMdd-HHmmss}.zip";
            string path = Path.Combine(_logDir, fileName);
            return bundle.WriteZipArchive(path);
        }
        catch (Exception ex)
        {
            _diagnostics?.LogWarning($"Failed to write diagnostic snapshot: {ex.Message}");
            return null;
        }
    }

    public void ShowWindow(DiagnosticReportBundle bundle, Window? owner = null)
    {
        if (Interlocked.Exchange(ref _isShowing, 1) != 0)
            return;

        try
        {
            var win = new DiagnosticReportWindow(bundle, this, _logDir);
            if (owner is not null && owner.IsLoaded)
                win.Owner = owner;
            win.Closed += (_, _) => Interlocked.Exchange(ref _isShowing, 0);
            win.ShowDialog();
        }
        catch
        {
            Interlocked.Exchange(ref _isShowing, 0);
            throw;
        }
    }
}
