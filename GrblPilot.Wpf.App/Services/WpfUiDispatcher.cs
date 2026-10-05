/*
 * WpfUiDispatcher.cs - part of ioSender App (WPF)
 *
 * WPF implementation of IUiDispatcher: marshal work onto the dispatcher thread.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Threading;
using GrblPilot.UI.Services;

namespace GrblPilot.Wpf.App.Services;

/// <summary>
/// WPF implementation of <see cref="IUiDispatcher"/>.
/// </summary>
/// <remarks>
/// Work is always <i>queued</i> (<see cref="Dispatcher.BeginInvoke(Delegate, object[])"/>), never run
/// inline on the UI thread: the callers are worker threads (job streaming, the viewer's geometry
/// build) and a re-entrant jump into a job completion would break their ordering assumptions.
/// Without an application (unit tests, headless services) there is no UI thread to marshal to, so
/// the action runs on the calling thread — the same contract as <see cref="ImmediateUiDispatcher"/>.
/// </remarks>
public sealed class WpfUiDispatcher : IUiDispatcher
{
    /// <inheritdoc />
    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            action();
            return;
        }

        dispatcher.BeginInvoke(action);
    }
}
