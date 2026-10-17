/*
 * GCodeFlowMap.cs - part of ioSender Core library
 *
 * The flow map a scan produces: which step follows which, and where each subroutine lives.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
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
    internal void Pair(int opener, int end) => _end[opener] = end;

    /// <summary>The line that closes the construct opened at <paramref name="line"/>, or null.</summary>
    public int? EndOf(int line) =>
        line >= 0 && line < _end.Length && _end[line] >= 0 ? _end[line] : null;

    /// <summary>Record the branch that follows <paramref name="branch"/> in a conditional.</summary>
    internal void Follows(int branch, int next) => _next[branch] = next;

    /// <summary>The line a conditional continues at when its branch is not taken.</summary>
    /// <param name="branch">The if/elseif/else line being decided.</param>
    /// <param name="end">The conditional's endif, used when no branch follows.</param>
    public int FollowsOf(int branch, int end) => _next[branch] >= 0 ? _next[branch] : end + 1;

    /// <summary>Record where the body of the subroutine with this label starts and ends.</summary>
    internal void AddSubroutine(int label, int start, int end) => _subroutines[label] = (start, end);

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
