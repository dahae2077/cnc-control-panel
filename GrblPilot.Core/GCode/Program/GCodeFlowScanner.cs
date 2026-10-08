/*
 * GCodeFlowScanner.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

/*
BSD 3-Clause License

Copyright (c) 2017-2026, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GrblPilot.Core.GCode.Program;

/// <summary>
/// What the flow of a program is: what each line does, which lines close what, which branch follows
/// which, and where the body of each subroutine begins and ends.
/// </summary>
internal sealed class GCodeFlowMap
{
    private readonly int[] _end;
    private readonly int[] _next;
    private readonly Dictionary<int, (int Start, int End)> _subroutines = new();

    public GCodeFlowMap(int lineCount)
    {
        Markers = new GCodeFlowMarker[lineCount];
        _end = new int[lineCount];
        _next = new int[lineCount];

        System.Array.Fill(_end, -1);
        System.Array.Fill(_next, -1);
    }

    /// <summary>How each line of the program reads, by line index.</summary>
    public GCodeFlowMarker[] Markers { get; }

    /// <summary>What could not be paired or expanded.</summary>
    public List<GCodeFlowIssue> Issues { get; } = new();

    /// <summary>Record that <paramref name="opener"/> is closed by <paramref name="end"/>.</summary>
    public void Pair(int opener, int end) => _end[opener] = end;

    /// <summary>The line that closes the construct opened at <paramref name="line"/>, or null.</summary>
    public int? EndOf(int line) =>
        line >= 0 && line < _end.Length && _end[line] >= 0 ? _end[line] : null;

    /// <summary>Record the branch that follows <paramref name="branch"/> in a conditional.</summary>
    public void Follows(int branch, int next) => _next[branch] = next;

    /// <summary>The line a conditional continues at when its branch is not taken.</summary>
    /// <param name="branch">The if/elseif/else line being decided.</param>
    /// <param name="end">The conditional's endif, used when no branch follows.</param>
    public int FollowsOf(int branch, int end) => _next[branch] >= 0 ? _next[branch] : end + 1;

    /// <summary>Record where the body of the subroutine with this label starts and ends.</summary>
    public void AddSubroutine(int label, int start, int end) => _subroutines[label] = (start, end);

    /// <summary>The body of the subroutine a call names.</summary>
    /// <param name="label">Label from the call's P word (or its O word).</param>
    /// <param name="start">First line of the body.</param>
    /// <param name="end">Line that returns from the body.</param>
    public bool Subroutine(int label, out int start, out int end)
    {
        if (_subroutines.TryGetValue(label, out (int Start, int End) body))
        {
            start = body.Start;
            end = body.End;
            return true;
        }

        start = -1;
        end = -1;
        return false;
    }
}

/// <summary>
/// Reads the flow of a program out of its text: which line opens a subroutine, a loop or a
/// conditional, which line closes it, and where each subroutine's body begins and ends.
/// </summary>
/// <remarks>
/// <para>
/// Text rather than tokens, because the pairings have to be known before the program can be walked:
/// a call jumps forward to a body written further down, and a loop jumps back to its own line. The
/// walk itself then parses the blocks in execution order, so modal state and parameters follow the run.
/// </para>
/// <para>
/// The dialect read here is the O-word one (<c>O100 sub … O100 endsub</c>, <c>while</c>/<c>endwhile</c>,
/// <c>if</c>/<c>elseif</c>/<c>else</c>/<c>endif</c>, <c>repeat</c>/<c>endrepeat</c>, <c>call</c>/
/// <c>return</c>) together with the <c>M98 P… L…</c> / <c>M99</c> calls. Anything else the flow words
/// can say — DO/END, GOTO, BREAK, CONTINUE, ALARM, ERROR, M97 — is reported as unsupported rather than
/// guessed at.
/// </para>
/// </remarks>
internal static class GCodeFlowScanner
{
    /// <summary>Read every line of a program and pair its constructs up.</summary>
    public static GCodeFlowMap Scan(IReadOnlyList<string> lines)
    {
        var map = new GCodeFlowMap(lines.Count);

        for (int line = 0; line < lines.Count; line++)
        {
            map.Markers[line] = Classify(lines[line]);

            // A flow word this build does not expand is reported once, where it is written: a
            // definition that is never called still says the program uses it.
            if (map.Markers[line].Kind == GCodeFlowKind.Unsupported)
                map.Issues.Add(new GCodeFlowIssue(GCodeFlowProblem.UnsupportedKeyword, line));
        }

        PairBlocks(map);
        PairConditionals(map);
        FindSubroutines(map);

        return map;
    }

    /// <summary>Pair the constructs that open and close in the same shape.</summary>
    private static void PairBlocks(GCodeFlowMap map)
    {
        var open = new Stack<int>();

        for (int line = 0; line < map.Markers.Length; line++)
        {
            GCodeFlowKind kind = map.Markers[line].Kind;

            if (kind is GCodeFlowKind.Sub or GCodeFlowKind.While or GCodeFlowKind.Repeat)
            {
                open.Push(line);
                continue;
            }

            if (kind is not (GCodeFlowKind.EndSub or GCodeFlowKind.EndWhile or GCodeFlowKind.EndRepeat))
                continue;

            if (open.Count == 0 || !Closes(map.Markers[open.Peek()].Kind, kind))
            {
                map.Issues.Add(new GCodeFlowIssue(GCodeFlowProblem.UnmatchedControlWord, line));
                continue;
            }

            map.Pair(open.Pop(), line);
        }

        while (open.Count > 0)
            map.Issues.Add(new GCodeFlowIssue(GCodeFlowProblem.UnmatchedControlWord, open.Pop()));
    }

    /// <summary>
    /// Pair each conditional with its <c>endif</c> and record which branch follows which, so a
    /// condition that is not met can jump to the next one instead of running the branch it skips.
    /// </summary>
    private static void PairConditionals(GCodeFlowMap map)
    {
        var consumed = new HashSet<int>();

        for (int line = 0; line < map.Markers.Length; line++)
        {
            if (map.Markers[line].Kind != GCodeFlowKind.If)
                continue;

            var branches = new List<int> { line };
            int depth = 1;
            int end = -1;

            for (int scan = line + 1; scan < map.Markers.Length; scan++)
            {
                GCodeFlowKind kind = map.Markers[scan].Kind;

                if (kind == GCodeFlowKind.If)
                {
                    depth++;
                }
                else if (kind == GCodeFlowKind.EndIf)
                {
                    depth--;

                    if (depth == 0)
                    {
                        end = scan;
                        break;
                    }
                }
                else if (depth == 1 && kind is GCodeFlowKind.ElseIf or GCodeFlowKind.Else)
                {
                    branches.Add(scan);
                }
            }

            if (end < 0)
            {
                map.Issues.Add(new GCodeFlowIssue(GCodeFlowProblem.UnmatchedControlWord, line));
                continue;
            }

            map.Pair(line, end);
            map.Follows(branches[^1], end);
            consumed.Add(end);

            for (int i = 0; i < branches.Count; i++)
            {
                consumed.Add(branches[i]);

                if (i + 1 < branches.Count)
                    map.Follows(branches[i], branches[i + 1]);
            }
        }

        // A branch or an endif no conditional claimed is a program error worth naming: nothing else
        // in the scan would notice it, and the walk would treat it as an ordinary line.
        foreach (int line in UnclaimedBranches(map, consumed))
            map.Issues.Add(new GCodeFlowIssue(GCodeFlowProblem.UnmatchedControlWord, line));
    }

    private static IEnumerable<int> UnclaimedBranches(GCodeFlowMap map, HashSet<int> consumed)
    {
        for (int line = 0; line < map.Markers.Length; line++)
        {
            if (map.Markers[line].Kind is GCodeFlowKind.ElseIf or GCodeFlowKind.Else or GCodeFlowKind.EndIf
                && !consumed.Contains(line))
            {
                yield return line;
            }
        }
    }

    /// <summary>Find the body of every subroutine a call could name.</summary>
    private static void FindSubroutines(GCodeFlowMap map)
    {
        for (int line = 0; line < map.Markers.Length; line++)
        {
            GCodeFlowMarker marker = map.Markers[line];

            if (marker.Kind == GCodeFlowKind.Sub)
            {
                map.AddSubroutine(marker.Label, line + 1, map.EndOf(line) ?? map.Markers.Length);
            }
            else if (marker.Kind == GCodeFlowKind.Label)
            {
                map.AddSubroutine(marker.Label, line + 1, BodyEnd(map, line));
            }
        }
    }

    /// <summary>
    /// Where the body of a labelled subroutine ends: its <c>M99</c>, or the end of the file when the
    /// program returns from it another way.
    /// </summary>
    private static int BodyEnd(GCodeFlowMap map, int label)
    {
        for (int line = label + 1; line < map.Markers.Length; line++)
        {
            if (map.Markers[line].Kind is GCodeFlowKind.Return or GCodeFlowKind.EndSub)
                return line;
        }

        return map.Markers.Length;
    }

    /// <summary>True when <paramref name="closer"/> ends the construct <paramref name="opener"/> opens.</summary>
    private static bool Closes(GCodeFlowKind opener, GCodeFlowKind closer) => (opener, closer) switch
    {
        (GCodeFlowKind.Sub, GCodeFlowKind.EndSub) => true,
        (GCodeFlowKind.While, GCodeFlowKind.EndWhile) => true,
        (GCodeFlowKind.Repeat, GCodeFlowKind.EndRepeat) => true,
        _ => false
    };

    /// <summary>Read one line's flow.</summary>
    private static GCodeFlowMarker Classify(string line)
    {
        string code = CodePart(line);

        if (code.Length == 0)
            return GCodeFlowMarker.Ordinary;

        if (code[0] is 'o' or 'O')
            return ClassifyOWord(code);

        // G65 P<macro> <arguments>: a macro call. Its letters are the arguments rather than words a
        // block means — X5 is the macro's #24, not a move — so the call is read here.
        if (HasWord(code, 'G', 65))
            return ClassifyMacroCall(code);

        if (TryReadWord(code, 'M') is not int m)
            return GCodeFlowMarker.Ordinary;

        switch (m)
        {
            case 99:
                return GCodeFlowMarker.Of(GCodeFlowKind.Return);

            case 98:
                // M98 P<label> L<count>: the P word names the subroutine, L how many times (FANUC).
                if (TryReadWord(code, 'P') is not int label)
                    return GCodeFlowMarker.Of(GCodeFlowKind.Unsupported);

                return new GCodeFlowMarker(GCodeFlowKind.Call, label, TryReadWord(code, 'L') ?? 1);

            case 97:
                // M97 calls a local subroutine at an N label. The scan works in O labels, so this is
                // reported rather than followed into the wrong body.
                return GCodeFlowMarker.Of(GCodeFlowKind.Unsupported);

            default:
                return GCodeFlowMarker.Ordinary;
        }
    }

    /// <summary>Read an O-word line: a label, or a label and the word that gives it a meaning.</summary>
    private static GCodeFlowMarker ClassifyOWord(string code)
    {
        if (!TryReadLabel(code, out int label, out int pos))
            return GCodeFlowMarker.Ordinary;

        string rest = code[pos..].Trim();

        if (rest.Length == 0)
            return new GCodeFlowMarker(GCodeFlowKind.Label, label);

        int keywordEnd = 0;

        while (keywordEnd < rest.Length && char.IsLetter(rest[keywordEnd]))
            keywordEnd++;

        string keyword = rest[..keywordEnd].ToUpperInvariant();
        string tail = rest[keywordEnd..].Trim();

        return keyword switch
        {
            "SUB" => new GCodeFlowMarker(GCodeFlowKind.Sub, label),
            "ENDSUB" => GCodeFlowMarker.Of(GCodeFlowKind.EndSub),
            "WHILE" => new GCodeFlowMarker(GCodeFlowKind.While, label, 1, tail),
            "ENDWHILE" => GCodeFlowMarker.Of(GCodeFlowKind.EndWhile),
            "IF" => new GCodeFlowMarker(GCodeFlowKind.If, label, 1, tail),
            "ELSEIF" => new GCodeFlowMarker(GCodeFlowKind.ElseIf, label, 1, tail),
            "ELSE" => GCodeFlowMarker.Of(GCodeFlowKind.Else),
            "ENDIF" => GCodeFlowMarker.Of(GCodeFlowKind.EndIf),
            "REPEAT" => new GCodeFlowMarker(GCodeFlowKind.Repeat, label, 1, tail),
            "ENDREPEAT" => GCodeFlowMarker.Of(GCodeFlowKind.EndRepeat),
            "CALL" => new GCodeFlowMarker(GCodeFlowKind.Call, label),
            "RETURN" => GCodeFlowMarker.Of(GCodeFlowKind.Return),
            "DO" or "END" or "GOTO" or "BREAK" or "CONTINUE" or "ALARM" or "ERROR" =>
                GCodeFlowMarker.Of(GCodeFlowKind.Unsupported),

            // A word that means nothing here ("O100" followed by something else) is not flow: the
            // block is left to the parser like any other.
            _ => GCodeFlowMarker.Ordinary
        };
    }

    /// <summary>Read the label of an O word. Named programs (<c>O&lt;name&gt;</c>) are not expanded.</summary>
    private static bool TryReadLabel(string code, out int label, out int pos)
    {
        label = 0;
        pos = 1;

        if (code.Length < 2 || code[1] == '<')
            return false;

        int start = pos;

        while (pos < code.Length && char.IsDigit(code[pos]))
            pos++;

        return pos > start
            && int.TryParse(code[start..pos], NumberStyles.None, CultureInfo.InvariantCulture, out label);
    }

    /// <summary>Does the block carry this letter word with this value ("G65" is G, 65)?</summary>
    private static bool HasWord(string code, char letter, int value)
    {
        foreach ((char wordLetter, string text) in Words(code))
        {
            if (wordLetter == letter
                && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
                && parsed == value)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Value of a letter word in a block ("P100" is 100), or null when it has none.</summary>
    private static int? TryReadWord(string code, char letter)
    {
        foreach ((char wordLetter, string text) in Words(code))
        {
            if (wordLetter == letter
                && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            {
                return (int)value;
            }
        }

        return null;
    }

    /// <summary>
    /// The letter words of a block, in the order they are written: the letter, and the text that
    /// follows it. A letter starts a word and the next one ends it, so "X5Y3" is two words as much as
    /// "X5 Y3" is — which is how blocks are written.
    /// </summary>
    private static List<(char Letter, string Text)> Words(string code)
    {
        var words = new List<(char Letter, string Text)>();
        int index = 0;

        while (index < code.Length)
        {
            if (!char.IsLetter(code[index]))
            {
                index++;
                continue;
            }

            char letter = char.ToUpperInvariant(code[index]);
            int start = ++index;

            while (index < code.Length && !char.IsLetter(code[index]))
                index++;

            words.Add((letter, code[start..index].Trim()));
        }

        return words;
    }

    /// <summary>Read a G65 macro call: the macro it names, how often it runs, and its arguments.</summary>
    private static GCodeFlowMarker ClassifyMacroCall(string code)
    {
        // A G65 with no P names no macro: nothing can be expanded, which is worth reporting.
        if (TryReadWord(code, 'P') is not int macro)
            return GCodeFlowMarker.Of(GCodeFlowKind.Unsupported);

        return new GCodeFlowMarker(GCodeFlowKind.Call, macro, TryReadWord(code, 'L') ?? 1,
                                   Arguments: MacroArguments(code));
    }

    /// <summary>
    /// The argument words of a macro call, by letter. G names the call, P the macro, L how often it
    /// runs, and N/O are block labels: none of those is an argument.
    /// </summary>
    private static IReadOnlyDictionary<char, string> MacroArguments(string code)
    {
        var arguments = new Dictionary<char, string>();

        foreach ((char letter, string text) in Words(code))
        {
            if (letter is 'G' or 'P' or 'L' or 'N' or 'O' || text.Length == 0)
                continue;

            arguments[letter] = text;
        }

        return arguments;
    }

    /// <summary>The code of a line: comments and the block-delete marker taken out.</summary>
    private static string CodePart(string line)
    {
        var code = new StringBuilder();
        bool inComment = false;

        foreach (char c in line)
        {
            if (inComment)
            {
                if (c == ')')
                    inComment = false;

                continue;
            }

            if (c == '(')
            {
                inComment = true;
                continue;
            }

            if (c == ';')
                break;

            code.Append(c);
        }

        string text = code.ToString().Trim();

        return text.StartsWith('/') ? text[1..].TrimStart() : text;
    }
}
