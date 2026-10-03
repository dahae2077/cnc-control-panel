using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode;

namespace GrblPilot.Core.Tests.Expressions;

/// <summary>
/// Tests for the NGC expression operators. Expressing a comparison or a logical
/// operator is what G-code flow control (IF / WHILE) depends on, so both the
/// operators and the whitespace around them must work.
/// </summary>
public class NGCExprOperatorTests
{
    private readonly IMachine _machine = Substitute.For<IMachine>();

    private double Eval(string expression)
    {
        var evaluator = new NGCExpr(_machine);
        int pos = 0;
        var status = evaluator.Eval(expression, ref pos, out double value);

        status.Should().Be(OpStatus.OK, $"'{expression}' should evaluate");
        return value;
    }

    [Theory]
    [InlineData("[1 EQ 1]", 1.0)]
    [InlineData("[1 EQ 2]", 0.0)]
    [InlineData("[1 NE 2]", 1.0)]
    [InlineData("[1 NE 1]", 0.0)]
    [InlineData("[1 LT 2]", 1.0)]
    [InlineData("[2 LT 1]", 0.0)]
    [InlineData("[1 LE 1]", 1.0)]
    [InlineData("[2 LE 1]", 0.0)]
    [InlineData("[2 GT 1]", 1.0)]
    [InlineData("[1 GT 2]", 0.0)]
    [InlineData("[1 GE 1]", 1.0)]
    [InlineData("[1 GE 2]", 0.0)]
    public void RelationalOperators_ReturnOneOrZero(string expression, double expected)
    {
        Eval(expression).Should().Be(expected);
    }

    [Theory]
    [InlineData("[1 AND 1]", 1.0)]
    [InlineData("[1 AND 0]", 0.0)]
    [InlineData("[0 AND 0]", 0.0)]
    [InlineData("[1 OR 0]", 1.0)]
    [InlineData("[0 OR 0]", 0.0)]
    [InlineData("[1 OR 2]", 1.0)]
    [InlineData("[1 XOR 0]", 1.0)]
    [InlineData("[1 XOR 1]", 0.0)]
    [InlineData("[3 XOR 1]", 0.0)]
    public void LogicalOperators_ReturnOneOrZero(string expression, double expected)
    {
        Eval(expression).Should().Be(expected);
    }

    [Theory]
    [InlineData("[7 MOD 3]", 1.0)]
    [InlineData("[7.5 MOD 2]", 1.5)]
    [InlineData("[8 MOD 4]", 0.0)]
    public void Modulo(string expression, double expected)
    {
        Eval(expression).Should().BeApproximately(expected, 1e-9);
    }

    [Theory]
    [InlineData("[2**3]", 8.0)]
    [InlineData("[2 ** 3]", 8.0)]
    [InlineData("[3**2]", 9.0)]
    public void Power(string expression, double expected)
    {
        Eval(expression).Should().BeApproximately(expected, 1e-9);
    }

    [Fact]
    public void WhitespaceAroundOperators_IsIgnored()
    {
        // The keyword operators are normally written with spaces; without this the
        // evaluator reported ExpressionUknownOp for every comparison.
        Eval("[1+2]").Should().Be(3.0);
        Eval("[ 1 + 2 ]").Should().Be(3.0);
        Eval("[ 1 EQ 1 ]").Should().Be(1.0);
        Eval("[  7  MOD  3 ]").Should().Be(1.0);
    }

    [Fact]
    public void ArithmeticPrecedence_IsHonoured()
    {
        Eval("[1+2*3]").Should().Be(7.0);
        Eval("[1+2*3-4/2]").Should().Be(5.0);
        Eval("[[1+2]*3]").Should().Be(9.0);
    }

    [Fact]
    public void UnarySignAndDivision()
    {
        Eval("[+5]").Should().Be(5.0);
        Eval("[3--2]").Should().Be(5.0);
        Eval("[10/4]").Should().Be(2.5);
        Eval("[-2+5]").Should().Be(3.0);
    }

    [Fact]
    public void ComparisonOfRelationalResults_Composes()
    {
        // Typical flow-control shape: IF [[#1 GT 0] AND [#2 LT 10]]
        Eval("[[3 GT 0] AND [2 LT 10]]").Should().Be(1.0);
        Eval("[[3 GT 0] AND [2 GT 10]]").Should().Be(0.0);
    }
}