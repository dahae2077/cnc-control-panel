/*
 * InMemoryMacroStore.cs - part of ioSender Core library
 *
 * The macro set kept in memory: what a head without a disk gets.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

namespace GrblPilot.Core.Macros;

/// <summary>
/// A macro set that lives only in memory. Registered as the UI layer's default, so a headless
/// composition still has a working panel and editor (what is saved lasts as long as the app does).
/// </summary>
public sealed class InMemoryMacroStore : IMacroStore
{
    private readonly List<Macro> _macros = [];

    /// <summary>A store that already holds <paramref name="macros"/> — what a test starts from.</summary>
    public static InMemoryMacroStore Holding(params Macro[] macros)
    {
        var store = new InMemoryMacroStore();
        store.Save(macros);
        return store;
    }

    /// <inheritdoc />
    public IReadOnlyList<Macro> Load() => [.. _macros];

    /// <inheritdoc />
    public void Save(IReadOnlyList<Macro> macros)
    {
        _macros.Clear();
        _macros.AddRange(macros);
    }
}
