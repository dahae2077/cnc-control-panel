/*
 * ToolWindowsViewModel.cs - part of ioSender UI library
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.UI.Services;

using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Shell;

namespace GrblPilot.UI.Features.ToolWindows;

/// <summary>
/// Owns the commands that open the application's auxiliary windows
/// (connection settings, language, about, error/alarm reference), links,
/// and application lifecycle (exit).
/// Exposed to XAML as <see cref="MainViewModel.ToolWindows"/>.
/// </summary>
public partial class ToolWindowsViewModel : ObservableObject
{
    /// <summary>Project wiki — the canonical location for usage documentation.</summary>
    public const string WikiUrl = "https://github.com/terjeio/Grbl-GCode-Sender/wiki";

    private readonly IWindowService _windows;
    private readonly IUrlService? _urls;
    private readonly ConnectionViewModel _connection;
    private readonly LanguageViewModel _language;
    private readonly AboutViewModel _about;
    private readonly ErrorsAndAlarmsViewModel _errors;

    public ToolWindowsViewModel(
        IWindowService windows,
        ConnectionViewModel connection,
        LanguageViewModel language,
        AboutViewModel about,
        ErrorsAndAlarmsViewModel errors,
        IUrlService? urls = null)
    {
        _windows = windows;
        _urls = urls;
        _connection = connection;
        _language = language;
        _about = about;
        _errors = errors;
    }

    /// <summary>Open the connection settings dialog.</summary>
    [RelayCommand]
    private Task OpenConnectionSettingsAsync() => _windows.ShowDialogAsync(_connection);

    /// <summary>Open the language selection dialog.</summary>
    [RelayCommand]
    private Task OpenLanguageAsync() => _windows.ShowDialogAsync(_language);

    /// <summary>Open the About dialog.</summary>
    [RelayCommand]
    private Task OpenAboutAsync() => _windows.ShowDialogAsync(_about);

    /// <summary>Open the Grbl error / alarm code reference dialog.</summary>
    [RelayCommand]
    private Task OpenErrorsAndAlarmsAsync() => _windows.ShowDialogAsync(_errors);

    /// <summary>Open the project wiki in the default browser.</summary>
    [RelayCommand]
    private void OpenWiki() => _urls?.Open(WikiUrl);

    /// <summary>Exit the application.</summary>
    [RelayCommand]
    private void Exit() => _windows.Shutdown();
}