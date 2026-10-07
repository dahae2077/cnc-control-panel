/*
 * NullFileDialogService.cs - part of ioSender UI library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Services;

/// <summary>
/// A file dialog that never appears and never answers: the operator (or the test) chose nothing.
/// </summary>
/// <remarks>
/// The headless composition registers this so a ViewModel that saves or opens a file is harmless
/// without a window — the command runs, the dialog answers "nothing", and no file is touched.
/// </remarks>
public sealed class NullFileDialogService : IFileDialogService
{
    /// <inheritdoc />
    public string? OpenFile(string title, string filter) => null;

    /// <inheritdoc />
    public string? SaveFile(string title, string filter, string suggestedName) => null;
}
