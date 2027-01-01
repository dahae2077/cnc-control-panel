using GrblPilot.Core.GCode.Editing;

namespace GrblPilot.UnitTests.GCode.Editing;

public sealed class GCodeMdiInputValidatorTests
{
    [Theory]
    [InlineData("", "G")]
    [InlineData("G", "0")]
    [InlineData("G0", " ")]
    [InlineData("G0", "X")]          // Allowed so GCodeFormatter immediately turns "G0X" into "G0 X"
    [InlineData("G0 ", "X")]
    [InlineData("G0 X", "-")]
    [InlineData("G0 X-", ".")]
    [InlineData("G0 X-", "5")]
    [InlineData("G0 X", ".")]
    [InlineData("G0 X ", "0")]         // Allowed so GCodeFormatter silently joins "G0 X 0" into "G0 X0"
    [InlineData("G ", "0")]            // Allowed so GCodeFormatter silently joins "G 0" into "G0"
    [InlineData("G0 X ", "-")]
    [InlineData("G0 X- ", "5")]
    [InlineData("G0 X ", ".")]
    [InlineData("G0 X. ", "5")]
    [InlineData("G0 X10", ".")]
    [InlineData("G0 X10.", "5")]
    [InlineData("G0 X10.5", "Y")]
    [InlineData("G", "3")]
    [InlineData("G38", ".")]
    [InlineData("G38.", "2")]
    [InlineData("M3 S1000", " ")]
    [InlineData("", "$")]
    [InlineData("$", "H")]
    [InlineData("$100", "=")]
    [InlineData("$100=", "250")]
    [InlineData("$J=", "G91 X10 F500")]
    [InlineData("", "?")]
    [InlineData("", "/")]
    [InlineData("/", "G0 X10")]
    [InlineData("", "(")]
    [InlineData("(한글 ", "주석)")]
    [InlineData("", ";")]
    [InlineData(";한글", " 주석")]
    [InlineData("", "#")]
    [InlineData("#100", "=")]
    [InlineData("#100=", "-5.2")]
    [InlineData("G0 X", "[")]
    [InlineData("G0 X[1+", "2]")]
    public void CanInsert_ValidLiveInput_ReturnsTrue(string current, string inserted)
    {
        GCodeMdiInputValidator.CanInsert(current, current.Length, 0, inserted).Should().BeTrue();
    }

    [Theory]
    [InlineData("", " ")]            // Leading space forbidden
    [InlineData("G0 ", " ")]         // Trailing consecutive space forbidden
    [InlineData("G0 X10 ", " ")]     // Consecutive space forbidden
    [InlineData("G0", "ㄱ")]          // Korean outside comment forbidden
    [InlineData("G0 X10", "가")]     // Korean outside comment forbidden
    [InlineData("G0", "!")]          // Unsupported symbol
    [InlineData("G0", "@")]
    [InlineData("G0", "%")]
    [InlineData("G0", "~")]
    [InlineData("G0", ",")]
    [InlineData("G0", "=")]
    [InlineData("G0", "$")]          // '$' only allowed at start of line
    [InlineData("G0", "?")]          // '?' only allowed alone at start of line
    [InlineData("?", "G")]           // Nothing allowed after '?'
    [InlineData("", "1")]            // Orphan digit at start of line
    [InlineData("", ".")]            // Orphan dot at start of line
    [InlineData("G", "X")]           // Consecutive letters without value
    [InlineData("G", "-")]           // Sign not allowed on G
    [InlineData("M", "-")]           // Sign not allowed on M
    [InlineData("N", "-")]           // Sign not allowed on N
    [InlineData("N10", ".")]         // Dot not allowed on N
    [InlineData("G0 X-", "-")]       // Double sign forbidden
    [InlineData("G0 X10.", ".")]     // Double dot forbidden
    [InlineData("G0 X10.5", ".")]    // Second dot in same number forbidden
    [InlineData("G0 X10", "+")]      // Operator outside brackets forbidden
    [InlineData("G0 X10", "*")]      // Operator outside brackets forbidden
    [InlineData("G0", ")")]          // Unmatched ')'
    [InlineData("G0", "]")]          // Unmatched ']'
    [InlineData("(abc", "(")]        // Nested '(' inside comment forbidden
    [InlineData("$H ", " ")]         // Consecutive space in system command forbidden
    [InlineData("$J=", " ")]         // Leading space in $J= payload forbidden
    public void CanInsert_InvalidLiveInput_ReturnsFalse(string current, string inserted)
    {
        GCodeMdiInputValidator.CanInsert(current, current.Length, 0, inserted).Should().BeFalse();
    }

    [Fact]
    public void CanInsert_SpaceInMiddleAfterExistingSpace_ReturnsFalse()
    {
        GCodeMdiInputValidator.CanInsert("G0 X10", 3, 0, " ").Should().BeFalse();
        GCodeMdiInputValidator.CanInsert("G0 X10", 2, 0, " ").Should().BeFalse();
    }

    [Fact]
    public void CanInsert_ExceedingMaxLineLength_ReturnsFalse()
    {
        string nearLimit = "G0 X" + new string('1', GCodeDocumentValidator.MaxLineLength - 4);
        GCodeMdiInputValidator.CanInsert(nearLimit, nearLimit.Length, 0, "1").Should().BeFalse();
    }

    [Fact]
    public void CanInsert_ReplacingSelectionWithValidText_ReturnsTrue()
    {
        GCodeMdiInputValidator.CanInsert("G0 X10", 4, 2, "20").Should().BeTrue();
        GCodeMdiInputValidator.CanInsert("G0 X10", 0, 6, "M3 S1000").Should().BeTrue();
    }
}
