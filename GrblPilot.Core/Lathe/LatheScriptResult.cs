/*
 * LatheScriptResult.cs - part of ioSender Core library
 *
 * What reading a lathe script gave back: the sequence, or the lines it could not make sense of.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// Why a line of a lathe script could not be read.
/// </summary>
/// <remarks>
/// A code rather than a sentence: the wording belongs to the ViewModel (the strings are localised
/// there), so what travels from Core is the reason alone — the same rule <see cref="LatheError"/>
/// follows.
/// </remarks>
public enum LatheScriptError
{
    /// <summary>The line was read.</summary>
    None,

    /// <summary>The line named a step the reader does not know ("단면" and friends).</summary>
    UnknownStep,

    /// <summary>The line named a setting the reader does not know.</summary>
    UnknownSetting,

    /// <summary>A value the step reads was missing (a facing step with no depth).</summary>
    MissingValue,

    /// <summary>A value was there but was not a number.</summary>
    BadNumber,
}

/// <summary>One line the reader could not make sense of, and why — reported by line number.</summary>
public sealed record LatheScriptIssue(int Line, LatheScriptError Error);

/// <summary>
/// The outcome of reading a lathe script: the sequence it described, or the lines that stopped it.
/// </summary>
/// <remarks>
/// Reading stops at the first bad line so the issues are the whole story of one mistake rather than a
/// cascade, and a script with any issue comes back with <b>no</b> sequence — the console shows the
/// reason instead of loading half a program.
/// </remarks>
public sealed record LatheScriptResult
{
    /// <summary>The sequence the script described, or <c>null</c> when it could not be read.</summary>
    public LatheSequence? Sequence { get; init; }

    /// <summary>The lines that could not be read, in the order they were met.</summary>
    public IReadOnlyList<LatheScriptIssue> Issues { get; init; } = [];

    /// <summary>Whether the script was read.</summary>
    public bool Ok => Sequence is not null && Issues.Count == 0;

    /// <summary>A script that was read.</summary>
    public static LatheScriptResult Valid(LatheSequence sequence) => new() { Sequence = sequence };

    /// <summary>A script that could not be read, and where it stopped.</summary>
    public static LatheScriptResult Invalid(params LatheScriptIssue[] issues) => new() { Issues = issues };
}
