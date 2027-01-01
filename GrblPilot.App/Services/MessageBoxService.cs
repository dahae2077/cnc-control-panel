/*
 * MessageBoxService.cs - part of ioSender App (WPF)
 *
 * WPF implementation of IMessageBoxService: a small code-built dialog window.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GrblPilot.App.Controls;
using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Services;

namespace GrblPilot.App.Services;

/// <summary>
/// WPF implementation of <see cref="IMessageBoxService"/>. Shows an Aurora Focus popup built on
/// the shared <see cref="AuroraDialogOverlay"/> control inside a frameless transparent window, and
/// can be called from any thread. Button labels come from <see cref="ILocalizationService"/> so
/// they follow the selected language instead of hardcoding one culture.
/// </summary>
/// <remarks>
/// A custom window is used instead of <c>System.Windows.MessageBox</c> because
/// <see cref="ShowError"/> must not block its caller (the caller keeps running while the user reads
/// the message), because the labels have to be localised, and to match the Aurora Focus touch UI.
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
        };
        okButton.SetResourceReference(FrameworkElement.StyleProperty, "AuroraDialogPrimaryButtonPill");
        AutomationProperties.SetAutomationId(okButton, "overlay.confirm.ok");

        UIElement actions;
        Button? cancelButton = null;
        if (confirm)
        {
            cancelButton = new Button
            {
                Content = Text("Common_Cancel", "Cancel"),
            };
            cancelButton.SetResourceReference(FrameworkElement.StyleProperty, "AuroraDialogSecondaryButtonPill");
            AutomationProperties.SetAutomationId(cancelButton, "overlay.confirm.cancel");

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Grid.SetColumn(okButton, 0);
            Grid.SetColumn(cancelButton, 2);
            grid.Children.Add(okButton);
            grid.Children.Add(cancelButton);
            actions = grid;
        }
        else
        {
            actions = okButton;
        }

        var overlay = new AuroraDialogOverlay
        {
            DialogWidth = 580,
            Tone = confirm ? AuroraDialogTone.Aurora : AuroraDialogTone.Danger,
            Title = title,
            Description = message,
            ShowCloseButton = false,
            TitleAutomationId = "overlay.confirm.title",
            DescriptionAutomationId = "overlay.confirm.description",
            ActionsContent = actions,
        };
        AutomationProperties.SetAutomationId(overlay, "overlay.confirm");

        Window window = new()
        {
            Content = overlay,
            Title = title,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        window.SetResourceReference(System.Windows.Documents.TextElement.FontSizeProperty, "AppFontSizeBody");

        okButton.Click += (_, _) =>
        {
            accepted = true;
            window.Close();
        };
        if (cancelButton is not null)
            cancelButton.Click += (_, _) => window.Close();
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                window.Close();
            }
        };
        window.Closed += (_, _) => closed.TrySetResult();   // window chrome / Esc

        // Activate only when the application already has activation: a message box must not jump in
        // front of whatever the user is doing (the same rule as WindowService).
        Window? owner = GetOwner();
        window.ShowActivated = owner?.IsActive == true;

        if (owner is not null)
        {
            window.Owner = owner;
            AlignOverlayToOwner(window, owner);

            // AuroraDialogOverlay draws its own full-screen dimmed backdrop, so use BeginBlurOnly()
            // to enable the shared background blur without stacking a second dark veil.
            using (_modalState?.BeginBlurOnly())
                _ = window.ShowDialog();    // completion is signalled through Closed
        }
        else
        {
            window.Width = 760;
            window.Height = 460;
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            window.Show();
        }

        await closed.Task;
        return accepted;
    }

    private static void AlignOverlayToOwner(Window overlay, Window owner)
    {
        if (!owner.IsLoaded || !owner.IsVisible || owner.WindowState == WindowState.Minimized)
        {
            overlay.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            overlay.Width = Math.Min(1280, SystemParameters.WorkArea.Width * 0.9);
            overlay.Height = Math.Min(820, SystemParameters.WorkArea.Height * 0.9);
            return;
        }

        overlay.WindowStartupLocation = WindowStartupLocation.Manual;
        var source = PresentationSource.FromVisual(owner);
        if (source?.CompositionTarget is not null
            && owner.Content is FrameworkElement clientRoot
            && clientRoot.ActualWidth > 0
            && clientRoot.ActualHeight > 0)
        {
            Point topLeftDevice = clientRoot.PointToScreen(new Point(0, 0));
            Point topLeft = source.CompositionTarget.TransformFromDevice.Transform(topLeftDevice);
            overlay.Left = topLeft.X;
            overlay.Top = topLeft.Y;
            overlay.Width = clientRoot.ActualWidth;
            overlay.Height = clientRoot.ActualHeight;
        }
        else if (owner.WindowState == WindowState.Maximized)
        {
            Rect area = SystemParameters.WorkArea;
            overlay.Left = area.Left;
            overlay.Top = area.Top;
            overlay.Width = area.Width;
            overlay.Height = area.Height;
        }
        else
        {
            overlay.Left = owner.Left;
            overlay.Top = owner.Top;
            overlay.Width = owner.ActualWidth > 0 ? owner.ActualWidth : owner.Width;
            overlay.Height = owner.ActualHeight > 0 ? owner.ActualHeight : owner.Height;
        }
    }

    private static Window? GetOwner() => Application.Current?.MainWindow;

    /// <summary>Localised text for a key; the fallback keeps the dialog usable without DI.</summary>
    private string Text(string key, string fallback) =>
        _localization?.GetString(key, fallback) ?? fallback;
}
