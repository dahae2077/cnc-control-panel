using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Tests.GCode.Viewer;

/// <summary>
/// G43 / G43.1 / G49 — the tool length offset a program applies. The controller reports its work
/// offsets but not its tool table, so the offset a <c>G43 H…</c> names is the one the operator's
/// table holds. Applying an offset must not move the tool: it re-reads where the program sits,
/// exactly as selecting a coordinate system or cancelling a G92 does.
/// </summary>
public class GCodeEmulatorToolLengthTests
{
    /// <summary>An emulator whose tool table knows one tool, its length in millimetres.</summary>
    private static GCodeEmulator Emulator(int tool, double length)
    {
        var emulator = new GCodeEmulator();
        emulator.SetToolLength(tool, length);
        emulator.SetStartPosition(new Point3D(0d, 0d, 0d));

        return emulator;
    }

    private static List<RunAction> Run(GCodeEmulator emulator, params string[] blocks) =>
        emulator.Execute(ViewerTestSupport.Parse(blocks)).ToList();

    [Fact]
    public void G43_AppliesTheLengthTheToolTableHolds()
    {
        var emulator = Emulator(1, -50d);

        List<RunAction> moves = Run(emulator, "G43 H1", "G0 Z-5");

        moves.Should().HaveCount(1, "G43 re-reads the position, it is not a move");
        moves[0].Start.Z.Should().Be(0d, "applying a tool length does not move the tool");
        moves[0].End.Z.Should().Be(-55d, "program Z-5 with a 50mm tool length");
    }

    [Fact]
    public void G43_ForAToolTheTableDoesNotHave_AppliesNothing()
    {
        var emulator = Emulator(1, -50d);

        List<RunAction> moves = Run(emulator, "G43 H9", "G0 Z-5");

        moves.Single().End.Z.Should().Be(-5d, "the table holds no length for tool 9");
    }

    [Fact]
    public void G43_WithoutAnHWord_AppliesNothing()
    {
        // Which tool's length applies would have to come from the tool in the spindle, and the
        // parser does not carry that on the token — so a block that names no tool looks up nothing.
        var emulator = Emulator(1, -50d);

        List<RunAction> moves = Run(emulator, "G43", "G0 Z-5");

        moves.Single().End.Z.Should().Be(-5d);
    }

    [Fact]
    public void G49_CancelsTheToolLengthOffset()
    {
        var emulator = Emulator(1, -50d);

        List<RunAction> moves = Run(emulator, "G43 H1", "G49", "G0 Z-5");

        moves.Single().End.Z.Should().Be(-5d, "the offset was cancelled, so the program is back at machine Z-5");
    }

    [Fact]
    public void G43_InAnInchProgram_AppliesTheTableLengthInProgramUnits()
    {
        // The table holds millimetres, as the rest of the app does. The program's own numbers are
        // inches after G20, and the offset has to be the same distance in them.
        var emulator = Emulator(1, -25.4d);

        List<RunAction> moves = Run(emulator, "G20", "G43 H1", "G0 Z-1");

        moves.Single().End.Z.Should().BeApproximately(-2d, 1e-9, "program Z-1 inch with a 1 inch tool length");
    }

    [Fact]
    public void G431_ReReadsThePositionWithoutMovingTheTool()
    {
        var emulator = new GCodeEmulator();

        List<RunAction> moves = Run(emulator, "G0 Z10", "G43.1 Z-2", "G1 Z0 F100");

        moves.Should().HaveCount(2);
        moves[1].Start.Z.Should().Be(10d, "G43.1 does not move the tool");
        moves[1].End.Z.Should().Be(-2d, "program Z0 with a -2 dynamic offset");
    }

    [Fact]
    public void G431_Twice_SetsTheOffsetInsteadOfAddingToIt()
    {
        var emulator = new GCodeEmulator();

        List<RunAction> moves = Run(emulator, "G43.1 Z-2", "G43.1 Z-2", "G0 Z-5");

        moves.Single().End.Z.Should().Be(-7d, "the dynamic offset is set, so applying it twice is not -4");
    }

    [Fact]
    public void G43_ThenAMove_ReachesWhereTheProgramSays()
    {
        // What a tool length offset is for: with it applied, the program's Z0 is the work's
        // surface instead of wherever the tool happens to hang.
        var emulator = Emulator(1, -50d);

        List<RunAction> moves = Run(emulator, "G43 H1", "G1 Z-5 F100");

        moves.Last().End.Z.Should().Be(-55d, "program Z-5 with a 50mm tool length");
    }

    [Fact]
    public void G432_AddsToTheOffsetInForce()
    {
        // G43.2 is the "apply an additional offset" form: what it carries adds to the offset the
        // block before it set, which is how a shim's thickness stacks on the tool's own length.
        var emulator = new GCodeEmulator();

        List<RunAction> moves = Run(emulator, "G43.1 Z-1", "G43.2 Z-0.5", "G0 Z-5");

        moves.Single().End.Z.Should().Be(-6.5d, "program Z-5 with a -1.5 offset");
    }
}
