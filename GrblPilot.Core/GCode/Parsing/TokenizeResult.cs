/*
 * TokenizeResult.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 *
 * Result of the first-pass tokenization of a single GCode line.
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

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Parsing;

/// <summary>
/// Result of the first-pass tokenization of a single GCode line.
/// Contains raw word values and flags before modal interpretation.
/// </summary>
public class TokenizeResult
{
    /// <summary>The raw letter-word values extracted from the line.</summary>
    public GCValues Values { get; init; } = new();

    /// <summary>Which letter-words were present.</summary>
    public WordFlags Flags { get; init; } = WordFlags.None;

    /// <summary>True if this line is a comment-only line.</summary>
    public bool IsComment { get; init; }

    /// <summary>Comment text (including parentheses), if any.</summary>
    public string? CommentText { get; init; }

    /// <summary>Error message if tokenization failed.</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>True if the line starts with '/' (block delete).</summary>
    public bool BlockDelete { get; init; }

    /// <summary>The modal groups activated by G/M codes in this block.</summary>
    public ModalGroups ModalGroups { get; init; }

    /// <summary>Axis flags derived from axis words present.</summary>
    public AxisFlags AxisWords { get; init; }

    /// <summary>IJK flags derived from I/J/K words present.</summary>
    public IJKFlags IJKWords { get; init; }

    // ── Convenience ──────────────────────────────────────────────

    public bool HasWord(WordFlags flag) => Flags.HasFlag(flag);
    /// <summary>
    /// The G and M words of the block, each paired with the modal group it was
    /// classified into and mapped to <see cref="Commands"/>. Several non-modal
    /// commands can share a group, so this is a list rather than one value per group.
    /// </summary>
    public List<(ModalGroups Group, Commands Command)> Words { get; init; } = new();

    public bool HasModalGroup(ModalGroups group) => ModalGroups.HasFlag(group);
}
