/*
 * ThemeService.cs - part of ioSender App (Avalonia)
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

using Avalonia;
using Avalonia.Styling;
using GrblPilot.UI.Services;

namespace GrblPilot.Avalonia.App.Services;

/// <summary>
/// Avalonia implementation of <see cref="IThemeService"/>.
/// Drives <see cref="Application.RequestedThemeVariant"/> so the whole
/// application switches variant at runtime.
/// </summary>
public sealed class ThemeService : IThemeService
{
    public void Apply(bool isDark)
    {
        if (Application.Current is { } app)
            app.RequestedThemeVariant = isDark ? ThemeVariant.Dark : ThemeVariant.Light;
    }
}