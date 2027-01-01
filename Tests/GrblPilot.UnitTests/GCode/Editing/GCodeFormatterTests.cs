using GrblPilot.Core.GCode.Editing;

namespace GrblPilot.UnitTests.GCode.Editing;

public sealed class GCodeFormatterTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("   \t  ", "")]
    [InlineData("g0x10y20z-5f500", "G0 X10 Y20 Z-5 F500")]
    [InlineData("g0 x 0", "G0 X0")]
    [InlineData("g 0 x -5 y .5", "G0 X-5 Y.5")]
    [InlineData("g0 x- 5", "G0 X-5")]
    [InlineData("  g0    x10\t\ty20   ", "G0 X10 Y20")]
    [InlineData("n10 g1 x10.5 y20 f500", "N10 G1 X10.5 Y20 F500")]
    [InlineData("g38.2z-10f100", "G38.2 Z-10 F100")]
    [InlineData("t1m6", "T1 M6")]
    [InlineData("g0 x10(keep  lower case)", "G0 X10 (keep  lower case)")]
    [InlineData("g0   x10   ;keep  lower case", "G0 X10 ;keep  lower case")]
    [InlineData("g0 x[#100+5]y10", "G0 X[#100+5] Y10")]
    [InlineData("g0 x[#<myVar>+1] y10", "G0 X[#<myVar>+1] Y10")]
    [InlineData("#<myVar> = 10", "#<myVar> = 10")]
    [InlineData("/  g0x10   y20", "/G0 X10 Y20")]
    [InlineData("$h", "$h")]
    [InlineData("$100=250", "$100=250")]
    [InlineData("$RST=*", "$RST=*")]
    [InlineData("$j=g91x10   f500", "$J=G91 X10 F500")]
    public void Format_NormalizesCodeAndPreservesProtectedSegments(string input, string expected)
    {
        GCodeFormatter.Format(input).Should().Be(expected);
    }

    [Fact]
    public void Format_PreservesLineEndingsAndBlankLines()
    {
        string input = "  g0x10   y20  \r\n   \r\ng1   z-5f200(plunge)\r\n";
        string expected = "G0 X10 Y20\r\n\r\nG1 Z-5 F200 (plunge)\r\n";

        GCodeFormatter.Format(input).Should().Be(expected);
    }

    [Fact]
    public void Format_DoesNotModifyAlreadyFormattedCode()
    {
        string input = "G21 G90 G17\nG0 X0 Y0\nG1 Z-1 F300 (cut)\nM30";

        GCodeFormatter.Format(input).Should().Be(input);
    }

    [Theory]
    [InlineData("G0 ", "G0 ")]
    [InlineData("G0  ", "G0 ")]
    [InlineData("G0   X10", "G0 X10")]
    [InlineData(" G0", "G0")]
    [InlineData("g0x10", "G0 X10")]
    [InlineData("g0 x 0", "G0 X0")]
    [InlineData("G0 X -5", "G0 X-5")]
    [InlineData("G0 X- 5", "G0 X-5")]
    [InlineData("G0 X .5", "G0 X.5")]
    [InlineData("G0 X10(keep inside tight)", "G0 X10 (keep inside tight)")]
    [InlineData("G0X10;comment stays tight", "G0 X10 ;comment stays tight")]
    [InlineData("$j=g91x10f500", "$J=G91 X10 F500")]
    [InlineData("$h", "$h")]
    public void FormatWithCaret_LiveInputPreservesWhitespace(string input, string expected)
    {
        GCodeFormatResult result = GCodeFormatter.FormatWithCaret(input, input.Length, preserveWhitespace: true);

        result.Text.Should().Be(expected);
        result.CaretIndex.Should().Be(expected.Length);
    }

    [Fact]
    public void FormatWithCaret_CaretInMiddle_TracksInsertedSpaces()
    {
        GCodeFormatResult result = GCodeFormatter.FormatWithCaret("g0x10", 3, preserveWhitespace: true);

        result.Text.Should().Be("G0 X10");
        result.CaretIndex.Should().Be(4);
    }

    [Fact]
    public void FormatWithCaret_CaretBeforeJammedWord_StaysBeforeInsertedSpace()
    {
        GCodeFormatResult result = GCodeFormatter.FormatWithCaret("G0X10", 2, preserveWhitespace: true);

        result.Text.Should().Be("G0 X10");
        result.CaretIndex.Should().Be(2);
    }

    [Theory]
    [InlineData("G0 X 0", 6, "G0 X0", 5)]
    [InlineData("G0 X 0", 5, "G0 X0", 4)]
    [InlineData("G0 X 0", 4, "G0 X0", 4)]
    public void FormatWithCaret_CollapsesSpaceInsideWord_TracksCaret(string input, int caret, string expected, int expectedCaret)
    {
        GCodeFormatResult result = GCodeFormatter.FormatWithCaret(input, caret, preserveWhitespace: true);

        result.Text.Should().Be(expected);
        result.CaretIndex.Should().Be(expectedCaret);
    }
}
