/*
 * GCodeDocumentValidator.cs - part of GrblPilot Core library
 *
 * Fast, UI-independent line-by-line GCode syntax, modal-conflict, compatibility,
 * and required-word validator based on NIST RS274NGC v3 / LinuxCNC and grblHAL rules.
 */

using System.Globalization;
using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Parsing;

namespace GrblPilot.Core.GCode.Editing;

/// <summary>
/// Validates a GCode document and returns operator-friendly diagnostics with exact line/column spans.
/// </summary>
public static class GCodeDocumentValidator
{
    /// <summary>Maximum permissible line length defined by RS274NGC / LinuxCNC.</summary>
    public const int MaxLineLength = 256;

    /// <summary>Validates a full document string (LF, CRLF, or CR line endings).</summary>
    public static IReadOnlyList<GCodeDiagnostic> Validate(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return [];

        var diagnostics = new List<GCodeDiagnostic>();
        int lineNumber = 1;
        int lineStart = 0;

        for (int i = 0; i <= text.Length; i++)
        {
            if (i == text.Length || text[i] is '\r' or '\n')
            {
                ReadOnlySpan<char> line = text.AsSpan(lineStart, i - lineStart);
                ValidateLine(line, lineNumber, diagnostics);

                if (i < text.Length && text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    i++;

                lineStart = i + 1;
                lineNumber++;
            }
        }

        return diagnostics;
    }

    /// <summary>Validates a sequence of already-split lines.</summary>
    public static IReadOnlyList<GCodeDiagnostic> ValidateLines(IReadOnlyList<string>? lines)
    {
        if (lines is null || lines.Count == 0)
            return [];

        var diagnostics = new List<GCodeDiagnostic>();
        for (int i = 0; i < lines.Count; i++)
            ValidateLine(lines[i].AsSpan(), i + 1, diagnostics);

        return diagnostics;
    }

    private static void ValidateLine(ReadOnlySpan<char> line, int lineNumber, List<GCodeDiagnostic> diagnostics)
    {
        int len = line.Length;
        if (len > MaxLineLength)
        {
            diagnostics.Add(new GCodeDiagnostic(
                lineNumber,
                MaxLineLength,
                len - MaxLineLength,
                $"한 줄 길이가 최대 {MaxLineLength}자를 초과했습니다 ({len}자)."));
        }

        int i = 0;

        // Skip leading whitespace.
        while (i < len && char.IsWhiteSpace(line[i]))
            i++;

        if (i >= len)
            return;

        // Skip block delete '/' at start of line.
        if (line[i] == '/')
        {
            i++;
            while (i < len && char.IsWhiteSpace(line[i]))
                i++;
            if (i >= len)
                return;
        }

        // Whole-line semicolon comment, program delimiter '%', or Grbl system command '$...'.
        if (line[i] is ';' or '%' or '$')
            return;

        WordFlags flags = WordFlags.None;
        var seenExtraLetters = new HashSet<char>();
        var commands = new List<(Commands Cmd, int Start, int Length)>(4);
        var modalGroups = new Dictionary<int, string>();
        bool hasG10 = false;
        int g10Start = 0;
        int g10Length = 0;
        bool hasSpindleM = false;
        bool hasFlowM = false;
        bool hasCoolantOn = false;
        bool hasCoolantOff = false;

        while (i < len)
        {
            char c = line[i];

            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            // Semicolon comment ends the executable part of the line.
            if (c == ';')
                break;

            // Parenthesised comment must close on the same line and cannot nest.
            if (c == '(')
            {
                int start = i;
                int depth = 1;
                int j = i + 1;
                int nestedOpen = -1;
                while (j < len && depth > 0)
                {
                    if (line[j] == '(')
                    {
                        if (nestedOpen < 0)
                            nestedOpen = j;
                        depth++;
                    }
                    else if (line[j] == ')')
                    {
                        depth--;
                    }
                    j++;
                }

                if (depth > 0)
                {
                    diagnostics.Add(new GCodeDiagnostic(
                        lineNumber,
                        start,
                        Math.Max(1, len - start),
                        "주석 괄호 ')' 가 닫히지 않았습니다."));
                    break;
                }

                if (nestedOpen >= 0)
                {
                    diagnostics.Add(new GCodeDiagnostic(
                        lineNumber,
                        nestedOpen,
                        1,
                        "괄호 주석 안에는 '(' 를 중첩할 수 없습니다."));
                }

                i = j;
                continue;
            }

            // Orphan closing parenthesis.
            if (c == ')')
            {
                diagnostics.Add(new GCodeDiagnostic(
                    lineNumber,
                    i,
                    1,
                    "여는 괄호 '(' 없이 ')' 가 있습니다."));
                i++;
                continue;
            }

            // Bracketed expression: check balanced '[' / ']'.
            if (c == '[')
            {
                int exprStart = i;
                int depth = 1;
                i++;
                while (i < len && depth > 0)
                {
                    if (line[i] == '[') depth++;
                    else if (line[i] == ']') depth--;
                    i++;
                }
                if (depth > 0)
                {
                    diagnostics.Add(new GCodeDiagnostic(
                        lineNumber,
                        exprStart,
                        Math.Max(1, len - exprStart),
                        "수식 괄호 ']' 가 닫히지 않았습니다."));
                    break;
                }
                continue;
            }

            if (c == ']')
            {
                diagnostics.Add(new GCodeDiagnostic(
                    lineNumber,
                    i,
                    1,
                    "여는 괄호 '[' 없이 ']' 가 있습니다."));
                i++;
                continue;
            }

            // Standalone parameter assignment (#100=10 or #<var>=10).
            if (c == '#')
            {
                int paramStart = i;
                i = SkipParameter(line, i, out bool unclosedNamedParam);
                if (unclosedNamedParam)
                {
                    diagnostics.Add(new GCodeDiagnostic(
                        lineNumber,
                        paramStart,
                        Math.Max(1, len - paramStart),
                        "이름 지정 파라미터의 '>' 가 닫히지 않았습니다."));
                    break;
                }
                continue;
            }

            // G/M/axis/address word.
            if (char.IsAsciiLetter(c))
            {
                int wordStart = i;
                char upper = char.ToUpperInvariant(c);
                i++;

                // Skip optional whitespace between letter and number (legal in NGC).
                int valueStart = i;
                while (valueStart < len && line[valueStart] is ' ' or '\t')
                    valueStart++;

                if (valueStart >= len)
                {
                    diagnostics.Add(new GCodeDiagnostic(
                        lineNumber,
                        wordStart,
                        1,
                        $"'{upper}' 뒤에 숫자가 없습니다."));
                    break;
                }

                // Parameter or bracketed expression value (e.g. X#100, X[10+2]).
                if (line[valueStart] == '#')
                {
                    i = SkipParameter(line, valueStart, out bool unclosedNamedParam);
                    if (unclosedNamedParam)
                    {
                        diagnostics.Add(new GCodeDiagnostic(
                            lineNumber,
                            valueStart,
                            Math.Max(1, len - valueStart),
                            "이름 지정 파라미터의 '>' 가 닫히지 않았습니다."));
                        break;
                    }
                }
                else if (line[valueStart] == '[')
                {
                    int exprStart = valueStart;
                    int depth = 1;
                    i = valueStart + 1;
                    while (i < len && depth > 0)
                    {
                        if (line[i] == '[') depth++;
                        else if (line[i] == ']') depth--;
                        i++;
                    }
                    if (depth > 0)
                    {
                        diagnostics.Add(new GCodeDiagnostic(
                            lineNumber,
                            exprStart,
                            Math.Max(1, len - exprStart),
                            "수식 괄호 ']' 가 닫히지 않았습니다."));
                        break;
                    }
                }
                else
                {
                    int numEnd = ScanNumber(line, valueStart);
                    if (numEnd == valueStart)
                    {
                        diagnostics.Add(new GCodeDiagnostic(
                            lineNumber,
                            wordStart,
                            1,
                            $"'{upper}' 뒤에 올바른 숫자가 없습니다."));
                        continue;
                    }

                    ReadOnlySpan<char> numSpan = line[valueStart..numEnd];
                    if (upper == 'N' && numSpan.Length > 0 && numSpan[0] == '-')
                    {
                        diagnostics.Add(new GCodeDiagnostic(
                            lineNumber,
                            wordStart,
                            numEnd - wordStart,
                            "줄 번호(N)는 0 이상의 숫자여야 합니다."));
                    }
                    else if (upper == 'G' && TryParseScaledCode(numSpan, out int gScaled))
                    {
                        string codeLabel = $"G{numSpan}";
                        int wordLen = numEnd - wordStart;

                        if (TryGetUnsupportedGCodeMessage(gScaled, out string? unsupportedMsg))
                        {
                            diagnostics.Add(new GCodeDiagnostic(lineNumber, wordStart, wordLen, unsupportedMsg!));
                        }

                        if (gScaled == 100)
                        {
                            hasG10 = true;
                            g10Start = wordStart;
                            g10Length = wordLen;
                        }

                        if (TryGetGModalGroup(gScaled, out int group))
                        {
                            if (modalGroups.TryGetValue(group, out string? existing))
                            {
                                diagnostics.Add(new GCodeDiagnostic(
                                    lineNumber,
                                    wordStart,
                                    wordLen,
                                    $"같은 모달 그룹 명령이 한 줄에 중복되었습니다 ({existing}, {codeLabel})."));
                            }
                            else
                            {
                                modalGroups[group] = codeLabel;
                            }
                        }

                        if (TryMapRequiredWordCommand(gScaled, out Commands cmd))
                            commands.Add((cmd, wordStart, wordLen));
                    }
                    else if (upper == 'M' && TryParseScaledCode(numSpan, out int mScaled))
                    {
                        string codeLabel = $"M{numSpan}";
                        int wordLen = numEnd - wordStart;

                        if (TryGetUnsupportedMCodeMessage(mScaled, out string? unsupportedMsg))
                        {
                            diagnostics.Add(new GCodeDiagnostic(lineNumber, wordStart, wordLen, unsupportedMsg!));
                        }

                        if (mScaled is 30 or 40 or 50)
                        {
                            if (hasSpindleM)
                            {
                                diagnostics.Add(new GCodeDiagnostic(
                                    lineNumber, wordStart, wordLen,
                                    $"스핀들 제어 명령(M3/M4/M5)이 한 줄에 중복되었습니다 ({codeLabel})."));
                            }
                            hasSpindleM = true;
                        }
                        else if (mScaled is 0 or 10 or 20 or 300 or 600)
                        {
                            if (hasFlowM)
                            {
                                diagnostics.Add(new GCodeDiagnostic(
                                    lineNumber, wordStart, wordLen,
                                    $"프로그램 흐름 명령(M0/M1/M2/M30/M60)이 한 줄에 중복되었습니다 ({codeLabel})."));
                            }
                            hasFlowM = true;
                        }
                        else if (mScaled is 70 or 80)
                        {
                            hasCoolantOn = true;
                            if (hasCoolantOff)
                            {
                                diagnostics.Add(new GCodeDiagnostic(
                                    lineNumber, wordStart, wordLen,
                                    "절삭유 켜기(M7/M8)와 끄기(M9)가 한 줄에 함께 있습니다."));
                            }
                        }
                        else if (mScaled == 90)
                        {
                            hasCoolantOff = true;
                            if (hasCoolantOn)
                            {
                                diagnostics.Add(new GCodeDiagnostic(
                                    lineNumber, wordStart, wordLen,
                                    "절삭유 켜기(M7/M8)와 끄기(M9)가 한 줄에 함께 있습니다."));
                            }
                        }
                    }

                    i = numEnd;
                }

                if (TryMapWordFlag(upper, out WordFlags flag))
                {
                    if (flags.HasFlag(flag) && upper is not ('G' or 'M'))
                    {
                        diagnostics.Add(new GCodeDiagnostic(
                            lineNumber,
                            wordStart,
                            Math.Max(1, i - wordStart),
                            $"한 줄에 '{upper}' 가 중복되었습니다."));
                    }
                    flags |= flag;
                }
                else if (upper is 'E' or 'U' or 'V' or 'W')
                {
                    if (!seenExtraLetters.Add(upper))
                    {
                        diagnostics.Add(new GCodeDiagnostic(
                            lineNumber,
                            wordStart,
                            Math.Max(1, i - wordStart),
                            $"한 줄에 '{upper}' 가 중복되었습니다."));
                    }
                }
                else if (upper is not ('G' or 'M' or 'O'))
                {
                    diagnostics.Add(new GCodeDiagnostic(
                        lineNumber,
                        wordStart,
                        Math.Max(1, i - wordStart),
                        $"알 수 없는 명령 문자 '{upper}' 입니다."));
                }

                continue;
            }

            // Skip operators inside parameter assignments (e.g. #100 = 5).
            if (c is '=' or '+' or '-' or '*' or '/' or ',')
            {
                i++;
                continue;
            }

            // Orphan digits without a letter address.
            if (char.IsAsciiDigit(c) || c == '.')
            {
                int start = i;
                i = ScanNumber(line, i);
                diagnostics.Add(new GCodeDiagnostic(
                    lineNumber,
                    start,
                    Math.Max(1, i - start),
                    "명령 문자 없이 숫자만 있습니다."));
                continue;
            }

            // Anything else (e.g. stray Korean characters outside comments).
            diagnostics.Add(new GCodeDiagnostic(
                lineNumber,
                i,
                1,
                $"허용되지 않는 문자 '{c}' 입니다. 주석은 ( ) 또는 ; 로 감싸 주세요."));
            i++;
        }

        if (hasG10 && (!flags.HasFlag(WordFlags.L) || !flags.HasFlag(WordFlags.P)))
        {
            diagnostics.Add(new GCodeDiagnostic(
                lineNumber,
                g10Start,
                Math.Max(1, g10Length),
                "G10 명령에는 L과 P 값이 필요합니다."));
        }

        // Command-specific required-word validation using the existing Core validator.
        foreach (var (cmd, start, length) in commands)
        {
            if (!RequiredWordsValidator.ValidateRequiredWords(cmd, flags, out string? error) && error is not null)
            {
                diagnostics.Add(new GCodeDiagnostic(
                    lineNumber,
                    start,
                    Math.Max(1, length),
                    TranslateRequiredWordError(cmd, error)));
            }
        }
    }

    private static bool TryGetUnsupportedGCodeMessage(int gScaled, out string? message)
    {
        message = gScaled switch
        {
            52 or 53 => "NURBS(G5.2/G5.3)는 grblHAL에서 지원되지 않습니다.",
            171 or 181 or 191 => "UVW 평면 선택(G17.1/G18.1/G19.1)은 grblHAL에서 지원되지 않습니다.",
            331 => "리지드 태핑(G33.1)은 grblHAL에서 지원되지 않습니다.",
            410 or 411 or 420 or 421 => "커터 반경 보정(G41/G42)은 grblHAL에서 지원되지 않습니다 (G40 취소만 가능).",
            520 => "로컬 좌표계 오프셋(G52)은 grblHAL에서 지원되지 않습니다.",
            611 or 640 => "경로 제어 G61.1/G64는 grblHAL 정본 지원 목록에 없습니다 (G61만 지원).",
            700 or 710 or 720 => "선반 정삭/황삭 사이클(G70~G72)은 grblHAL 정본 지원 목록에 없습니다.",
            740 => "좌나사 태핑(G74)은 grblHAL에서 지원되지 않습니다.",
            840 => "태핑(G84)은 grblHAL에서 실험적/미지원 상태입니다.",
            901 => "원호 IJK 절대 모드(G90.1)는 grblHAL 정본 지원 목록에 없습니다 (G91.1만 지원).",
            _ => null
        };
        return message is not null;
    }

    private static bool TryGetUnsupportedMCodeMessage(int mScaled, out string? message)
    {
        message = mScaled switch
        {
            520 => "적응 이송 제어(M52)는 grblHAL 정본 지원 목록에 없습니다.",
            980 => "서브프로그램 호출(M98)은 grblHAL에서 지원되지 않습니다 (G65 매크로 호출 사용).",
            _ => null
        };
        return message is not null;
    }

    private static bool TryGetGModalGroup(int gScaled, out int group)
    {
        group = gScaled switch
        {
            // Group 1: Motion
            0 or 10 or 20 or 30 or 50 or 51 or 52 or 53
                or 330 or 331
                or 382 or 383 or 384 or 385
                or 730 or 740 or 760
                or 800 or 810 or 820 or 830 or 840 or 850 or 860 or 890 => 1,
            // Group 2: Plane selection
            170 or 180 or 190 or 171 or 181 or 191 => 2,
            // Group 3: Distance mode
            900 or 910 => 3,
            // Group 4: Arc IJK distance mode
            901 or 911 => 4,
            // Group 5: Feed rate mode
            930 or 940 or 950 => 5,
            // Group 6: Units
            200 or 210 => 6,
            // Group 7: Cutter radius compensation
            400 or 410 or 411 or 420 or 421 => 7,
            // Group 8: Tool length offset
            430 or 431 or 432 or 490 => 8,
            // Group 10: Canned cycle return level
            980 or 990 => 10,
            // Group 12: Work coordinate system
            540 or 550 or 560 or 570 or 580 or 590 or 591 or 592 or 593 => 12,
            // Group 13: Path control mode
            610 or 611 or 640 => 13,
            // Group 14: Spindle speed mode
            960 or 970 => 14,
            // Group 15: Lathe diameter/radius mode
            70 or 80 => 15,
            _ => -1
        };
        return group >= 0;
    }

    private static string TranslateRequiredWordError(Commands command, string fallback) => command switch
    {
        Commands.G2 or Commands.G3 => "원호(G2/G3) 명령에는 R 또는 I·J·K 값이 필요합니다.",
        Commands.G4 => "휴지(G4) 명령에는 P 값(대기 시간)이 필요합니다.",
        Commands.G5 => "스플라인(G5) 명령에는 P와 Q 값이 필요합니다.",
        Commands.G5_1 => "스플라인(G5.1) 명령에는 I와 J 값이 필요합니다.",
        Commands.G65 => "매크로 호출(G65) 명령에는 P 값(매크로 번호)이 필요합니다.",
        Commands.G76 => "나사 가공(G76) 명령에는 P·I·J·K 값이 모두 필요합니다.",
        _ => fallback
    };

    private static int SkipParameter(ReadOnlySpan<char> line, int start, out bool unclosedNamedParam)
    {
        unclosedNamedParam = false;
        int i = start + 1;
        if (i < line.Length && line[i] == '<')
        {
            i++;
            while (i < line.Length && line[i] != '>')
                i++;
            if (i < line.Length && line[i] == '>')
                i++;
            else
                unclosedNamedParam = true;
        }
        else
        {
            while (i < line.Length && char.IsAsciiDigit(line[i]))
                i++;
        }
        return i;
    }

    private static int ScanNumber(ReadOnlySpan<char> line, int start)
    {
        int i = start;
        if (i < line.Length && line[i] is '+' or '-')
            i++;

        bool hasDigit = false;
        bool hasDot = false;
        while (i < line.Length)
        {
            char c = line[i];
            if (char.IsAsciiDigit(c))
            {
                hasDigit = true;
                i++;
            }
            else if (c == '.' && !hasDot)
            {
                hasDot = true;
                i++;
            }
            else
            {
                break;
            }
        }

        return hasDigit ? i : start;
    }

    private static bool TryParseScaledCode(ReadOnlySpan<char> numberSpan, out int scaled)
    {
        scaled = 0;
        if (!double.TryParse(numberSpan, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            return false;

        scaled = (int)Math.Round(value * 10.0, MidpointRounding.AwayFromZero);
        return true;
    }

    private static bool TryMapRequiredWordCommand(int gScaled, out Commands command)
    {
        command = gScaled switch
        {
            20 => Commands.G2,
            30 => Commands.G3,
            40 => Commands.G4,
            50 => Commands.G5,
            51 => Commands.G5_1,
            650 => Commands.G65,
            760 => Commands.G76,
            _ => default
        };
        return command != default;
    }

    private static bool TryMapWordFlag(char upper, out WordFlags flag)
    {
        flag = upper switch
        {
            'A' => WordFlags.A,
            'B' => WordFlags.B,
            'C' => WordFlags.C,
            'D' => WordFlags.D,
            'F' => WordFlags.F,
            'H' => WordFlags.H,
            'I' => WordFlags.I,
            'J' => WordFlags.J,
            'K' => WordFlags.K,
            'L' => WordFlags.L,
            'N' => WordFlags.N,
            'P' => WordFlags.P,
            'Q' => WordFlags.Q,
            'R' => WordFlags.R,
            'S' => WordFlags.S,
            'T' => WordFlags.T,
            'X' => WordFlags.X,
            'Y' => WordFlags.Y,
            'Z' => WordFlags.Z,
            _ => WordFlags.None
        };
        return flag != WordFlags.None;
    }
}
