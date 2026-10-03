/*
 * IUiDispatcher.cs - part of ioSender UI library
 *
 * v0.01 / 2026-10-04 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Services;

/// <summary>
/// Runs work on the UI thread.
/// </summary>
/// <remarks>
/// ViewModels must not touch bound state from a worker thread, and some of them are driven from
/// one: the job runner reports completed lines from its streaming task, and the viewer builds
/// geometry in the background. Implemented per UI framework so that ViewModels stay
/// framework-agnostic.
/// </remarks>
public interface IUiDispatcher
{
    /// <summary>Queue <paramref name="action"/> to run on the UI thread.</summary>
    void Post(Action action);
}

/// <summary>
/// Dispatcher used when no UI framework has registered one (unit tests, headless services):
/// the action runs straight away on the calling thread.
/// </summary>
public sealed class ImmediateUiDispatcher : IUiDispatcher
{
    /// <inheritdoc/>
    public void Post(Action action) => action();
}
