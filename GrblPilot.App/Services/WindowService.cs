/*
 * WindowService.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Automation;
using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Features.Macros;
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

    public WindowService(
        IDiagnosticsService? diagnostics = null,
        ILocalizationService? localization = null,
        IModalState? modalState = null)
    {
        _diagnostics = diagnostics;
        _localization = localization;
        _modalState = modalState;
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
        if (!TryCreateWindow(viewModel, out var window))
            return;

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
            case ErrorsAndAlarmsViewModel:
                window = new ErrorsAndAlarmsView();
                break;
            case ConnectionViewModel:
                window = Host(new ConnectionView(), "dialog.connection",
                    Text("Window_ConnectionSettings", "Connection settings"), 460, 360);
                break;
            case LanguageViewModel:
                window = Host(new LanguageView(), "dialog.language",
                    Text("Window_LanguageSettings", "Language settings"), 420, 200);
                break;
            case StepperCalibrationViewModel:
                window = Host(new StepperCalibrationView(), "dialog.stepperCalibration",
                    Text("Window_StepperCalibration", "Stepper calibration"), 460, 420);
                break;
            case SettingsViewModel:
                // The controller's $$ settings: a wide list, so the dialog is wide enough for the
                // id / name / value / unit columns and the description beside them.
                window = Host(new SettingsView(), "dialog.settings",
                    Text("Settings_Title", "Controller settings"), 1000, 720);
                break;
            case AppConfigViewModel:
                window = Host(new AppConfigView(), "dialog.appConfig",
                    Text("App_ApplicationSettings", "Application settings"), 860, 640);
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
                window = null!;
                _diagnostics?.LogWarning(
                    $"WindowService: no view is registered for '{viewModel.GetType().Name}'.");
                return false;
        }

        if (viewModel is IClosableDialog closable)
        {
            var dialogWindow = window;
            closable.OnClose = () => dialogWindow.Close();
        }

        window.DataContext = viewModel;
        return true;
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

        AutomationProperties.SetAutomationId(window, automationId);
        return window;
    }

    /// <summary>Localised text for a key; the fallback keeps the dialog usable without DI.</summary>
    private string Text(string key, string fallback) =>
        _localization?.GetString(key, fallback) ?? fallback;
}
