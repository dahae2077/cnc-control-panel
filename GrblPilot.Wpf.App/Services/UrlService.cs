/*
 * UrlService.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Diagnostics;
using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Services;

namespace GrblPilot.Wpf.App.Services;

/// <summary>
/// Opens links with the platform shell. Failures are logged instead of thrown,
/// so a broken browser association cannot take down the application.
/// </summary>
public sealed class UrlService : IUrlService
{
    private readonly IDiagnosticsService? _diagnostics;

    public UrlService(IDiagnosticsService? diagnostics = null)
    {
        _diagnostics = diagnostics;
    }

    /// <inheritdoc />
    public void Open(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return;

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            _diagnostics?.LogWarning($"UrlService: failed to open '{url}': {ex.Message}");
        }
    }
}
