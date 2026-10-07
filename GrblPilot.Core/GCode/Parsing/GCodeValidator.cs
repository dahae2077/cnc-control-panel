/*
 * GCodeValidator.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 *
 * Derived from CNC Core GCodeParser.cs validation logic.
 */

/*
Copyright (c) 2019-2026, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using GrblPilot.Core.GCode;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Parsing;

/// <summary>
/// Result of validating a tokenized GCode block.
/// </summary>
public class ValidationResult
{
    /// <summary>True if the block passes all validation checks.</summary>
    public bool IsValid { get; init; } = true;

    /// <summary>Error message if validation failed.</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>
    /// The primary command identified in this block, if any.
    /// This is set by the parser after full interpretation.
    /// </summary>
    public Commands Command { get; init; } = Commands.Undefined;
}

/// <summary>
/// Validates tokenized GCode blocks against modal state and
/// semantic rules before they are converted to tokens.
///
/// Checks include:
/// - Modal group conflicts (two commands from the same modal group)
/// - Repeated words in the same block
/// - Missing required parameters for specific commands
/// </summary>
public class GCodeValidator
{
    /// <summary>
    /// Validate a tokenized block against the current modal state.
    /// </summary>
    /// <param name="values">The raw word values.</param>
    /// <param name="flags">Which words were present.</param>
    /// <param name="modalState">Current modal state for context.</param>
    /// <returns>A <see cref="ValidationResult"/> indicating success or failure.</returns>
    public ValidationResult Validate(GCValues values, WordFlags flags, GCodeModalState modalState)
    {
        // Most validation is already done during tokenization
        // (modal group conflicts, repeated words).
        //
        // Additional semantic checks can be added here:
        // - G1 without feed rate
        // - G2/G3 without I/J/K or R
        // - G4 without P
        // - M6 without T
        // etc.

        return new ValidationResult { IsValid = true };
    }

    /// <summary>
    /// Check whether <paramref name="group"/> conflicts with any group
    /// already seen in <paramref name="groupsSeen"/>.
    /// </summary>
    public static bool HasConflict(ModalGroups groupsSeen, ModalGroups group)
    {
        return groupsSeen.HasFlag(group);
    }

    /// <summary>
    /// Validate that required words are present for a specific command.
    /// </summary>
    /// <param name="command">The command to validate.</param>
    /// <param name="flags">Words present in the block.</param>
    /// <param name="errorMessage">Receives the error message if validation fails.</param>
    /// <returns>True if all required words are present.</returns>
    public static bool ValidateRequiredWords(Commands command, WordFlags flags, out string? errorMessage)
    {
        errorMessage = null;

        switch (command)
        {
            case Commands.G4:
                if (!flags.HasFlag(WordFlags.P))
                {
                    errorMessage = "G4 requires a P word (dwell time)";
                    return false;
                }
                break;

            case Commands.G76:
                if (!flags.HasFlag(WordFlags.P))
                {
                    errorMessage = "G76 requires a P word (thread pitch)";
                    return false;
                }
                if (!flags.HasFlag(WordFlags.I))
                {
                    errorMessage = "G76 requires an I word (thread depth)";
                    return false;
                }
                if (!flags.HasFlag(WordFlags.J))
                {
                    errorMessage = "G76 requires a J word (initial depth)";
                    return false;
                }
                if (!flags.HasFlag(WordFlags.K))
                {
                    errorMessage = "G76 requires a K word (full depth)";
                    return false;
                }
                break;

            case Commands.G5:
                if (!flags.HasFlag(WordFlags.P) || !flags.HasFlag(WordFlags.Q))
                {
                    errorMessage = "G5 requires P and Q words";
                    return false;
                }
                break;

            case Commands.G5_1:
                if (!flags.HasFlag(WordFlags.I) || !flags.HasFlag(WordFlags.J))
                {
                    errorMessage = "G5.1 requires I and J words";
                    return false;
                }
                break;

            case Commands.G65:
                if (!flags.HasFlag(WordFlags.P))
                {
                    errorMessage = "G65 requires a P word (macro number)";
                    return false;
                }
                break;

            case Commands.G2:
            case Commands.G3:
                if (!flags.HasFlag(WordFlags.R) &&
                    !(flags.HasFlag(WordFlags.I) || flags.HasFlag(WordFlags.J) || flags.HasFlag(WordFlags.K)))
                {
                    errorMessage = "Arc requires R or at least one of I, J, K";
                    return false;
                }
                break;
        }

        return true;
    }
}
