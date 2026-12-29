/*
 * DiagnosticsService.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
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

using System.Collections.ObjectModel;
using Microsoft.Extensions.Logging;

namespace GrblPilot.Core.Diagnostics;

/// <summary>
/// Central diagnostics service: structured logging via <see cref="ILogger"/>,
/// in-memory entry buffer for agent queries, and optional MessageBox on fatal errors.
///
/// Health checks registered in DI as <see cref="IHealthCheck"/> are automatically
/// discovered and can be run via <see cref="RunHealthChecksAsync"/>.
/// </summary>
public class DiagnosticsService : IDiagnosticsService
{
    private readonly ILogger<DiagnosticsService> _logger;
    private readonly IMessageBoxService? _messageBox;
    private readonly IEnumerable<IHealthCheck>? _healthChecks;
    private readonly List<string> _entries = new();
    private readonly object _lock = new();
    private int _warningCount;
    private int _errorCount;

    private const int MaxEntries = 500;

    public event EventHandler<string>? EntryAdded;
    public event EventHandler? CountsChanged;

    public int WarningCount => Volatile.Read(ref _warningCount);
    public int ErrorCount => Volatile.Read(ref _errorCount);

    public DiagnosticsService(
        ILogger<DiagnosticsService> logger,
        IMessageBoxService? messageBox = null,
        IEnumerable<IHealthCheck>? healthChecks = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _messageBox = messageBox;
        _healthChecks = healthChecks;
    }

    // ── IDiagnosticsService ────────────────────────────────────────

    /// <inheritdoc />
    public void LogTrace(string message)
    {
        _logger.LogTrace("{Message}", message);
        AddEntry($"[TRACE] {message}");
    }

    /// <inheritdoc />
    public void LogWarning(string message)
    {
        _logger.LogWarning("{Message}", message);
        AddEntry($"[WARN]  {message}");
        Interlocked.Increment(ref _warningCount);
        CountsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void FatalError(string title, Exception? ex, string message)
    {
        _logger.LogCritical(ex, "{Title}: {Message}", title, message);
        AddEntry($"[FATAL] {title}: {message}");

        if (ex is not null)
        {
            AddEntry($"[FATAL] Exception: {ex}");
        }

        Interlocked.Increment(ref _errorCount);
        CountsChanged?.Invoke(this, EventArgs.Empty);

        _messageBox?.ShowError(title, message);
    }

    /// <inheritdoc />
    public IReadOnlyList<string> GetEntries()
    {
        lock (_lock)
        {
            return _entries.ToArray();
        }
    }

    /// <inheritdoc />
    public void ClearEntries()
    {
        lock (_lock)
        {
            _entries.Clear();
        }

        Interlocked.Exchange(ref _warningCount, 0);
        Interlocked.Exchange(ref _errorCount, 0);
        CountsChanged?.Invoke(this, EventArgs.Empty);
    }

    // ── Health Checks ──────────────────────────────────────────────

    /// <summary>
    /// Run all registered <see cref="IHealthCheck"/> instances and return results.
    /// Returns an empty list when no health checks are registered.
    /// </summary>
    public async Task<IReadOnlyList<HealthCheckResult>> RunHealthChecksAsync(CancellationToken ct = default)
    {
        if (_healthChecks is null)
            return Array.Empty<HealthCheckResult>();

        var results = new List<HealthCheckResult>();
        foreach (var check in _healthChecks)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var result = await check.CheckAsync(ct).ConfigureAwait(false);
                results.Add(result);
                AddEntry(result.IsHealthy
                    ? $"[HEALTH] PASS: {result.Name}"
                    : $"[HEALTH] FAIL: {result.Name} — {result.Message}");
                if (!result.IsHealthy)
                {
                    Interlocked.Increment(ref _errorCount);
                    CountsChanged?.Invoke(this, EventArgs.Empty);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                results.Add(new HealthCheckResult(check.Name, false, ex.Message));
                AddEntry($"[HEALTH] FAIL: {check.Name} — {ex.Message}");
                Interlocked.Increment(ref _errorCount);
                CountsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        return results;
    }

    // ── helpers ────────────────────────────────────────────────────

    private void AddEntry(string entry)
    {
        string stamped = $"[{DateTime.Now:HH:mm:ss.fff}] {entry}";
        lock (_lock)
        {
            if (_entries.Count >= MaxEntries)
                _entries.RemoveAt(0);
            _entries.Add(stamped);
        }

        EntryAdded?.Invoke(this, stamped);
    }
}
