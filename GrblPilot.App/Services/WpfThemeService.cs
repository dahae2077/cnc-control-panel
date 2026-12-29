/*
 * WpfThemeService.cs - part of ioSender App (WPF)
 *
 * WPF implementation of IThemeService.
 *
 * v0.02 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Windows;
using GrblPilot.UI.Services;

namespace GrblPilot.App.Services;

/// <summary>
/// WPF implementation of <see cref="IThemeService"/>. Drives <see cref="Application.ThemeMode"/>
/// so the whole application switches variant at runtime.
/// </summary>
/// <remarks>
/// This is the <b>only</b> place that touches the experimental <c>ThemeMode</c> API
/// (<c>WPF0001</c>, suppressed in the project file). If the API
/// is removed, only this file has to change (fallback: swap the Fluent resource dictionaries).
/// </remarks>
public sealed class WpfThemeService : IThemeService
{
    /// <summary>
    /// Dark until told otherwise: it is the variant the application opens in
    /// (<c>AppConfigViewModel.IsDarkTheme</c> defaults to it), so whatever draws in code before the
    /// first <see cref="Apply"/> still gets the colours the application starts with.
    /// </summary>
    public bool IsDark { get; private set; } = true;

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public void Apply(bool isDark)
    {
        if (Application.Current is { } app)
        {
            app.ThemeMode = isDark ? ThemeMode.Dark : ThemeMode.Light;
            AppThemes.ApplyPalette(app, isDark);
        }

        if (IsDark == isDark)
            return;

        IsDark = isDark;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
