/*
 * SerialPortHelpersTests.cs - part of GrblPilot unit tests
 */

using GrblPilot.Core.Communication;

namespace GrblPilot.UnitTests.Communication;

public class SerialPortHelpersTests
{
    [Theory]
    [InlineData("$300=grblHAL", "grblHAL")]
    [InlineData("$300=CNC-Lathe-01\r\n", "CNC-Lathe-01")]
    [InlineData("  $300=  MyController  ", "MyController")]
    [InlineData("$300=", null)]
    [InlineData("$300=   ", null)]
    [InlineData("$301=1", null)]
    [InlineData("ok", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ParseControllerName_ExtractsOnlyNonEmpty300Value(string? line, string? expected)
    {
        SerialPortHelpers.ParseControllerName(line).Should().Be(expected);
    }

    [Fact]
    public void NormalizeAndSortPortNames_DeduplicatesAndSortsNaturally()
    {
        string[] raw = ["COM10", "com2", "COM1", "COM2", " ", "COM3", "/dev/ttyUSB0"];

        IReadOnlyList<string> result = SerialPortHelpers.NormalizeAndSortPortNames(raw);

        result.Should().Equal("COM1", "com2", "COM3", "COM10", "/dev/ttyUSB0");
    }

    [Fact]
    public void SerialPortOption_DisplayName_ShowsControllerNameInParenthesesWhenPresent()
    {
        new SerialPortOption("COM3").DisplayName.Should().Be("COM3");
        new SerialPortOption("COM3", "").DisplayName.Should().Be("COM3");
        new SerialPortOption("COM3", "   ").DisplayName.Should().Be("COM3");
        new SerialPortOption("COM3", "grblHAL").DisplayName.Should().Be("COM3 (grblHAL)");
        new SerialPortOption("COM3", " MyLathe ").DisplayName.Should().Be("COM3 (MyLathe)");
    }
}
