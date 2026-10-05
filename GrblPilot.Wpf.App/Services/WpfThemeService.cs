/*
 * WpfThemeService.cs - part of ioSender App (WPF)
 *
 * WPF implementation of IThemeService.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using GrblPilot.UI.Services;

namespace GrblPilot.Wpf.App.Services;

/// <summary>
/// WPF implementation of <see cref="IThemeService"/>. Drives <see cref="Application.ThemeMode"/>
/// so the whole application switches variant at runtime.
/// </summary>
/// <remarks>
/// This is the <b>only</b> place that touches the experimental <c>ThemeMode</c> API
/// (<c>WPF0001</c>, suppressed in the project file — docs/wpf-migration-design.md ADR-W5). If the API
/// is removed, only this file has to change (fallback: swap the Fluent resource dictionaries).
/// </remarks>
public sealed class WpfThemeService : IThemeService
{
    /// <inheritdoc />
    public void Apply(bool isDark)
    {
        if (Application.Current is { } app)
            app.ThemeMode = isDark ? ThemeMode.Dark : ThemeMode.Light;
    }
}
