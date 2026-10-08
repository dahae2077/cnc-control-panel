using GrblPilot.Core.GCode.Program;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Tests.GCode.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Tests.GCode.Program;

/// <summary>
/// Pins G65 macro calls: the macro runs where it is called, its arguments arrive as the local
/// parameters it is written against (A is #1 … Z is #26), and a macro that calls another one keeps its
/// own. A call whose arguments are not passed would draw and time the macro's body with whatever the
/// parameters happened to hold — silently, which is the failure this covers.
/// </summary>
public class GCodeMacroCallTests
{
    /// <summary>The moves the machine will make, in the order it will make them.</summary>
    private static List<RunAction> Moves(params string[] lines) => ViewerTestSupport.Moves(lines);

    [Fact]
    public void AMacroCall_PassesItsArgumentsAsLocalParameters()
    {
        List<RunAction> moves = Moves(
            "G65 P1000 X5 Y3",
            "M30",
            "O1000",
            "G1 X#24 Y#25 F100",
            "M99");

        moves.Single().End.Should().Be(new Point3D(5d, 3d, 0d), "X is the macro's #24, Y its #25");
    }

    [Fact]
    public void TwoCalls_EachSeeTheirOwnArguments()
    {
        List<RunAction> moves = Moves(
            "G65 P1000 X5",
            "G65 P1000 X9",
            "M30",
            "O1000",
            "G1 X#24 F100",
            "M99");

        moves.Should().HaveCount(2);
        moves[0].End.X.Should().Be(5d);
        moves[1].End.X.Should().Be(9d, "the second call's argument is the one in force");
    }

    [Fact]
    public void AMacroThatCallsAnother_KeepsItsOwnArguments()
    {
        // The inner call's arguments must not be left behind for the outer macro to read.
        List<RunAction> moves = Moves(
            "G65 P2000 X5",
            "M30",
            "O2000",
            "G65 P3000 X9",
            "G1 X#24 F100",
            "M99",
            "O3000",
            "G1 Y#24 F100",
            "M99");

        moves.Should().HaveCount(2);
        moves[0].End.Y.Should().Be(9d, "the inner macro's own argument");
        moves[1].End.X.Should().Be(5d, "the outer macro's argument, handed back by the inner return");
    }

    [Fact]
    public void AMacroCallWithARepeat_RunsTheBodyThatManyTimes()
    {
        List<RunAction> moves = Moves(
            "G65 P1000 L3 X1",
            "M30",
            "O1000",
            "G91 G1 X#24 F100",
            "M99");

        moves.Should().HaveCount(3);
        moves[^1].End.X.Should().Be(3d, "three passes of the argument's one millimetre");
    }

    [Fact]
    public void AMacroArgument_MayBeAnExpression()
    {
        List<RunAction> moves = Moves(
            "#1 = 4",
            "G65 P1000 X[#1 + 1]",
            "M30",
            "O1000",
            "G1 X#24 F100",
            "M99");

        moves.Single().End.X.Should().Be(5d, "the argument is read where the call is reached");
    }

    [Fact]
    public void AMacroCallToAnUnknownMacro_IsReported()
    {
        GCodeProgram program = ViewerTestSupport.Compile("G65 P999 X1", "G1 X1 F100");

        program.Issues.Should().Contain(new GCodeFlowIssue(GCodeFlowProblem.UnknownSubroutine, 0));
        program.Tokens.OfType<GCLinearMotion>().Should().HaveCount(1, "the rest of the program still compiles");
    }

    [Fact]
    public void AG65WithoutAMacroNumber_IsReported()
    {
        // G65 P is what names the macro; without it the call names nothing and cannot be expanded.
        GCodeProgram program = ViewerTestSupport.Compile("G65 X5", "G1 X1 F100");

        program.Issues.Select(issue => issue.Problem)
            .Should().Contain(GCodeFlowProblem.UnsupportedKeyword);
    }

    [Fact]
    public void AnArgumentThatDoesNotRead_IsReported()
    {
        GCodeProgram program = ViewerTestSupport.Compile(
            "G65 P1000 X[1 +]",
            "M30",
            "O1000",
            "G1 X#24 F100",
            "M99");

        program.Issues.Should().Contain(issue => issue.Problem == GCodeFlowProblem.BadExpression);
    }

    [Fact]
    public void ACallerSettingAMacroParameter_StillSeesItAfterTheCall()
    {
        // The locals are handed back on return, so a program that keeps its own numbers in #1..#33
        // is not disturbed by a macro call passing through them.
        List<RunAction> moves = Moves(
            "#1 = 7",
            "G65 P1000 X5",
            "G1 Y#1 F100",
            "M30",
            "O1000",
            "G1 X#24 F100",
            "M99");

        moves.Should().HaveCount(2);
        moves[^1].End.Y.Should().Be(7d, "the caller's own #1 is back after the macro returns");
    }
}
