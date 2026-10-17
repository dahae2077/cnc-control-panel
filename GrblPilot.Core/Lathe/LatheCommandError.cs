/*
 * LatheCommandError.cs - part of ioSender Core library
 *
 * Why a spoken line could not be read.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// Why a line could not be read into a step.
/// </summary>
/// <remarks>
/// The wording belongs to the console (it is localised there), so what travels from Core is the
/// reason alone — the same shape <see cref="LatheError"/> and <see cref="LatheScriptError"/> use.
/// </remarks>
public enum LatheCommandError
{
    /// <summary>The line was read.</summary>
    None,

    /// <summary>There was nothing to read.</summary>
    Empty,

    /// <summary>The first word is not one the console knows.</summary>
    UnknownWord,

    /// <summary>The word was known but the sizes it needs were not all there.</summary>
    MissingValue,
}
