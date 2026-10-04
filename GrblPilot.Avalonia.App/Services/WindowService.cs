/*
 * WindowService.cs - part of ioSender App (Avalonia)
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using GrblPilot.Avalonia.App.Features.AppConfig;
using GrblPilot.Avalonia.App.Features.Connection;
using GrblPilot.Avalonia.App.Features.ToolWindows;
using GrblPilot.Avalonia.App.Shell;
using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Services;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Features.ToolWindows;

namespace GrblPilot.Avalonia.App.Services;

/// <summary>
/// Avalonia implementation of <see cref="IWindowService"/>.
/// Maps a ViewModel to its View and hosts it in a dialog or modeless window.
/// <para>
/// A ViewModel without a registered view is reported through
/// <see cref="IDiagnosticsService"/> and ignored instead of throwing on the UI thread,
/// so a missing registration degrades into "nothing happened" rather than a crash.
/// </para>
/// </summary>
public sealed class WindowService : IWindowService
{
    private readonly IDiagnosticsService? _diagnostics;
    private readonly ILocalizationService? _localization;

    public WindowService(
        IDiagnosticsService? diagnostics = null,
        ILocalizationService? localization = null)
    {
        _diagnostics = diagnostics;
        _localization = localization;
    }

    /// <summary>Show the view as a modal dialog owned by the main window.</summary>
    public Task ShowDialogAsync(object viewModel)
    {
        if (!TryCreateWindow(viewModel, out var window))
            return Task.CompletedTask;

        Window? owner = GetMainWindow();
        return owner is null || ReferenceEquals(owner, window)
            ? ShowModeless(window)
            : window.ShowDialog(owner);
    }

    /// <summary>Show the view in a modeless window.</summary>
    public void Show(object viewModel)
    {
        if (TryCreateWindow(viewModel, out var window))
            ShowModeless(window);
    }

    /// <summary>Request application shutdown.</summary>
    public void Shutdown()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    private static Task ShowModeless(Window window)
    {
        window.Show();
        return Task.CompletedTask;
    }

    private static Window? GetMainWindow() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.MainWindow
            : null;

    /// <summary>
    /// Creates the window for a ViewModel. Returns false (and logs) when no view is
    /// registered for the given ViewModel type.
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
                window = Host(new ConnectionView(), Text("Window_ConnectionSettings", "Connection Settings"), 460, 300);
                break;
            case LanguageViewModel:
                window = Host(new LanguageView(), Text("Window_LanguageSettings", "Language Settings"), 420, 200);
                break;
            case StepperCalibrationViewModel:
                window = Host(new StepperCalibrationView(), Text("Window_StepperCalibration", "Stepper calibration"), 460, 420);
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

    private static Window Host(Control content, string title, double width, double height) => new()
    {
        Content = content,
        Title = title,
        Width = width,
        Height = height,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
    };

    /// <summary>Localised text for a key; the fallback keeps the dialog usable without DI.</summary>
    private string Text(string key, string fallback) =>
        _localization?.GetString(key, fallback) ?? fallback;
}
