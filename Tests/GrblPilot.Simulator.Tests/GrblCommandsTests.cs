using Xunit;

namespace GrblPilot.Simulator.Tests;

public class GrblCommandsTests
{
    [Theory]
    [InlineData(0x18, true)]  // CMD_RESET
    [InlineData(0x19, true)]  // CMD_STOP
    [InlineData(0x03, true)]  // CMD_EXIT
    [InlineData(0x80, true)]  // CMD_STATUS_REPORT
    [InlineData(0x81, true)]  // CMD_CYCLE_START
    [InlineData(0x82, true)]  // CMD_FEED_HOLD
    [InlineData(0x87, true)]  // CMD_STATUS_REPORT_ALL
    [InlineData(0x90, true)]  // CMD_OVERRIDE_FEED_RESET
    [InlineData(0x9A, true)]  // CMD_OVERRIDE_SPINDLE_COARSE_PLUS
    [InlineData(0xA4, true)]  // CMD_PROBE_CONNECTED_TOGGLE
    [InlineData(0xFF, true)]  // high byte
    [InlineData(0x20, false)] // space
    [InlineData(0x41, false)] // 'A'
    [InlineData(0x0D, false)] // CR
    [InlineData(0x0A, false)] // LF
    [InlineData(0x30, false)] // '0'
    [InlineData(0x7F, false)] // DEL (just below 0x80)
    [InlineData(0x00, false)] // nul
    [InlineData(0x01, false)] // not 0x03, 0x18, 0x19
    public void IsRealTimeCommand_CorrectlyClassifies(byte b, bool expected)
    {
        Assert.Equal(expected, GrblCommands.IsRealTimeCommand(b));
    }

    [Fact]
    public void All_Defined_RT_Commands_AreRecognized()
    {
        var rtCommands = new byte[]
        {
            GrblCommands.CMD_RESET,
            GrblCommands.CMD_STOP,
            GrblCommands.CMD_STATUS_REPORT,
            GrblCommands.CMD_CYCLE_START,
            GrblCommands.CMD_FEED_HOLD,
            GrblCommands.CMD_STATUS_REPORT_ALL,
            GrblCommands.CMD_SAFETY_DOOR,
            GrblCommands.CMD_JOG_CANCEL,
            GrblCommands.CMD_OVERRIDE_FEED_RESET,
            GrblCommands.CMD_OVERRIDE_FEED_COARSE_PLUS,
            GrblCommands.CMD_OVERRIDE_FEED_COARSE_MINUS,
            GrblCommands.CMD_OVERRIDE_SPINDLE_RESET,
            GrblCommands.CMD_OVERRIDE_SPINDLE_COARSE_PLUS,
            GrblCommands.CMD_OVERRIDE_SPINDLE_COARSE_MINUS,
            GrblCommands.CMD_OVERRIDE_SPINDLE_STOP,
            GrblCommands.CMD_OVERRIDE_COOLANT_FLOOD_TOGGLE,
            GrblCommands.CMD_OVERRIDE_COOLANT_MIST_TOGGLE,
            GrblCommands.CMD_AUTO_REPORTING_TOGGLE,
            GrblCommands.CMD_OVERRIDE_FAN0_TOGGLE,
        };

        foreach (var cmd in rtCommands)
        {
            Assert.True(GrblCommands.IsRealTimeCommand(cmd),
                $"Expected 0x{cmd:X2} to be recognized as real-time command");
        }
    }

    [Fact]
    public void All_RT_Overrides_HaveUniqueValues()
    {
        var values = new byte[]
        {
            GrblCommands.CMD_OVERRIDE_FEED_RESET,
            GrblCommands.CMD_OVERRIDE_FEED_COARSE_PLUS,
            GrblCommands.CMD_OVERRIDE_FEED_COARSE_MINUS,
            GrblCommands.CMD_OVERRIDE_FEED_FINE_PLUS,
            GrblCommands.CMD_OVERRIDE_FEED_FINE_MINUS,
            GrblCommands.CMD_OVERRIDE_RAPID_RESET,
            GrblCommands.CMD_OVERRIDE_RAPID_MEDIUM,
            GrblCommands.CMD_OVERRIDE_RAPID_LOW,
            GrblCommands.CMD_OVERRIDE_SPINDLE_RESET,
            GrblCommands.CMD_OVERRIDE_SPINDLE_COARSE_PLUS,
            GrblCommands.CMD_OVERRIDE_SPINDLE_COARSE_MINUS,
            GrblCommands.CMD_OVERRIDE_SPINDLE_FINE_PLUS,
            GrblCommands.CMD_OVERRIDE_SPINDLE_FINE_MINUS,
            GrblCommands.CMD_OVERRIDE_SPINDLE_STOP,
        };

        Assert.Equal(values.Length, values.Distinct().Count());
    }
}
