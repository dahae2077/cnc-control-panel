/*
 * GCodeTokenizerTests.cs - part of ioSender Core test library
 *
 * v0.01 / 2025-06-20
 */

using System.Globalization;
using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Parsing;

namespace GrblPilot.Core.Tests.GCode.Parsing;

public class GCodeTokenizerTests
{
    /// <summary>
    /// Creates a GCodeTokenizer backed by an NSubstitute mock that performs
    /// simple number parsing (integers and floating-point).
    /// </summary>
    private static (GCodeTokenizer tokenizer, INGCExpressionEvaluator mock) CreateTokenizer()
    {
        var mock = Substitute.For<INGCExpressionEvaluator>();

        // Configure ReadParameter to parse simple decimal numbers
        mock.ReadParameter(Arg.Any<string>(), ref Arg.Any<int>(), out Arg.Any<double>())
            .ReturnsForAnyArgs(callInfo =>
            {
                string line = callInfo.ArgAt<string>(0);
                int pos = callInfo.ArgAt<int>(1);
                int start = pos;

                // Optional leading sign
                if (pos < line.Length && (line[pos] == '-' || line[pos] == '+'))
                    pos++;

                // Digits and optional decimal point
                bool hasDecimal = false;
                while (pos < line.Length && (char.IsDigit(line[pos]) || (line[pos] == '.' && !hasDecimal)))
                {
                    if (line[pos] == '.') hasDecimal = true;
                    pos++;
                }

                double value = 0.0;
                if (pos > start)
                    double.TryParse(line[start..pos], NumberStyles.Float, CultureInfo.InvariantCulture, out value);

                callInfo[1] = pos;   // advance ref pos
                callInfo[2] = value; // set out value
                return OpStatus.OK;
            });

        // Configure ReadComment for parentheses handling
        mock.ReadComment(Arg.Any<string>(), ref Arg.Any<int>(), out Arg.Any<string>())
            .ReturnsForAnyArgs(callInfo =>
            {
                string line = callInfo.ArgAt<string>(0);
                int pos = callInfo.ArgAt<int>(1);
                int close = line.IndexOf(')', pos);
                if (close >= 0)
                {
                    callInfo[2] = line[pos..(close + 1)];
                    callInfo[1] = close + 1;
                }
                else
                {
                    callInfo[2] = line[pos..];
                    callInfo[1] = line.Length;
                }
                return OpStatus.OK;
            });

        // Configure ReadSetParameter (no-op for tests)
        mock.ReadSetParameter(Arg.Any<string>(), ref Arg.Any<int>())
            .ReturnsForAnyArgs(callInfo =>
            {
                // Just advance past the assignment — skip to next whitespace or end
                string line = callInfo.ArgAt<string>(0);
                int pos = callInfo.ArgAt<int>(1);
                while (pos < line.Length && line[pos] != ' ') pos++;
                callInfo[1] = pos;
                return OpStatus.OK;
            });

        return (new GCodeTokenizer(mock), mock);
    }

    [Fact]
    public void Tokenize_G0X10_ReturnsWordFlagsX()
    {
        var (tokenizer, _) = CreateTokenizer();
        var modalState = new GCodeModalState();

        var result = tokenizer.Tokenize("G0X10", modalState);

        result.Flags.HasFlag(WordFlags.G).Should().BeTrue();
        result.Flags.HasFlag(WordFlags.X).Should().BeTrue();
        result.Values.X.Should().Be(10.0);
    }

    [Fact]
    public void Tokenize_Comment_ReturnsIsCommentTrue()
    {
        var (tokenizer, _) = CreateTokenizer();
        var modalState = new GCodeModalState();

        var result = tokenizer.Tokenize("(this is a comment)", modalState);

        result.IsComment.Should().BeTrue();
        result.CommentText.Should().Be("(this is a comment)");
    }

    [Fact]
    public void Tokenize_G1X10Y20F100_ReturnsAllFlags()
    {
        var (tokenizer, _) = CreateTokenizer();
        var modalState = new GCodeModalState();

        var result = tokenizer.Tokenize("G1X10Y20F100", modalState);

        result.Flags.HasFlag(WordFlags.G).Should().BeTrue();
        result.Flags.HasFlag(WordFlags.X).Should().BeTrue();
        result.Flags.HasFlag(WordFlags.Y).Should().BeTrue();
        result.Flags.HasFlag(WordFlags.F).Should().BeTrue();
        result.Values.X.Should().Be(10.0);
        result.Values.Y.Should().Be(20.0);
        result.Values.F.Should().Be(100.0);
    }

    [Fact]
    public void Tokenize_SemicolonComment_SkipsLine()
    {
        var (tokenizer, _) = CreateTokenizer();
        var modalState = new GCodeModalState();

        var result = tokenizer.Tokenize("; this is a comment", modalState);

        result.IsComment.Should().BeTrue();
        result.CommentText.Should().Be("; this is a comment");
        result.Flags.Should().Be(WordFlags.None);
    }

    [Fact]
    public void Tokenize_EmptyLine_ReturnsEmptyResult()
    {
        var (tokenizer, _) = CreateTokenizer();
        var modalState = new GCodeModalState();

        var result = tokenizer.Tokenize("", modalState);

        result.Flags.Should().Be(WordFlags.None);
        result.IsComment.Should().BeFalse();
        result.ErrorMessage.Should().BeNull();
    }
}
