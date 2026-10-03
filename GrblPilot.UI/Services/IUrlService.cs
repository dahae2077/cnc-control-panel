/*
 * IUrlService.cs - part of ioSender UI library
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Services;

/// <summary>
/// Opens external links in the user's default browser.
/// Kept behind an interface so ViewModels stay free of OS interaction.
/// </summary>
public interface IUrlService
{
    /// <summary>Open <paramref name="url"/> in the default browser.</summary>
    void Open(string url);
}