/*
 * IModalState.cs - part of ioSender UI library
 *
 * Tracks open modal windows so the shell can dim the main window while one is up.
 *
 * v0.01 / 2026-10-06 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Services;

/// <summary>
/// How many modal windows are open, so the shell can dim the main window while one is up — the
/// visual half of modality.
/// </summary>
/// <remarks>
/// WPF already blocks input to the owner window while a modal is shown, but on a touch panel the
/// operator has to see <b>why</b> the panel stopped answering; a grey veil says so at arm's length.
/// Every host that shows a modal enters the state around the show and leaves it when the dialog
/// closes. Counting rather than a flag keeps nested modals honest: the veil goes away only when the
/// last one closes.
/// </remarks>
public interface IModalState
{
    /// <summary>
    /// Whether at least one modal window is currently open (including self-dimming overlays).
    /// Drives the shell's shared background blur.
    /// </summary>
    bool IsModalOpen { get; }

    /// <summary>
    /// Whether at least one modal window requiring the shell's dimming veil is currently open.
    /// False when only self-dimming overlays (e.g. Aurora popups) are up, avoiding double dimming.
    /// </summary>
    bool IsModalVeilVisible { get; }

    /// <summary>Raised when <see cref="IsModalOpen"/> or <see cref="IsModalVeilVisible"/> may have changed.</summary>
    event EventHandler? Changed;

    /// <summary>
    /// Marks a modal window as open with both background blur and the shell dimming veil.
    /// Dispose the returned token when it closes.
    /// </summary>
    IDisposable Begin();

    /// <summary>
    /// Marks a self-dimming modal overlay as open: requests the shell's shared background blur
    /// without raising the separate shell dimming veil. Dispose the returned token when it closes.
    /// </summary>
    IDisposable BeginBlurOnly();
}
