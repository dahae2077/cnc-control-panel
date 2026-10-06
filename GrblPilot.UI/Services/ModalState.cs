/*
 * ModalState.cs - part of ioSender UI library
 *
 * Default IModalState: a modal counter the shell mirrors into a bindable flag.
 *
 * v0.01 / 2026-10-06 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Services;

/// <summary>
/// Default <see cref="IModalState"/>: counts the open modals.
/// </summary>
/// <remarks>
/// A modal is shown from the UI thread — a <c>ShowDialog</c> cannot run anywhere else — and the shell
/// reads the count back on the same thread, so the counter needs no lock.
/// </remarks>
public sealed class ModalState : IModalState
{
    private int _open;

    /// <inheritdoc />
    public bool IsModalOpen => _open > 0;

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public IDisposable Begin()
    {
        _open++;

        // Only the transition matters: the second of two nested modals is no more "open" than the
        // first, and re-raising would just re-run the shell's binding work.
        if (_open == 1)
            Changed?.Invoke(this, EventArgs.Empty);

        return new Token(this);
    }

    private void End()
    {
        if (_open > 0 && --_open == 0)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    private sealed class Token(ModalState owner) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            owner.End();
        }
    }
}
