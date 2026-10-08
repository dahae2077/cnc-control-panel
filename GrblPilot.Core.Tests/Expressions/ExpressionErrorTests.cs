using GrblPilot.Core.Expressions;

namespace GrblPilot.Core.Tests.Expressions;

/// <summary>
/// A malformed expression is an error, not a crash. The evaluator could read past the end of the line
/// — it walked the text the way the original C code walked a NUL-terminated string — and threw an
/// IndexOutOfRangeException instead of returning a failure. A program with a broken expression would
/// have taken down whatever was reading it, which is the viewer's loader on a background thread.
/// </summary>
public class ExpressionErrorTests
{
    private readonly IMachine _machine = Substitute.For<IMachine>();

    [Theory]
    [InlineData("[1 +]")]      // the operator has nothing after it
    [InlineData("[1 +")]       // the bracket never closes
    [InlineData("[")]          // nothing but the bracket
    [InlineData("[]")]         // an expression with no value in it
    public void AnIncompleteExpression_IsReportedRatherThanThrown(string expression)
    {
        var evaluator = new NGCExpr(_machine);
        int pos = 0;

        evaluator.ReadParameter(expression, ref pos, out double value).Should().NotBe(OpStatus.OK);
    }
}
