/*
 * UrlService.cs - part of ioSender App (Avalonia)
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

using System.Diagnostics;
using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Services;

namespace GrblPilot.Avalonia.App.Services;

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