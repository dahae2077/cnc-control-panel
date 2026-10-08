using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Tests.GCode.Viewer;

/// <summary>
/// The emulator tracks modal machine state (plane, distance mode, feed, spindle, coolant)
/// as it walks tokens. That state used to be private with no reader, so the C# compiler
/// flagged parts of it as dead (CS0414/CS0649). It is now exposed as read-only properties
/// for the pending viewer path, and these tests pin the token -> state mapping so the
/// properties cannot silently stop tracking.
/// </summary>
public class GCodeEmulatorStateTests
{
    private static GCodeEmulator CreateEmulator() => new();

    /// <summary>Runs the given blocks through the parser and then the emulator.</summary>
    private static GCodeEmulator Emulate(params string[] blocks)
    {
        var parser = new GCodeParser(new NGCExpr(Substitute.For<IMachine>()));
        var tokens = new List<GCodeToken>();
        foreach (var block in blocks)
            tokens.AddRange(parser.ParseBlock(block).Tokens);

        var emulator = CreateEmulator();
        emulator.SetStartPosition(new Point3D(0, 0, 0));
        emulator.Execute(tokens).ToList(); // Execute is lazy; force the walk
        return emulator;
    }

    [Fact]
    public void FeedrateAndSpindleSpeed_AreTracked()
    {
        var emulator = Emulate("G1 X10 F250", "S1200");

        emulator.Feedrate.Should().Be(250);
        emulator.SpindleRpm.Should().Be(1200);
    }

    [Fact]
    public void SpindleDirection_IsTracked_FromM3AndM5()
    {
        Emulate("M3").SpindleState.Should().Be(SpindleState.CW);
        Emulate("M4").SpindleState.Should().Be(SpindleState.CCW);
        Emulate("M3", "M5").SpindleState.Should().Be(SpindleState.Off);
    }

    [Fact]
    public void Coolant_IsTracked_FromM7M8M9()
    {
        Emulate("M7").CoolantState.Should().Be(CoolantState.Mist);
        Emulate("M8").CoolantState.Should().Be(CoolantState.Flood);
        Emulate("M7", "M8").CoolantState.Should().HaveFlag(CoolantState.Mist).And.HaveFlag(CoolantState.Flood);
        Emulate("M8", "M9").CoolantState.Should().Be(CoolantState.Off);
    }

    [Fact]
    public void PlaneAndDistanceMode_AreTracked()
    {
        var emulator = Emulate("G18", "G91");

        emulator.Plane.Should().Be(Plane.XZ);
        emulator.IsRelative.Should().BeTrue();
    }

    [Fact]
    public void State_IsReset_BetweenRuns()
    {
        var emulator = Emulate("M3", "M8", "F100", "G91");

        emulator.Execute([]).ToList();

        emulator.SpindleState.Should().Be(SpindleState.Off);
        emulator.CoolantState.Should().Be(CoolantState.Off);
        emulator.Feedrate.Should().Be(0);
        emulator.IsRelative.Should().BeFalse();
    }
}
