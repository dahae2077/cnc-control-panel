using GrblPilot.Core.Expressions;

namespace GrblPilot.Core.Tests.Expressions;

/// <summary>
/// Parameter assignment as a program writes it: <c>#1 = 5</c> and <c>#&lt;name&gt; = 5</c>, with spaces.
/// The reader used to expect the '=' to touch the word it follows, so the assignment was skipped and the
/// parameter kept its old value — or took the NaN a failed read hands back, which then made every later
/// <c>X#1</c> unparseable. A loop that counts a parameter (<c>#1 = [#1 + 1]</c>) is the shape that needs
/// this most.
/// </summary>
public class ParameterAssignmentTests
{
    private readonly IMachine _machine = Substitute.For<IMachine>();

    [Fact]
    public void ANumericAssignment_IsReadWithSpacesAroundTheSign()
    {
        var evaluator = new NGCExpr(_machine);
        int pos = 0;

        evaluator.ReadSetParameter("#1 = 5", ref pos).Should().Be(OpStatus.OK);
        evaluator.GetNumberedParameter(1).Should().Be(5d);
    }

    [Fact]
    public void ANumericAssignment_IsReadWithoutSpaces()
    {
        var evaluator = new NGCExpr(_machine);
        int pos = 0;

        evaluator.ReadSetParameter("#2=-1.5", ref pos).Should().Be(OpStatus.OK);
        evaluator.GetNumberedParameter(2).Should().Be(-1.5d);
    }

    [Fact]
    public void AnAssignment_ReadsTheExpressionItIsGiven()
    {
        var evaluator = new NGCExpr(_machine);
        evaluator.SetNumberedParameter(1, 3d);

        int pos = 0;

        // The expression is what the brackets hold: text outside them is not part of the value.
        evaluator.ReadSetParameter("#1 = [[#1 + 2] * 2]", ref pos).Should().Be(OpStatus.OK);

        evaluator.GetNumberedParameter(1).Should().Be(10d);
    }

    [Fact]
    public void ANamedAssignment_IsReadWithSpacesAroundTheSign()
    {
        var evaluator = new NGCExpr(_machine);
        int pos = 0;

        evaluator.ReadSetParameter("#<depth> = -1.5", ref pos).Should().Be(OpStatus.OK);
        evaluator.GetNamedParameter("depth").Should().Be(-1.5d);
    }

    [Fact]
    public void ALineThatIsNotAnAssignment_ReadsNothing()
    {
        var evaluator = new NGCExpr(_machine);
        int pos = 0;

        evaluator.ReadSetParameter("#1", ref pos).Should().NotBe(OpStatus.OK);
    }
}
