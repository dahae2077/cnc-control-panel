using GrblPilot.Core.GCode.Program;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Tests.GCode.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Tests.GCode.Program;

/// <summary>
/// Pins what a program <em>does</em> rather than what it says: a subroutine's moves happen where it is
/// called, a loop's as often as it runs, and a conditional resolves from the program's own parameters.
/// The preview draws this and the run's expected time is built from it, so a construct that is not
/// expanded would quietly under-report the work — the failure this whole step exists to prevent.
/// </summary>
public class GCodeProgramCompilerTests
{
    /// <summary>The moves the machine will make, in the order it will make them.</summary>
    private static List<RunAction> Moves(params string[] lines) => ViewerTestSupport.Moves(lines);

    /// <summary>The linear moves of a compiled program, in execution order.</summary>
    private static List<GCLinearMotion> Moves(GCodeProgram program) =>
        program.Tokens.OfType<GCLinearMotion>().ToList();

    [Fact]
    public void ASubroutineRunsWhereItIsCalled_NotWhereItIsWritten()
    {
        List<RunAction> moves = Moves(
            "O100 sub",
            "G1 X5 F100",
            "O100 endsub",
            "G1 X1 F100",
            "M98 P100",
            "G1 X2 F100");

        moves.Should().HaveCount(3, "the definition itself runs nothing");
        moves[0].End.X.Should().Be(1d);
        moves[1].End.X.Should().Be(5d, "the subroutine ran where it was called");
        moves[2].End.X.Should().Be(2d);
    }

    [Fact]
    public void ACallThatAsksForRepeats_RunsTheBodyThatManyTimes()
    {
        // The subroutine is written after the program end, which is where an M98-style program puts
        // it: it is reached by the call and by nothing else.
        List<RunAction> moves = Moves(
            "G91",
            "M98 P100 L3",
            "M30",
            "O100",
            "G1 X1 F100",
            "M99");

        moves.Should().HaveCount(3);
        moves[^1].End.X.Should().Be(3d, "three passes of one millimetre");
    }

    [Fact]
    public void AWhileLoop_RunsUntilItsConditionFails()
    {
        List<RunAction> moves = Moves(
            "#1 = 0",
            "G91",
            "O200 while [#1 LT 3]",
            "G1 X1 F100",
            "#1 = [#1 + 1]",
            "O200 endwhile");

        moves.Should().HaveCount(3, "the loop runs while the parameter it counts is below three");
        moves[^1].End.X.Should().Be(3d);
    }

    [Fact]
    public void ARepeatLoop_RunsTheBodyTheNumberOfTimesItAsksFor()
    {
        List<RunAction> moves = Moves(
            "G91",
            "O300 repeat [4]",
            "G1 X1 F100",
            "O300 endrepeat");

        moves.Should().HaveCount(4);
        moves[^1].End.X.Should().Be(4d);
    }

    [Fact]
    public void AnIf_TakesTheBranchItsConditionPicks()
    {
        List<RunAction> moves = Moves(
            "#1 = 1",
            "O400 if [#1 EQ 0]",
            "G1 X5 F100",
            "O400 else",
            "G1 X2 F100",
            "O400 endif");

        moves.Single().End.X.Should().Be(2d, "the condition is false, so the else branch runs");
    }

    [Fact]
    public void AnElseIf_IsDecidedInOrder()
    {
        List<RunAction> moves = Moves(
            "#1 = 1",
            "O500 if [#1 EQ 0]",
            "G1 X5 F100",
            "O500 elseif [#1 EQ 1]",
            "G1 X7 F100",
            "O500 else",
            "G1 X9 F100",
            "O500 endif");

        moves.Single().End.X.Should().Be(7d);
    }

    [Fact]
    public void ANestedConditional_InsideALoop_ResolvesPerPass()
    {
        List<RunAction> moves = Moves(
            "#1 = 0",
            "G91",
            "O600 while [#1 LT 2]",
            "O601 if [#1 EQ 1]",
            "G1 X10 F100",
            "O601 else",
            "G1 X1 F100",
            "O601 endif",
            "#1 = [#1 + 1]",
            "O600 endwhile");

        moves.Should().HaveCount(2);
        moves[0].End.X.Should().Be(1d, "the first pass takes the else branch");
        moves[1].End.X.Should().Be(11d, "the second pass takes the if branch");
    }

