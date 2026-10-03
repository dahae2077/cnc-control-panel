/*
 * GCodeUtilsTests.cs - part of ioSender Core test library
 *
 * v0.01 / 2025-06-20
 */

using GrblPilot.Core.GCode;

namespace GrblPilot.Core.Tests.GCode;

public class GCodeUtilsTests
{
    [Fact]
    public void StripSpaces_NormalLine_ConvertsToUpper()
    {
        // StripSpaces without (MSG,) only converts to upper case, keeps spaces
        var result = GCodeUtils.StripSpaces("g0 x10 y20");
        result.Should().Be("G0 X10 Y20");
    }

    [Fact]
    public void StripSpaces_WithMsgComment_StripsSpacesOutsideComment()
    {
        // When (MSG,) is present, spaces outside parentheses are stripped
        var result = GCodeUtils.StripSpaces("g0 x10 (MSG, hello world)");

        // 공백이 제거되고 괄호 안의 원본 텍스트는 보존 (원본 line 기준)
        result.Should().Be("g0x10(MSG, hello world)");
    }

    [Fact]
    public void StripSpaces_EmptyString_ReturnsEmpty()
    {
        var result = GCodeUtils.StripSpaces("");
        result.Should().Be("");
    }
}
