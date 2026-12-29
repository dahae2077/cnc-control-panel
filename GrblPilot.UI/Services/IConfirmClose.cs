/*
 * IConfirmClose.cs - part of GrblPilot UI library
 *
 * A dialog ViewModel that tracks unsaved edits and asks the operator before discarding them.
 */

namespace GrblPilot.UI.Services;

/// <summary>
/// Implemented by dialog ViewModels that require explicit confirmation when the operator closes
/// the window with unsaved modifications.
/// </summary>
public interface IConfirmClose
{
    /// <summary>True when there are pending modifications that have not been saved.</summary>
    bool HasUnsavedChanges { get; }

    /// <summary>
    /// Attempts to save pending changes before closing.
    /// Returns <c>true</c> if saving succeeded and the dialog may close.
    /// </summary>
    Task<bool> SaveBeforeCloseAsync();

    /// <summary>Discards all pending modifications so no unsaved value lingers.</summary>
    void DiscardChanges();
}
