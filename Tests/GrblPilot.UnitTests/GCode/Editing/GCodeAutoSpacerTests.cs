using GrblPilot.Core.GCode.Editing;

namespace GrblPilot.UnitTests.GCode.Editing;

public sealed class GCodeAutoSpacerTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("G0", "G0")]
    [InlineData("G0X10Y20Z-5F500", "G0 X10 Y20 Z-5 F500")]
    [InlineData("G91G0X-1", "G91 G0 X-1")]
    [InlineData("M3S12000", "M3 S12000")]
    [InlineData("G38.2Z-10F100", "G38.2 Z-10 F100")]
    [InlineData("T1M6", "T1 M6")]
    [InlineData("G0 X10 Y20", "G0 X10 Y20")]
    [InlineData("G0 ", "G0 ")]
    [InlineData("G0X10(keep inside tight)", "G0 X10 (keep inside tight)")]
    [InlineData("G0X10;comment stays tight", "G0 X10 ;comment stays tight")]
    [InlineData("$J=G91X10F500", "$J=G91 X10 F500")]
    [InlineData("$H", "$H")]
    [InlineData("$100=250", "$100=250")]
    [InlineData("$RST=*", "$RST=*")]
    [InlineData("G0X[#100+5]Y10", "G0 X[#100+5] Y10")]
    [InlineData("/G0X10Y20", "/G0 X10 Y20")]
    public void Format_InsertsSpacesBetweenGCodeWordsOnly(string input, string expected)
    {
        AutoSpaceResult result = GCodeAutoSpacer.Format(input, input.Length);

        result.Text.Should().Be(expected);
        result.CaretIndex.Should().Be(expected.Length);
    }

    [Fact]
    public void Format_CaretInMiddle_TracksInsertedSpaces()
    {
        // "G0X|10" -> "G0 X|10" (caret shifts by 1 for the space inserted before 'X')
        AutoSpaceResult result = GCodeAutoSpacer.Format("G0X10", 3);

        result.Text.Should().Be("G0 X10");
        result.CaretIndex.Should().Be(4);
    }

    [Fact]
    public void Format_CaretBeforeJammedWord_StaysBeforeInsertedSpace()
    {
        // "G0|X10" -> "G0| X10" (insertion is at index 2, not strictly before caret 2)
        AutoSpaceResult result = GCodeAutoSpacer.Format("G0X10", 2);

        result.Text.Should().Be("G0 X10");
        result.CaretIndex.Should().Be(2);
    }
}
