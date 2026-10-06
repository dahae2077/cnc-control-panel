/*
 * MessageBoxService.cs - part of ioSender App (WPF)
 *
 * WPF implementation of IMessageBoxService: a small code-built dialog window.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Services;

namespace GrblPilot.Wpf.App.Services;

/// <summary>
/// WPF implementation of <see cref="IMessageBoxService"/>. Shows a small dialog window built in code
/// (no XAML dependency) and can be called from any thread. Button labels come from
/// <see cref="ILocalizationService"/> so they follow the selected language instead of hardcoding one
/// culture.
/// </summary>
/// <remarks>
/// A code-built window is used instead of <c>System.Windows.MessageBox</c> because
/// <see cref="ShowError"/> must not block its caller (the caller keeps running while the user reads
/// the message) and because the labels have to be localised.
/// </remarks>
public class MessageBoxService : IMessageBoxService
{
    private readonly ILocalizationService? _localization;
    private readonly IModalState? _modalState;

    public MessageBoxService(ILocalizationService? localization = null, IModalState? modalState = null)
    {
        _localization = localization;
        _modalState = modalState;
    }

    /// <inheritdoc />
    public void ShowError(string title, string message)
    {
        // Fire and forget: the caller keeps running while the user reads the message.
        _ = ShowAsync(title, message, confirm: false);
    }

    /// <inheritdoc />
    public async Task<bool> ConfirmAsync(string title, string message) =>
        await ShowAsync(title, message, confirm: true);

    private async Task<bool> ShowAsync(string title, string message, bool confirm)
    {
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
            return await ShowOnUiThreadAsync(title, message, confirm);

        // Marshal to the UI thread and hand the result back to the caller. The DispatcherOperation is
        // discarded on purpose: the dialog's outcome travels through 'posted', not through the queue.
        var posted = new TaskCompletionSource<bool>();
        _ = dispatcher.BeginInvoke(new Action(() => PostResult(posted, title, message, confirm)));
        return await posted.Task;
    }

    /// <summary>
    /// Runs the dialog on the UI thread and forwards its result to <paramref name="posted"/>.
    /// Deliberately <c>async void</c>: the dispatcher queue takes an <c>Action</c>, and every outcome
    /// (result or exception) is funnelled into <paramref name="posted"/>, so nothing escapes.
    /// </summary>
    private async void PostResult(TaskCompletionSource<bool> posted, string title, string message,
                                 bool confirm)
    {
        try
        {
            posted.TrySetResult(await ShowOnUiThreadAsync(title, message, confirm));
        }
        catch (Exception ex)
        {
            posted.TrySetException(ex);
        }
    }

    private async Task<bool> ShowOnUiThreadAsync(string title, string message, bool confirm)
    {
        var accepted = false;
        var closed = new TaskCompletionSource();

        var okButton = new Button
        {
            Content = Text("Common_Ok", "OK"),
            Width = 84,
        };
        okButton.Click += (_, _) =>
        {
            accepted = true;
            closed.TrySetResult();
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0),
        };

        if (confirm)
        {
            var cancelButton = new Button
            {
                Content = Text("Common_Cancel", "Cancel"),
                Width = 84,
                Margin = new Thickness(0, 0, 8, 0),
            };
            cancelButton.Click += (_, _) => closed.TrySetResult();
            buttons.Children.Add(cancelButton);
        }

        buttons.Children.Add(okButton);

        Window window = BuildWindow(title, message, buttons);
        window.Closed += (_, _) => closed.TrySetResult();   // window chrome / Esc

        // Activate only when the application already has activation: a message box must not jump in
        // front of whatever the user is doing (the same rule as WindowService, design §6.4).
        window.ShowActivated = GetOwner()?.IsActive == true;

        if (GetOwner() is { } owner)
        {
            window.Owner = owner;

            // A message box is a modal window too, so the main window dims while it is up (the same
            // veil the settings dialogs raise — IModalState counts them all).
            using (_modalState?.Begin())
                _ = window.ShowDialog();    // completion is signalled through Closed
        }
        else
        {
            window.Show();
        }

        await closed.Task;
        return accepted;
    }

    /// <summary>Builds the dialog window; buttons carry the close behaviour.</summary>
    private static Window BuildWindow(string title, string message, UIElement buttons)
    {
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 380,
        });
        panel.Children.Add(buttons);

        return new Window
        {
            Title = title,
            Width = 420,
            Height = 200,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = panel,
        };
    }

    private static Window? GetOwner() => Application.Current?.MainWindow;

    /// <summary>Localised text for a key; the fallback keeps the dialog usable without DI.</summary>
    private string Text(string key, string fallback) =>
        _localization?.GetString(key, fallback) ?? fallback;
}
