/*
 * ILatheLibrary.cs - part of ioSender Core library
 *
 * The two tables the console looks things up in: standard threads and material speeds.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// The thread table and the material table, and the lookups that read an operator's word into one.
/// </summary>
/// <remarks>
/// Neither table decides anything: a thread fills in a pitch the operator would otherwise look up, and
/// a material fills in speeds they would otherwise recall. Both are read by name, in any of the
/// spellings the shop uses (<c>M16</c>, <c>M16x1.5</c>, <c>16</c>; <c>알루미늄</c>, <c>AL</c>).
/// </remarks>
public interface ILatheLibrary
{
    /// <summary>The standard metric threads, coarse and the fine sizes a small lathe meets.</summary>
    IReadOnlyList<LatheThread> Threads { get; }

    /// <summary>The materials the console offers speeds for.</summary>
    IReadOnlyList<LatheMaterialPreset> Materials { get; }

    /// <summary>The thread a word names, or <c>null</c> when the table has no such size.</summary>
    /// <param name="text">A thread name, a diameter, or both — <c>M16</c>, <c>M16x1.5</c>, <c>16</c>.</param>
    LatheThread? FindThread(string text);

    /// <summary>The material a word names, or <c>null</c> when the table has no such grade.</summary>
    /// <param name="text">A material's name or one of its aliases — <c>알루미늄</c>, <c>AL</c>.</param>
    LatheMaterialPreset? FindMaterial(string text);
}
