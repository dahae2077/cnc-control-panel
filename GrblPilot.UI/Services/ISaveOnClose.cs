/*
 * ISaveOnClose.cs - part of ioSender UI library
 *
 * A dialog ViewModel whose values are persisted when the host closes the dialog.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Services;

/// <summary>
/// A ViewModel hosted in a dialog whose changes are written when the dialog closes. The settings
/// screen has no OK button — the operator changes a field and closes the window — so the host is the
/// one place that can turn "the dialog is gone" into "the values are saved".
/// </summary>
public interface ISaveOnClose
{
    /// <summary>Persist the current values. Called once, after the dialog has closed.</summary>
    void Save();
}
