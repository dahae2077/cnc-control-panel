/*
 * WindowService.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Automation;
using Microsoft.Extensions.DependencyInjection;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Features.Jog;
using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Features.Macros;
using GrblPilot.UI.Features.Mdi;
using GrblPilot.UI.Features.Probing;
using GrblPilot.UI.Features.Settings;
using GrblPilot.UI.Features.ToolWindows;
using GrblPilot.UI.Services;
using GrblPilot.App.Features.AppConfig;
using GrblPilot.App.Features.Connection;
using GrblPilot.App.Features.Job;
using GrblPilot.App.Features.Macros;
using GrblPilot.App.Features.Probing;
using GrblPilot.App.Features.Settings;
using GrblPilot.App.Features.ToolWindows;

namespace GrblPilot.App.Services;

/// <summary>
/// WPF implementation of <see cref="IWindowService"/>. Maps a ViewModel to its View and hosts it in
/// a dialog or modeless window.
/// <para>
/// A ViewModel without a registered view is reported through <see cref="IDiagnosticsService"/> and
/// ignored instead of throwing on the UI thread, so a missing registration degrades into "nothing
/// happened" rather than a crash.
/// </para>
/// </summary>
public sealed class WindowService : IWindowService
{
    private readonly IDiagnosticsService? _diagnostics;
    private readonly ILocalizationService? _localization;
    private readonly IModalState? _modalState;
    private readonly IServiceProvider? _services;
    private Window? _debugWindow;

    public WindowService(
        IDiagnosticsService? diagnostics = null,
        ILocalizationService? localization = null,
        IModalState? modalState = null,
        IServiceProvider? services = null)
    {
        _diagnostics = diagnostics;
        _localization = localization;
        _modalState = modalState;
        _services = services;
    }

    /// <summary>Show the view as a modal dialog owned by the main window.</summary>
    /// <remarks>
    /// The main window is dimmed for as long as the dialog is up (<see cref="IModalState"/>): WPF
    /// blocks the owner's input by itself, but on a touch panel the operator has to be able to see
    /// that the panel is blocked rather than wonder why it stopped answering.
    /// </remarks>
    public Task ShowDialogAsync(object viewModel)
    {
        if (!TryCreateWindow(viewModel, out var window))
            return Task.CompletedTask;

        // A settings dialog has no OK button: the operator changes a field and closes the window.
        // The host is the one place that sees the close, so it is where "the dialog is gone" becomes
        // "the values are saved".
        if (viewModel is ISaveOnClose saveOnClose)
            window.Closed += (_, _) => saveOnClose.Save();

        Window? owner = GetMainWindow();
        if (owner is null || ReferenceEquals(owner, window))
        {
            // No owner to be modal to: it is shown on its own, so there is nothing to dim.
            window.ShowActivated = MayActivate(owner);
            window.Show();
            return Task.CompletedTask;
        }

        window.Owner = owner;
        window.ShowActivated = MayActivate(owner);

        // The token leaves the state when the dialog closes — the modal contract is ShowDialog
        // blocking here — including if the show throws.
        using (_modalState?.Begin())
            window.ShowDialog();

        return Task.CompletedTask;
    }

    /// <summary>Show the view in a modeless window.</summary>
    public void Show(object viewModel)
    {
        if (viewModel is DebugWindowViewModel && _debugWindow is not null)
        {
            if (_debugWindow.WindowState == WindowState.Minimized)
                _debugWindow.WindowState = WindowState.Normal;
            _debugWindow.Activate();
            return;
        }

        if (!TryCreateWindow(viewModel, out var window))
            return;

        if (viewModel is DebugWindowViewModel)
        {
            _debugWindow = window;
            window.Closed += (_, _) => _debugWindow = null;
        }

        Window? owner = GetMainWindow();
        if (owner is not null && !ReferenceEquals(owner, window))
            window.Owner = owner;

        window.ShowActivated = MayActivate(owner);
        window.Show();
    }

    /// <summary>Request application shutdown.</summary>
    public void Shutdown() => Application.Current?.Shutdown();

    /// <summary>
    /// Whether a dialog may take activation: only when the application already has it.
    /// </summary>
    /// <remarks>
    /// A dialog that yanks the foreground window jumps in front of whatever the user is doing — even
    /// when the application is in the background. Only activating while the owner is active keeps the
    /// behaviour right for the user and for the UI tests, where the owner is deliberately inactive.
    /// </remarks>
    private static bool MayActivate(Window? owner) => owner?.IsActive == true;

    private static Window? GetMainWindow() => Application.Current?.MainWindow;

    /// <summary>
    /// Creates the window for a ViewModel. Returns false (and logs) when no view is registered for the
    /// given ViewModel type.
    /// </summary>
    private bool TryCreateWindow(object viewModel, out Window window)
    {
        switch (viewModel)
        {
            case AboutViewModel:
                window = new AboutView();
                break;
            case DebugWindowViewModel debugVm:
                debugVm.CopyRequested = text =>
                {
                    try { Clipboard.SetText(text); }
                    catch (Exception ex) { _diagnostics?.LogWarning($"Clipboard copy failed: {ex.Message}"); }
                };
                debugVm.OpenLogFolderRequested = () =>
                {
                    try
                    {
                        string dir = System.IO.Path.Combine(AppContext.BaseDirectory, "logs");
                        System.IO.Directory.CreateDirectory(dir);
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = dir,
                            UseShellExecute = true,
                        });
                    }
                    catch (Exception ex) { _diagnostics?.LogWarning($"Open log folder failed: {ex.Message}"); }
                };
                debugVm.SaveLogRequested = text =>
                {
                    try
                    {
                        var dialog = new Microsoft.Win32.SaveFileDialog
                        {
                            Filter = "Log files (*.log;*.txt)|*.log;*.txt|All files (*.*)|*.*",
                            FileName = $"grblpilot-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.log",
                            InitialDirectory = System.IO.Path.Combine(AppContext.BaseDirectory, "logs"),
                        };
                        if (dialog.ShowDialog() != true)
                            return false;

                        System.IO.File.WriteAllText(dialog.FileName, text, System.Text.Encoding.UTF8);
                        return true;
                    }
                    catch (Exception ex)
                    {
                        _diagnostics?.LogWarning($"Save log failed: {ex.Message}");
                        return false;
                    }
                };
                window = Host(new DebugWindowView(), "dialog.debug",
                    Text("Window_DebugWindow", "Debug Window"), 900, 560);
                window.MinWidth = 600;
                window.MinHeight = 360;
                break;
            case ConnectionViewModel connectionVm:
                window = Host(new ConnectionView(), "dialog.connection",
                    Text("Window_ConnectionSettings", "Connection settings"), 460, 480);
                window.SizeToContent = SizeToContent.Height;
                window.MinHeight = 360;
                window.MaxHeight = SystemParameters.WorkArea.Height * 0.9;
                window.Loaded += (_, _) => connectionVm.StartDiscoveryPolling();
                window.Closed += (_, _) => connectionVm.StopDiscoveryPolling();
                break;
            case LanguageViewModel:
                window = Host(new LanguageView(), "dialog.language",
                    Text("Window_LanguageSettings", "Language settings"), 420, 200);
                break;
            case SettingsViewModel:
                // The controller's $$ settings: a two-pane layout (2-level category tree on the
                // left + id / name / value / unit / description table on the right).
                double settingsWidth = Math.Min(1640, SystemParameters.WorkArea.Width * 0.95);
                double settingsHeight = Math.Min(980, SystemParameters.WorkArea.Height * 0.94);
                window = Host(new SettingsView(), "dialog.settings",
                    Text("Settings_Title", "Controller settings"), settingsWidth, settingsHeight);
                window.MinWidth = 960;
                window.MinHeight = 640;
                break;
            case AppConfigViewModel:
                // Same two-pane layout as controller settings: category tree on the left,
                // selected section on the right.
                double appConfigWidth = Math.Min(1480, SystemParameters.WorkArea.Width * 0.94);
                double appConfigHeight = Math.Min(960, SystemParameters.WorkArea.Height * 0.94);
                window = Host(new AppConfigView(), "dialog.appConfig",
                    Text("App_ApplicationSettings", "Application settings"), appConfigWidth, appConfigHeight);
                window.MinWidth = 860;
                window.MinHeight = 560;
                break;
            case ToolChangePromptViewModel:
                // Small and to the point: the machine is standing still until this is answered.
                window = Host(new ToolChangePromptView(), "dialog.toolChange",
                    Text("Window_ToolChange", "Tool change"), 480, 240);
                break;
            case MacroEditorViewModel:
                // The macro editor: a list on the left, the selected macro's name and GCode on the
                // right, and the buttons that add, remove and save underneath.
                window = Host(new MacroManagerView(), "dialog.macroEditor",
                    Text("Window_MacroEditor", "Macro editor"), 780, 560);
                break;
            case ProbingViewModel:
                // The probing panel is one modal action, opened from the jog panel's own button. It
                // carries the jog panel beside the probe — the modal blocks the shell's one, and
                // positioning the head is part of the same setup step — so it is two widget columns
                // wide and as tall as the probing panel's pad, fields and result line.
                window = Host(new ProbingPanelView(), "dialog.probing",
                    Text("Menu_Probing", "Probing"), 680, 720);
                break;
            default:
            {
                string message = $"WindowService: no view is registered for '{viewModel.GetType().Name}'.";
#if DEBUG
                throw new InvalidOperationException(message);
#else
                window = null!;
                _diagnostics?.FatalError("Missing view registration", null, message);
                return false;
#endif
            }
        }

        if (viewModel is IClosableDialog closable)
        {
            var dialogWindow = window;
            closable.OnClose = () => dialogWindow.Close();
        }

        if (viewModel is IConfirmClose confirmClose)
            AttachUnsavedChangesPrompt(window, confirmClose);

        GlobalEscapeShortcut.Attach(
            window,
            _services?.GetService<JogViewModel>(),
            _services?.GetService<StatusViewModel>(),
            allowClose: true,
            _services?.GetService<JobViewModel>(),
            _services?.GetService<MDIViewModel>(),
            _services?.GetService<IControllerProtocol>());

        window.DataContext = viewModel;
        return true;
    }

    private void AttachUnsavedChangesPrompt(Window window, IConfirmClose confirmClose)
    {
        bool allowCloseWithoutPrompt = false;
        bool savingInProgress = false;

        window.Closing += async (_, args) =>
        {
            if (allowCloseWithoutPrompt || !confirmClose.HasUnsavedChanges)
                return;

            if (savingInProgress)
            {
                args.Cancel = true;
                return;
            }

            string title = Text("Settings_Unsaved_Title", "Unsaved changes");
            string message = Text("Settings_Unsaved_Message",
                "You have unsaved changes. Save them before closing?");
            string saveText = Text("Settings_Unsaved_Save", "Save");
            string discardText = Text("Settings_Unsaved_Discard", "Don't Save");
            string cancelText = Text("Common_Cancel", "Cancel");

            MessageBoxResult choice = ShowThreeButtonPrompt(window, title, message,
                saveText, discardText, cancelText);

            if (choice == MessageBoxResult.Cancel)
            {
                args.Cancel = true;
                return;
            }

            if (choice == MessageBoxResult.No)
            {
                confirmClose.DiscardChanges();
                allowCloseWithoutPrompt = true;
                return;
            }

            // Yes: cancel synchronous close while saving asynchronously, then close on success.
            args.Cancel = true;
            savingInProgress = true;
            try
            {
                bool saved = await confirmClose.SaveBeforeCloseAsync();
                if (saved)
                {
                    allowCloseWithoutPrompt = true;
                    window.Close();
                }
            }
            finally
            {
                savingInProgress = false;
            }
        };
    }

    private static MessageBoxResult ShowThreeButtonPrompt(
        Window owner,
        string title,
        string message,
        string saveText,
        string discardText,
        string cancelText)
    {
        MessageBoxResult result = MessageBoxResult.Cancel;

        var dialog = new Window
        {
            Owner = owner,
            Title = title,
            Width = 460,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Background = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(0x25, 0x25, 0x25)),
        };

        var root = new System.Windows.Controls.StackPanel { Margin = new Thickness(20) };
        root.Children.Add(new System.Windows.Controls.TextBlock
        {
            Text = message,
            FontSize = 17,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(0xE8, 0xE8, 0xE8)),
            Margin = new Thickness(0, 0, 0, 20),
        });

        var buttons = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
        };

        var saveButton = new System.Windows.Controls.Button
        {
            Content = saveText,
            MinWidth = 96,
            Height = 36,
            Margin = new Thickness(0, 0, 8, 0),
            IsDefault = true,
        };
        saveButton.Click += (_, _) => { result = MessageBoxResult.Yes; dialog.Close(); };

        var discardButton = new System.Windows.Controls.Button
        {
            Content = discardText,
            MinWidth = 104,
            Height = 36,
            Margin = new Thickness(0, 0, 8, 0),
        };
        discardButton.Click += (_, _) => { result = MessageBoxResult.No; dialog.Close(); };

        var cancelButton = new System.Windows.Controls.Button
        {
            Content = cancelText,
            MinWidth = 84,
            Height = 36,
            IsCancel = true,
        };
        cancelButton.Click += (_, _) => { result = MessageBoxResult.Cancel; dialog.Close(); };

        buttons.Children.Add(saveButton);
        buttons.Children.Add(discardButton);
        buttons.Children.Add(cancelButton);
        root.Children.Add(buttons);
        dialog.Content = root;

        _ = dialog.ShowDialog();
        return result;
    }

    /// <summary>
    /// Wraps a panel in a dialog window. <c>ShowInTaskbar=false</c> keeps an auxiliary window out of
    /// the taskbar, and the automation id is what the UI tests look the dialog up by.
    /// </summary>
    private static Window Host(UIElement content, string automationId, string title, double width,
                              double height)
    {
        var window = new Window
        {
            Content = content,
            Title = title,
            Width = width,
            Height = height,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };

        window.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "AppBackgroundBrush");
        window.SetResourceReference(System.Windows.Documents.TextElement.FontSizeProperty, "AppFontSizeBody");
        AutomationProperties.SetAutomationId(window, automationId);
        return window;
    }

    /// <summary>Localised text for a key; the fallback keeps the dialog usable without DI.</summary>
    private string Text(string key, string fallback) =>
        _localization?.GetString(key, fallback) ?? fallback;
}
