/*
 * NullWindowService.cs - part of ioSender UI library
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Diagnostics;

namespace GrblPilot.UI.Services;

/// <summary>
/// Safe default implementation that logs instead of opening windows.
/// Hosts that support dialogs register their own <see cref="IWindowService"/>
/// after calling <c>AddGrblPilotUI()</c> to replace this one.
/// </summary>
public sealed class NullWindowService : IWindowService
{
    private readonly IDiagnosticsService? _diagnostics;

    public NullWindowService(IDiagnosticsService? diagnostics = null)
    {
        _diagnostics = diagnostics;
    }

    public Task ShowDialogAsync(object viewModel)
    {
        _diagnostics?.LogWarning(
            $"WindowService: no dialog host registered; '{viewModel.GetType().Name}' was not shown.");
        return Task.CompletedTask;
    }

    public void Show(object viewModel)
    {
        _diagnostics?.LogWarning(
            $"WindowService: no window host registered; '{viewModel.GetType().Name}' was not shown.");
    }

    public void Shutdown()
    {
        _diagnostics?.LogWarning("WindowService: no host registered; shutdown request ignored.");
    }
}