using GrblPilot.Core.GCode.Editing;

namespace GrblPilot.UnitTests.GCode.Editing;

public sealed class GCodeDocumentValidatorTests
{
    [Fact]
    public void Validate_ValidProgram_ReturnsNoDiagnostics()
    {
        string program = """
            G21 G90 G17
            G0 X0 Y0 Z5
            G1 Z-1 F200 (cut)
            G2 X10 Y0 I5 J0
            M7 M8
            M3 S10000
            M5
            M9
            M30
            """;

        GCodeDocumentValidator.Validate(program).Should().BeEmpty();
    }

    [Theory]
    [InlineData("G41 D1 X10")]
    [InlineData("G64 P0.05")]
    [InlineData("G71 U1 R0.5")]
    [InlineData("G84 Z-10 R2 F100")]
    [InlineData("G90.1")]
    [InlineData("M98 P100")]
    [InlineData("M52 P1")]
    public void Validate_UnsupportedGrblHalCodes_ReportsDiagnostic(string line)
    {
        GCodeDocumentValidator.Validate(line).Should().ContainSingle();
    }

    [Theory]
    [InlineData("G0 G1 X10")]
    [InlineData("G17 G18")]
    [InlineData("G90 G91")]
    [InlineData("G20 G21")]
    [InlineData("G54 G55")]
    [InlineData("G7 G8")]
    [InlineData("M3 M5")]
    [InlineData("M0 M30")]
    [InlineData("M8 M9")]
    public void Validate_SameLineModalConflict_ReportsDiagnostic(string line)
    {
        GCodeDocumentValidator.Validate(line).Should().ContainSingle();
    }

    [Fact]
    public void Validate_ExtraGrblHalLetters_AreAccepted()
    {
        GCodeDocumentValidator.Validate("G1 U1 V2 W3 E4 F100").Should().BeEmpty();
        GCodeDocumentValidator.Validate("G1 U1 U2").Should().ContainSingle();
    }

    [Fact]
    public void Validate_G10MissingLandP_ReportsDiagnostic()
    {
        GCodeDocumentValidator.Validate("G10 L2 X0").Should().ContainSingle();
        GCodeDocumentValidator.Validate("G10 L2 P1 X0 Y0 Z0").Should().BeEmpty();
    }

    [Fact]
    public void Validate_NestedParenComment_ReportsDiagnostic()
    {
        GCodeDocumentValidator.Validate("G0 X10 (outer (inner))").Should().ContainSingle();
    }

    [Fact]
    public void Validate_UnclosedNamedParameter_ReportsDiagnostic()
    {
        GCodeDocumentValidator.Validate("G0 X#<missing").Should().ContainSingle();
    }

    [Fact]
    public void Validate_NegativeLineNumber_ReportsDiagnostic()
    {
        GCodeDocumentValidator.Validate("N-5 G0 X10").Should().ContainSingle();
    }

    [Fact]
    public void Validate_LineExceeding256Chars_ReportsDiagnostic()
    {
        string line = "G0 X1 (" + new string('a', 260) + ")";
        GCodeDocumentValidator.Validate(line).Should().ContainSingle();
    }
}
