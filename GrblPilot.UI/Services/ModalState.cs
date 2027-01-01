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
    private int _veilOpen;

    /// <inheritdoc />
    public bool IsModalOpen => _open > 0;

    /// <inheritdoc />
    public bool IsModalVeilVisible => _veilOpen > 0;

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public IDisposable Begin() => Enter(withVeil: true);

    /// <inheritdoc />
    public IDisposable BeginBlurOnly() => Enter(withVeil: false);

    private IDisposable Enter(bool withVeil)
    {
        bool changed = false;
        if (++_open == 1)
            changed = true;
        if (withVeil && ++_veilOpen == 1)
            changed = true;

        if (changed)
            Changed?.Invoke(this, EventArgs.Empty);

        return new Token(this, withVeil);
    }

    private void End(bool withVeil)
    {
        bool changed = false;
        if (_open > 0 && --_open == 0)
            changed = true;
        if (withVeil && _veilOpen > 0 && --_veilOpen == 0)
            changed = true;

        if (changed)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    private sealed class Token(ModalState owner, bool withVeil) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            owner.End(withVeil);
        }
    }
}
