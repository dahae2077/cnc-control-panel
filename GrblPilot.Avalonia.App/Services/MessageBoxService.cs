/*
 * MessageBoxService.cs - part of ioSender App (Avalonia)
 *
 * Avalonia implementation of IMessageBoxService using a simple popup window.
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Services;

namespace GrblPilot.Avalonia.App.Services;

/// <summary>
/// Avalonia implementation of <see cref="IMessageBoxService"/>. Shows a small dialog
/// window built in code (no XAML dependency) and can be called from any thread. Button
/// labels come from <see cref="ILocalizationService"/> so they follow the selected
/// language instead of hardcoding one culture.
/// </summary>
public class MessageBoxService : IMessageBoxService
{
    private readonly ILocalizationService? _localization;

    public MessageBoxService(ILocalizationService? localization = null)
    {
        _localization = localization;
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
        if (Dispatcher.UIThread.CheckAccess())
            return await ShowOnUiThreadAsync(title, message, confirm);

        // Marshal to the UI thread and hand the result back to the caller.
        var posted = new TaskCompletionSource<bool>();
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                posted.TrySetResult(await ShowOnUiThreadAsync(title, message, confirm));
            }
            catch (Exception ex)
            {
                posted.TrySetException(ex);
            }
        });
        return await posted.Task;
    }

    private async Task<bool> ShowOnUiThreadAsync(string title, string message, bool confirm)
    {
        var accepted = false;
        var closed = new TaskCompletionSource();

        var okButton = new Button
        {
            Content = Text("Common_Ok", "OK"),
            Width = 84,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        okButton.Click += (_, _) =>
        {
            accepted = true;
            closed.TrySetResult();
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { okButton },
        };

        if (confirm)
        {
            var cancelButton = new Button
            {
                Content = Text("Common_Cancel", "Cancel"),
                Width = 84,
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            cancelButton.Click += (_, _) => closed.TrySetResult();
            buttons.Children.Insert(0, cancelButton);
        }

        var window = BuildWindow(title, message, buttons);
        window.Closed += (_, _) => closed.TrySetResult(); // window chrome / Esc

        if (GetOwner() is { } owner)
            _ = window.ShowDialog(owner); // completion is signalled through Closed
        else
            window.Show();

        await closed.Task;
        return accepted;
    }

    /// <summary>Builds the dialog window; buttons carry the close behaviour.</summary>
    private static Window BuildWindow(string title, string message, Control buttons) => new()
    {
        Title = title,
        Width = 420,
        Height = 200,
        ShowInTaskbar = false,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children =
            {
                new TextBlock
                {
                    Text = message,
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 380,
                },
                buttons,
            },
        },
    };

    private static Window? GetOwner() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.MainWindow
            : null;

    /// <summary>Localised text for a key; the fallback keeps the dialog usable without DI.</summary>
    private string Text(string key, string fallback) =>
        _localization?.GetString(key, fallback) ?? fallback;
}
