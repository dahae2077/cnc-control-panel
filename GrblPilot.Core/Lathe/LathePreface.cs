/*
 * LathePreface.cs - part of ioSender Core library
 *
 * The opening comment block of a lathe program, in both languages.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// The comment block a lathe program opens with: the script's own preface, and the same lines for the
/// program itself.
/// </summary>
/// <remarks>
/// <para>
/// The two are written <b>line for line</b> — the same number of lines, saying the same thing — so the
/// script and the program start on the same line and a view can line them up from the top. One is the
/// operator's Korean, the other English for the controller's log and for anyone reading the program in
/// a text editor.
/// </para>
/// <para>
/// The program's own lines carry no brackets inside them: a <c>)</c> inside a comment ends it, and the
/// rest of the line would be read as a word. The script is not GCode, so its lines may say what they
/// like.
/// </para>
/// </remarks>
internal static class LathePreface
{
    /// <summary>The script's preface: what the operator reads above their steps.</summary>
    public static IReadOnlyList<string> Script(int steps) =>
    [
        $"# 선반 시퀀스 — GrblPilot · {steps}단계",
        "# X는 지름(G7), Z0은 소재의 오른쪽 끝, 단위는 mm.",
        "# '#' 뒤는 주석입니다.",
    ];

    /// <summary>
    /// The same preface for the program itself, in English — the controller reads a comment either
    /// way, and a reader of the file sees what the operator's script said.
    /// </summary>
    public static IReadOnlyList<string> GCode(int steps) =>
    [
        $"(Lathe sequence - GrblPilot, {steps} steps)",
        "(X is a diameter G7; Z0 is the right-hand end of the stock; mm)",
        "('#' starts a comment in the script)",
    ];
}
