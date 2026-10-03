using Avalonia.Threading;
using GrblPilot.UI.Services;

namespace GrblPilot.Avalonia.App.Services;

/// <summary>
/// Runs work on Avalonia's UI thread.
/// </summary>
/// <remarks>
/// <see cref="Dispatcher.UIThread"/> executes the action inline when it is already on the UI
/// thread, so callers do not have to care where they are.
/// </remarks>
public sealed class AvaloniaUiDispatcher : IUiDispatcher
{
    /// <inheritdoc/>
    public void Post(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
            action();
        else
            Dispatcher.UIThread.Post(action);
    }
}
