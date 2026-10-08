/*
 * ClipboardService.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Windows;
using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Services;

namespace GrblPilot.App.Services;

/// <summary>
/// The platform's clipboard, for a ViewModel that has text to hand over (the viewer's measurement
/// values).
/// </summary>
/// <remarks>
/// A copy that fails is not an error the operator has to answer: the clipboard is shared with every other
/// application on the desktop, and one of them holding it open is a passing condition, not a fault in
/// this one. It is logged and dropped, which keeps a button that copies from turning into a dialog.
/// </remarks>
public sealed class ClipboardService : IClipboardService
{
    private readonly IDiagnosticsService? _diagnostics;

    public ClipboardService(IDiagnosticsService? diagnostics = null)
    {
        _diagnostics = diagnostics;
    }

    public void SetText(string text)
    {
        if (string.IsNullOrEmpty(text))
            return;

        try
        {
            Clipboard.SetText(text);
        }
        catch (Exception ex)
        {
            // The clipboard can be held open by another process (ExternalException), and a thread that is
            // not STA cannot reach it at all.
            _diagnostics?.LogWarning($"Clipboard: text was not copied ({ex.GetType().Name}: {ex.Message}).");
        }
    }
}
