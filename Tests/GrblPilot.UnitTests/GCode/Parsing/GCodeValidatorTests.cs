/*
 * GCodeValidatorTests.cs - part of ioSender Core test library
 *
 * v0.01 / 2025-06-20
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Parsing;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.UnitTests.GCode.Parsing;

public class GCodeValidatorTests
{
    [Fact]
    public void Validate_G4WithoutP_ReturnsError()
    {
        var result = RequiredWordsValidator.ValidateRequiredWords(
            Commands.G4,
            WordFlags.G,  // no P
            out string? errorMessage);

        result.Should().BeFalse();
        errorMessage.Should().Contain("P");
    }

    [Fact]
    public void Validate_G2WithoutRorIJK_ReturnsError()
    {
        var result = RequiredWordsValidator.ValidateRequiredWords(
            Commands.G2,
            WordFlags.G | WordFlags.X | WordFlags.Y,  // no R, I, J, K
            out string? errorMessage);

        result.Should().BeFalse();
        errorMessage.Should().Contain("R");
        errorMessage.Should().Contain("I");
    }
}
