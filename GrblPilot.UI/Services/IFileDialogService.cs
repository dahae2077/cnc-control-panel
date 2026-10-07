/*
 * IFileDialogService.cs - part of ioSender UI library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Services;

/// <summary>
/// Asks the operator for a file, through the UI framework's own dialog — the one thing a ViewModel
/// cannot do itself without knowing the framework.
/// </summary>
/// <remarks>
/// Implemented once per UI head (here, WPF) so a ViewModel that saves or opens its own file format
/// stays framework-agnostic. The headless composition registers <see cref="NullFileDialogService"/>,
/// which answers "the operator chose nothing", so a test can exercise a ViewModel's save and open
/// paths without a dialog and without a disk.
/// </remarks>
public interface IFileDialogService
{
    /// <summary>
    /// Asks for a file to read, or <c>null</c> when the operator cancels.
    /// </summary>
    /// <param name="title">The dialog's title, in the operator's language.</param>
    /// <param name="filter">The file filter, in the framework's own syntax.</param>
    string? OpenFile(string title, string filter);

    /// <summary>
    /// Asks where to write a file, or <c>null</c> when the operator cancels.
    /// </summary>
    /// <param name="title">The dialog's title, in the operator's language.</param>
    /// <param name="filter">The file filter, in the framework's own syntax.</param>
    /// <param name="suggestedName">The name to offer the operator first.</param>
    string? SaveFile(string title, string filter, string suggestedName);
}
