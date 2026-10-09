/*
 * IMacroStore.cs - part of ioSender Core library
 *
 * Where the operator's macros are kept between runs.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

namespace GrblPilot.Core.Macros;

/// <summary>
/// The set of macros the operator has defined, remembered between runs.
/// </summary>
/// <remarks>
/// <para>
/// Two ViewModels work on the same set — the panel that runs a macro and the editor that writes one —
/// so the set is a contract rather than a file the panel opens for itself. That also lets the panel
/// be built and tested without a disk (the UI layer's default keeps the set in memory).
/// </para>
/// <para>
/// The macros the store hands out are the operator's own work: a caller that edits them and then
/// decides not to (the editor's cancel) must work on copies, because nothing here takes them back.
/// </para>
/// </remarks>
public interface IMacroStore
{
    /// <summary>
    /// The macros as they were last saved, in the order the operator put them in. Empty when nothing
    /// was ever saved, and when the stored set could not be read.
    /// </summary>
    IReadOnlyList<Macro> Load();

    /// <summary>
    /// Replace the stored set with <paramref name="macros"/>.
    /// </summary>
    /// <exception cref="Exception">
    /// Whatever the backing store throws when it cannot write. Whether the operator is told is the
    /// caller's decision — a panel has a line to say it on, a startup path does not.
    /// </exception>
    void Save(IReadOnlyList<Macro> macros);
}
