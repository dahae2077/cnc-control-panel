/*
 * IWindowService.cs - part of ioSender UI library
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Services;

/// <summary>
/// Shows auxiliary windows (dialogs) for a ViewModel.
/// Implemented once per UI framework (Avalonia / WPF) so that ViewModels stay
/// framework-agnostic and code-behind keeps no business logic.
/// </summary>
public interface IWindowService
{
    /// <summary>
    /// Show <paramref name="viewModel"/> as a modal dialog and return when it closes.
    /// </summary>
    Task ShowDialogAsync(object viewModel);

    /// <summary>
    /// Show <paramref name="viewModel"/> in a modeless window.
    /// </summary>
    void Show(object viewModel);

    /// <summary>
    /// Request application shutdown (equivalent to closing the main window).
    /// </summary>
    void Shutdown();
}