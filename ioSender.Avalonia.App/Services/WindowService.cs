/*
 * WindowService.cs - part of ioSender App (Avalonia)
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using ioSender.Avalonia.App.Views;
using ioSender.UI.Services;
using ioSender.UI.ViewModels;

namespace ioSender.Avalonia.App.Services;

/// <summary>
/// Avalonia implementation of <see cref="IWindowService"/>.
/// Maps a ViewModel to its View and hosts it in a dialog or modeless window.
/// </summary>
public sealed class WindowService : IWindowService
{
    /// <summary>Show the view as a modal dialog owned by the main window.</summary>
    public Task ShowDialogAsync(object viewModel)
    {
        Window window = CreateWindow(viewModel);
        Window? owner = GetMainWindow();

        return owner is null || ReferenceEquals(owner, window)
            ? ShowModeless(window)
            : window.ShowDialog(owner);
    }

    /// <summary>Show the view in a modeless window.</summary>
    public void Show(object viewModel) => ShowModeless(CreateWindow(viewModel));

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

    private static Window CreateWindow(object viewModel)
    {
        Window window = viewModel switch
        {
            AboutViewModel            => new AboutView(),
            ErrorsAndAlarmsViewModel  => new ErrorsAndAlarmsView(),
            ConnectionViewModel       => Host(new ConnectionView(), "연결 설정", 460, 300),
            LanguageViewModel         => Host(new LanguageView(), "언어 설정", 420, 200),
            _ => throw new NotSupportedException(
                     $"No view is registered for '{viewModel.GetType().Name}'.")
        };

        if (viewModel is IClosableDialog closable)
            closable.OnClose = () => window.Close();

        window.DataContext = viewModel;
        return window;
    }

    private static Window Host(Control content, string title, double width, double height) => new()
    {
        Content = content,
        Title = title,
        Width = width,
        Height = height,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
    };
}