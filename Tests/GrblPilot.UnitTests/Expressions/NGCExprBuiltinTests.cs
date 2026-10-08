using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode;

namespace GrblPilot.UnitTests.Expressions;

/// <summary>
/// Tests for the NGC expression built-in functions. The expected values were
/// established by running the evaluator; angles are in degrees.
/// </summary>
public class NGCExprBuiltinTests
{
    private readonly IMachine _machine = Substitute.For<IMachine>();

    /// <summary>Evaluate a bracketed expression and require success.</summary>
    private double Eval(string expression)
    {
        var evaluator = new NGCExpr(_machine);
        int pos = 0;
        var status = evaluator.Eval(expression, ref pos, out double value);

        status.Should().Be(OpStatus.OK, $"'{expression}' should evaluate");
        return value;
    }

    private OpStatus EvalStatus(string expression)
    {
        var evaluator = new NGCExpr(_machine);
        int pos = 0;
        return evaluator.Eval(expression, ref pos, out _);
    }

    [Fact]
    public void Trigonometry_UsesDegrees()
    {
        Eval("[SIN[30]]").Should().BeApproximately(0.5, 1e-6);
        Eval("[COS[60]]").Should().BeApproximately(0.5, 1e-6);
        Eval("[TAN[45]]").Should().BeApproximately(1.0, 1e-6);
    }

    [Fact]
    public void InverseTrigonometry_ReturnsDegrees()
    {
        Eval("[ASIN[1]]").Should().BeApproximately(90.0, 1e-6);
        Eval("[ACOS[0]]").Should().BeApproximately(90.0, 1e-6);
    }

    [Fact]
    public void Atan_TakesTwoBracketArguments()
    {
        // LinuxCNC spells ATAN as ATAN[arg]/[den]; a single argument is a syntax error.
        Eval("[ATAN[1]/[1]]").Should().BeApproximately(45.0, 1e-6);
        EvalStatus("[ATAN[1]]").Should().Be(OpStatus.ExpressionSyntaxError);
    }

    [Fact]
    public void ExpAndLog()
    {
        Eval("[EXP[0]]").Should().Be(1.0);
        Eval("[EXP[1]]").Should().BeApproximately(Math.E, 1e-9);
        Eval("[LN[1]]").Should().Be(0.0);
        Eval("[LN[EXP[2]]]").Should().BeApproximately(2.0, 1e-9);
    }

    [Fact]
    public void FixAndFup_TruncateTowardsZeroDirection()
    {
        Eval("[FIX[1.7]]").Should().Be(1.0);
        Eval("[FUP[1.2]]").Should().Be(2.0);
        Eval("[FUP[-1.2]]").Should().Be(-1.0);
        Eval("[FIX[-1.2]]").Should().Be(-2.0);
    }

    [Fact]
    public void Round_RoundsHalfAwayFromZero()
    {
        Eval("[ROUND[2.4]]").Should().Be(2.0);
        Eval("[ROUND[2.6]]").Should().Be(3.0);
        Eval("[ROUND[-2.5]]").Should().Be(-3.0);
    }

    [Fact]
    public void Round_HandlesValuesBeyondTheIntegerRange()
    {
        // Rounding used to go through an int cast, which overflows for a large argument and hands
        // back a wrong number (3000000000 came back as -2147483648).
        Eval("[ROUND[3000000000]]").Should().Be(3000000000d);
        Eval("[ROUND[2147483648.6]]").Should().Be(2147483649d);
        Eval("[ROUND[-3000000000.4]]").Should().Be(-3000000000d);
    }

    [Fact]
    public void AbsAndSqrt()
    {
        Eval("[ABS[-3]]").Should().Be(3.0);
        Eval("[SQRT[9]]").Should().Be(3.0);
    }

    [Theory]
    [InlineData("[ACOS[2]]")]
    [InlineData("[ASIN[-2]]")]
    [InlineData("[LN[0]]")]
    [InlineData("[LN[-1]]")]
    [InlineData("[SQRT[-1]]")]
    public void OutOfRangeArguments_ReportArgumentOutOfRange(string expression)
    {
        EvalStatus(expression).Should().Be(OpStatus.ExpressionArgumentOutOfRange);
    }

    [Fact]
    public void UnknownFunction_ReportsUnknownOp()
    {
        EvalStatus("[BOGUS[1]]").Should().Be(OpStatus.ExpressionUknownOp);
    }
}