    [Fact]
    public void TheWorkACallDoes_IsAttributedToTheLineThatCalledIt()
    {
        // The sender counts the lines it has sent, so the line a call sits on is the one a listing
        // shows as running — and the one the time belongs to.
        GCodeProgram program = ViewerTestSupport.Compile(
            "M98 P100",
            "G1 X1 F100",
            "M30",
            "O100",
            "G1 X5 F100",
            "M99");

        List<GCLinearMotion> moves = Moves(program);

        moves.Should().HaveCount(2);
        program.TryGetSourceLine(moves[0].LineNumber, out int first).Should().BeTrue();
        first.Should().Be(0, "the subroutine's move belongs to the line that called it");
        program.TryGetSourceLine(moves[1].LineNumber, out int second).Should().BeTrue();
        second.Should().Be(1);
    }

    [Fact]
    public void AProgramEnd_StopsTheProgramWhereItIs()
    {
        List<RunAction> moves = Moves(
            "G1 X1 F100",
            "M30",
            "G1 X9 F100");

        moves.Should().HaveCount(1, "nothing after the program end runs on its own");
    }

    [Fact]
    public void ACallToASubroutineTheProgramDoesNotHave_IsReported()
    {
        GCodeProgram program = ViewerTestSupport.Compile("M98 P999", "G1 X1 F100");

        program.Issues.Should().Contain(new GCodeFlowIssue(GCodeFlowProblem.UnknownSubroutine, 0));
        Moves(program).Should().HaveCount(1, "the rest of the program still compiles");
    }

    [Fact]
    public void AnUnsupportedFlowWord_IsReported()
    {
        // DO/END, GOTO, BREAK, CONTINUE, ALARM and ERROR are not expanded: reporting them is what
        // keeps a program that uses one from being read as if it ran once.
        GCodeProgram program = ViewerTestSupport.Compile("O700 do 1", "G1 X1 F100", "O700 end 1");

        program.Issues.Select(issue => issue.Problem)
            .Should().Contain(GCodeFlowProblem.UnsupportedKeyword);
    }

    [Fact]
    public void ALoopThatNeverEnds_IsStoppedAtTheLimit()
    {
        IGCodeProgramCompiler compiler = ViewerTestSupport.CreateCompiler(new GCodeFlowLimits { MaxBlocks = 50 });

        GCodeProgram program = compiler.Compile(["O800 while [1]", "G91 G1 X1 F100", "O800 endwhile"]);

        program.Issues.Should().ContainSingle(issue => issue.Problem == GCodeFlowProblem.TooManyBlocks);
        program.Tokens.Should().HaveCountLessThan(60, "the expansion stopped at the limit");
    }

    [Fact]
    public void ASubroutineThatCallsItself_IsStoppedAtTheDepthLimit()
    {
        GCodeProgram program = ViewerTestSupport.Compile(
            "M98 P900",
            "O900",
            "M98 P900",
            "M99");

        program.Issues.Should().Contain(issue => issue.Problem == GCodeFlowProblem.TooDeep);
    }

    [Fact]
    public void AConditionThatDoesNotRead_SkipsTheBodyAndIsReported()
    {
        // #<depth> was never set, so there is nothing to decide the branch with.
        GCodeProgram program = ViewerTestSupport.Compile(
            "O910 if [#<depth> LT 3]",
            "G1 X5 F100",
            "O910 endif",
            "M30",
            "G1 X7 F100");

        program.Issues.Should().Contain(issue => issue.Problem == GCodeFlowProblem.BadExpression);
        Moves(program).Should().BeEmpty();
    }

    [Fact]
    public void APlainProgram_CompilesExactlyAsItIsWritten()
    {
        GCodeProgram program = ViewerTestSupport.Compile("G21", "G0 X0 Y0", "G1 X10 F100", "M2");

        program.IsComplete.Should().BeTrue();
        program.TryGetSourceLine(program.Tokens[^1].LineNumber, out int line).Should().BeTrue();
        line.Should().Be(3, "the last block came from the last line");
    }
}
