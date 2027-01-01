using FluentAssertions;
using GrblPilot.Core.GCode.Editing;
using Xunit;

namespace GrblPilot.UnitTests.GCode;

public class GCodeDocumentValidatorTests
{
    [Fact]
    public void Validate_ValidProgram_ReturnsNoDiagnostics()
    {
        string program = """
            (면삭 가공 시작)
            G21 G90 G17
            G0 X0 Y0 Z5
            G1 Z-1 F200
            G2 X10 Y10 R5 F400
            G4 P0.5
            $H
            ; 끝
            M30
            """;

        var result = GCodeDocumentValidator.Validate(program);

        result.Should().BeEmpty();
    }

    [Fact]
    public void Validate_ArcWithoutRorIJK_ReportsError()
    {
        var result = GCodeDocumentValidator.Validate("G2 X10 Y10 F300");

        result.Should().ContainSingle();
        result[0].Line.Should().Be(1);
        result[0].Message.Should().Contain("원호");
    }

    [Fact]
    public void Validate_DwellWithoutP_ReportsError()
    {
        var result = GCodeDocumentValidator.Validate("G4");

        result.Should().ContainSingle();
        result[0].Message.Should().Contain("G4");
    }

    [Fact]
    public void Validate_UnclosedParenthesisComment_ReportsError()
    {
        var result = GCodeDocumentValidator.Validate("G0 X10 (닫히지 않은 주석");

        result.Should().ContainSingle();
        result[0].Line.Should().Be(1);
        result[0].Message.Should().Contain(")");
    }

    [Fact]
    public void Validate_UnclosedBracketExpression_ReportsError()
    {
        var result = GCodeDocumentValidator.Validate("G1 X[10+2 F200");

        result.Should().ContainSingle();
        result[0].Message.Should().Contain("]");
    }

    [Fact]
    public void Validate_DuplicateAxisWordOnSameLine_ReportsError()
    {
        var result = GCodeDocumentValidator.Validate("G1 X10 X20 F200");

        result.Should().ContainSingle();
        result[0].Message.Should().Contain("중복");
    }

    [Fact]
    public void Validate_WordWithoutNumber_ReportsError()
    {
        var result = GCodeDocumentValidator.Validate("G0 X Y10");

        result.Should().ContainSingle();
        result[0].Message.Should().Contain("숫자");
    }

    [Fact]
    public void Validate_StrayKoreanOutsideComment_ReportsError()
    {
        var result = GCodeDocumentValidator.Validate("G0 X10 시작");

        result.Should().NotBeEmpty();
        result[0].Message.Should().Contain("주석");
    }
}
