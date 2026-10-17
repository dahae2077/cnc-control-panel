/*
 * LatheCommandResult.cs - part of ioSender Core library
 *
 * What a spoken line came to: a step, or the reason there is none.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// The step a line asked for, or the reason it could not be read.
/// </summary>
/// <remarks>
/// One record for either outcome, so the console reads a line in one call and either says the step
/// back (<see cref="ILatheNarrator"/>) or says why it did not understand.
/// </remarks>
public sealed record LatheCommandResult
{
    /// <summary>The step the line asked for, or <c>null</c> when it could not be read.</summary>
    public LatheStep? Step { get; init; }

    /// <summary>Why there is no step, or <see cref="LatheCommandError.None"/>.</summary>
    public LatheCommandError Error { get; init; }

    /// <summary>Whether the line was read.</summary>
    public bool IsValid => Step is not null;

    /// <summary>The line was read into <paramref name="step"/>.</summary>
    public static LatheCommandResult Valid(LatheStep step) => new() { Step = step };

    /// <summary>The line could not be read, for the given reason.</summary>
    public static LatheCommandResult Invalid(LatheCommandError error) =>
        new() { Error = error == LatheCommandError.None ? LatheCommandError.UnknownWord : error };
}
