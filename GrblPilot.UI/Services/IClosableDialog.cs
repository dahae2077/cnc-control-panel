/*
 * IClosableDialog.cs - part of ioSender UI library
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Services;

/// <summary>
/// A ViewModel hosted in a dialog that can request its own closure.
/// The hosting <see cref="IWindowService"/> assigns <see cref="OnClose"/>.
/// </summary>
public interface IClosableDialog
{
    /// <summary>Callback the host assigns; invoked when the dialog should close.</summary>
    Action? OnClose { get; set; }
}