/*
 * ToolWindowsViewModel.cs - part of ioSender UI library
 *
 * The application menu: auxiliary windows, links, exit.
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Features.Probing;
using GrblPilot.UI.Features.Settings;
using GrblPilot.UI.Features.ToolWindows;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Shell;

/// <summary>
/// The application menu: the commands that open the auxiliary windows (connection settings,
/// language, the controller and application settings, about), the project link, and exit.
/// <para>
/// It lives in the shell rather than in a feature because it opens dialogs that belong to
/// different features — it is the place that is allowed to know them all, and it asks for them
/// through <see cref="IShellFeatures"/> rather than taking them as dependencies. The dialogs stay
/// with their features (<c>Features.ToolWindows</c>, <c>Features.Connection</c>,
/// <c>Features.Settings</c>, <c>Features.AppConfig</c>), so no feature depends on another feature's
/// ViewModel.
/// </para>
/// Exposed to XAML as <see cref="MainViewModel.ToolWindows"/>.
/// </summary>
public partial class ToolWindowsViewModel : ObservableObject
{
    /// <summary>Project wiki — the canonical location for usage documentation.</summary>
    public const string WikiUrl = "https://github.com/terjeio/Grbl-GCode-Sender/wiki";

    private readonly IWindowService _windows;
    private readonly IShellFeatures _features;
    private readonly IUrlService? _urls;
    private readonly ConnectionViewModel? _connection;

    /// <summary>
    /// Host hook that opens the unified firmware + control-panel diagnostic report dialog.
    /// </summary>
    public Action? DiagnosticReportRequested { get; set; }

    public ToolWindowsViewModel(IWindowService windows, IShellFeatures features, IUrlService? urls = null)
    {
        _windows = windows;
        _features = features;
        _urls = urls;
        _connection = features.Optional<ConnectionViewModel>();

        if (_connection is not null)
        {
            _connection.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(ConnectionViewModel.IsConnected)
                    or nameof(ConnectionViewModel.IsNotConnected))
                {
                    OpenConnectionSettingsCommand.NotifyCanExecuteChanged();
                }
            };
        }
    }

    private bool CanOpenConnectionSettings() => _connection?.IsNotConnected ?? true;

    /// <summary>Open the connection settings dialog.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenConnectionSettings))]
    private Task OpenConnectionSettingsAsync() =>
        _windows.ShowDialogAsync(_features.Require<ConnectionViewModel>());

    /// <summary>Open the language selection dialog.</summary>
    [RelayCommand]
    private Task OpenLanguageAsync() =>
        _windows.ShowDialogAsync(_features.Require<LanguageViewModel>());

    /// <summary>
    /// Open the controller settings dialog — the Grbl <c>$$</c> settings.
    /// </summary>
    /// <remarks>
    /// A configuration screen, not something an operator reaches for while a job runs, so it lives
    /// in the menu as a modal rather than taking a rail tab away from the operating screens.
    /// </remarks>
    [RelayCommand]
    private Task OpenSettingsAsync() =>
        _windows.ShowDialogAsync(_features.Require<SettingsViewModel>());

    /// <summary>Open the application settings dialog (theme, language, connection and jog defaults).</summary>
    [RelayCommand]
    private Task OpenAppConfigAsync() =>
        _windows.ShowDialogAsync(_features.Require<AppConfigViewModel>());

    /// <summary>Open the About dialog.</summary>
    [RelayCommand]
    private Task OpenAboutAsync() =>
        _windows.ShowDialogAsync(_features.Require<AboutViewModel>());

    /// <summary>Open the modeless debug log window (unhandled exceptions, binding errors, diagnostics).</summary>
    [RelayCommand]
    private void OpenDebugWindow() =>
        _windows.Show(_features.Require<DebugWindowViewModel>());

    /// <summary>Open the unified firmware ($I/$$/$DIAG) + control-panel diagnostic report dialog.</summary>
    [RelayCommand]
    private void OpenDiagnosticReport() =>
        DiagnosticReportRequested?.Invoke();

    /// <summary>Open the probing dialog — the machine action the jog panel's own button reaches for.</summary>
    /// <remarks>
    /// Probing is one modal action (one line down the link, its result, the work zero it sets), not a
    /// widget the operator watches while the machine moves. The jog panel carries the button; the
    /// dialog belongs to the probing feature, so the shell is what opens it — neither the jog feature
    /// nor this one has to know the other.
    /// </remarks>
    [RelayCommand]
    private Task OpenProbingAsync() =>
        _windows.ShowDialogAsync(_features.Require<ProbingViewModel>());

    /// <summary>Open the project wiki in the default browser.</summary>
    [RelayCommand]
    private void OpenWiki() => _urls?.Open(WikiUrl);

    /// <summary>Exit the application.</summary>
    [RelayCommand]
    private void Exit() => _windows.Shutdown();
}
