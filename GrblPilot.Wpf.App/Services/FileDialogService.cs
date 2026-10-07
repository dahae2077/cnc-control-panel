/*
 * FileDialogService.cs - part of ioSender App (WPF)
 *
 * The head's answer to "which file?" — the platform's own open and save dialogs.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.Services;
using Microsoft.Win32;

namespace GrblPilot.Wpf.App.Services;

/// <summary>
/// The WPF head's file dialogs, so a ViewModel that saves or opens its own format (the lathe console's
/// Korean script) never has to know a window exists.
/// </summary>
/// <remarks>
/// Both dialogs are modal to the operator, which is correct: choosing a file is the operator's own
/// decision, and the command that asked is what they just pressed. Nothing is read or written here —
/// the path travels back and the ViewModel does the file work, which is what keeps the file format
/// testable without a disk.
/// </remarks>
public sealed class FileDialogService : IFileDialogService
{
    /// <inheritdoc />
    public string? OpenFile(string title, string filter)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = filter,
            CheckFileExists = true,
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    /// <inheritdoc />
    public string? SaveFile(string title, string filter, string suggestedName)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            Filter = filter,
            FileName = suggestedName,
            OverwritePrompt = true,
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
