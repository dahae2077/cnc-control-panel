/*
 * GCodeParserTests.cs - part of ioSender Core test library
 *
 * v0.01 / 2025-06-20
 */

using System.Globalization;
using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Tokens;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.Tests.GCode.Parsing;

public class GCodeParserTests
{
    /// <summary>
    /// Creates an INGCExpressionEvaluator mock that performs basic number parsing.
    /// </summary>
    private static INGCExpressionEvaluator CreateEvaluatorMock()
    {
        var mock = Substitute.For<INGCExpressionEvaluator>();

        mock.ReadParameter(Arg.Any<string>(), ref Arg.Any<int>(), out Arg.Any<double>())
            .ReturnsForAnyArgs(callInfo =>
            {
                string line = callInfo.ArgAt<string>(0);
                int pos = callInfo.ArgAt<int>(1);
                int start = pos;

                if (pos < line.Length && (line[pos] == '-' || line[pos] == '+'))
                    pos++;

                bool hasDecimal = false;
                while (pos < line.Length && (char.IsDigit(line[pos]) || (line[pos] == '.' && !hasDecimal)))
                {
                    if (line[pos] == '.') hasDecimal = true;
                    pos++;
                }

                double value = 0.0;
                if (pos > start)
                    double.TryParse(line[start..pos], NumberStyles.Float, CultureInfo.InvariantCulture, out value);

                callInfo[1] = pos;
                callInfo[2] = value;
                return OpStatus.OK;
            });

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

        mock.ReadSetParameter(Arg.Any<string>(), ref Arg.Any<int>())
            .ReturnsForAnyArgs(callInfo =>
            {
                string line = callInfo.ArgAt<string>(0);
                int pos = callInfo.ArgAt<int>(1);
                while (pos < line.Length && line[pos] != ' ') pos++;
                callInfo[1] = pos;
                return OpStatus.OK;
            });

        return mock;
    }

    [Fact]
    public void ParseBlock_G0X10Y20_ReturnsLinearMotionToken()
    {
        var evaluator = CreateEvaluatorMock();
        var parser = new GCodeParser(evaluator);

        var result = parser.ParseBlock("G0X10Y20");

        result.Success.Should().BeTrue();
        result.IsComment.Should().BeFalse();
        result.Tokens.Should().NotBeEmpty();
        result.Tokens.Should().Contain(t => t.Command == Commands.G0);
    }

    [Fact]
    public void ParseBlock_G90_SetsAbsoluteMode()
    {
        var evaluator = CreateEvaluatorMock();
        var parser = new GCodeParser(evaluator);

        parser.ParseBlock("G90");

        parser.ModalState.DistanceMode.Should().Be(DistanceMode.Absolute);
    }

    [Fact]
    public void ParseBlock_Comment_ReturnsIsCommentTrue()
    {
        var evaluator = CreateEvaluatorMock();
        var parser = new GCodeParser(evaluator);

        var result = parser.ParseBlock("(hello world)");

        result.Success.Should().BeTrue();
        result.IsComment.Should().BeTrue();
    }

    [Fact]
    public void ParseBlock_M3_ReturnsSpindleToken()
    {
        var evaluator = CreateEvaluatorMock();
        var parser = new GCodeParser(evaluator);

        var result = parser.ParseBlock("M3");

        result.Success.Should().BeTrue();
        result.Tokens.Should().Contain(t => t.Command == Commands.M3);
    }

    [Fact]
    public void ParseBlock_EmptyLine_Skips()
    {
        var evaluator = CreateEvaluatorMock();
        var parser = new GCodeParser(evaluator);

        var result = parser.ParseBlock("");

        result.Success.Should().BeTrue();
        result.Tokens.Should().BeEmpty();
    }

    [Fact]
    public void ParseBlock_MultipleTokens_ReturnsAll()
    {
        var evaluator = CreateEvaluatorMock();
        var parser = new GCodeParser(evaluator);

        // Parse a block with G0 (motion), feedrate, spindle, and M3
        var result = parser.ParseBlock("G0X10F100M3S500");

        result.Success.Should().BeTrue();
        result.Tokens.Should().NotBeEmpty();
        // Should contain motion (G0 from default modal state), spindle (M3), feedrate, spindle RPM
        var commands = result.Tokens.Select(t => t.Command).ToList();
        commands.Should().Contain(Commands.G0);
        commands.Should().Contain(Commands.M3);
        commands.Should().Contain(Commands.Feedrate);
        commands.Should().Contain(Commands.SpindleRPM);
    }
}
