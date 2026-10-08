using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode;

namespace GrblPilot.UnitTests.Expressions;

/// <summary>
/// Tests for the NGC expression evaluator (NGCExpr). These lock down the
/// behaviour of the tokenizer/evaluator before any refactoring of it.
/// Bracket syntax: "[...]" delimits an expression and "[...]" also supplies
/// function arguments; "(...)" is not an expression grouping.
/// </summary>
public class NGCExprTests
{
    private readonly IMachine _machine = Substitute.For<IMachine>();

    private NGCExpr Create() => new(_machine);

    private static OpStatus Eval(NGCExpr evaluator, string input, out double value)
    {
        int pos = 0;
        return evaluator.Eval(input, ref pos, out value);
    }

    [Fact]
    public void Eval_ComputesMultiplicationBeforeAddition()
    {
        var e = Create();

        Eval(e, "[1+2*3]", out double v).Should().Be(OpStatus.OK);
        v.Should().Be(7.0);
    }

    [Fact]
    public void Eval_ComputesSubtractionAndDivision()
    {
        var e = Create();

        Eval(e, "[10-6/2]", out double v).Should().Be(OpStatus.OK);
        v.Should().Be(7.0);
    }

    [Fact]
    public void Eval_HandlesUnaryMinus()
    {
        var e = Create();

        Eval(e, "[-5+2]", out double v).Should().Be(OpStatus.OK);
        v.Should().Be(-3.0);
    }

    [Fact]
    public void Eval_HandlesFloatingPoint()
    {
        var e = Create();

        Eval(e, "[1.5*2]", out double v).Should().Be(OpStatus.OK);
        v.Should().Be(3.0);
    }

    [Fact]
    public void Eval_SupportsFunctionsWithBracketArguments()
    {
        var e = Create();

        Eval(e, "[SQRT[16]]", out double sqrt).Should().Be(OpStatus.OK);
        sqrt.Should().Be(4.0);

        Eval(e, "[ABS[-3]]", out double abs).Should().Be(OpStatus.OK);
        abs.Should().Be(3.0);
    }

    [Fact]
    public void Eval_DivisionByZero_ReportsError()
    {
        var e = Create();

        Eval(e, "[1/0]", out _).Should().Be(OpStatus.ExpressionDivideByZero);
        e.LastError.Should().Be(OpStatus.ExpressionDivideByZero);
    }

    [Fact]
    public void Eval_ParenthesesAreNotExpressionGrouping()
    {
        // Documented behaviour: "(...)" is not a grouping operator in NGC
        // expressions, only "[...]" is.
        var e = Create();

        Eval(e, "[(1+2)*3]", out _).Should().Be(OpStatus.BadNumberFormat);
    }

    [Fact]
    public void Eval_FunctionWithParenthesisArgument_ReportsSyntaxError()
    {
        var e = Create();

        Eval(e, "[SQRT(16)]", out _).Should().Be(OpStatus.ExpressionSyntaxError);
    }

    [Fact]
    public void Eval_UnbracketedInput_ReadsOnlyALeadingNumber()
    {
        // Eval expects a bracketed expression; without brackets it just reads
        // the leading number and stops.
        var e = Create();

        int pos = 0;
        e.Eval("1+2", ref pos, out double v).Should().Be(OpStatus.OK);
        v.Should().Be(1.0);
        pos.Should().Be(1);
    }

    [Fact]
    public void NumberedParameter_RoundTrips()
    {
        var e = Create();

        e.SetNumberedParameter(1, 42.0);

        e.GetNumberedParameter(1).Should().Be(42.0);
        Eval(e, "[#1]", out double referenced).Should().Be(OpStatus.OK);
        referenced.Should().Be(42.0);
    }

    [Fact]
    public void NamedParameter_RoundTrips()
    {
        var e = Create();

        e.SetNamedParameter("foo", 7.0);

        e.NamedParameterExists("foo").Should().BeTrue();
        e.NamedParameterExists("bar").Should().BeFalse();
        e.GetNamedParameter("foo").Should().Be(7.0);
        Eval(e, "[#<foo>]", out double referenced).Should().Be(OpStatus.OK);
        referenced.Should().Be(7.0);
    }

    [Fact]
    public void ReadParameter_ResolvesNumberedReference()
    {
        var e = Create();
        e.SetNumberedParameter(3, 12.5);

        int pos = 0;
        e.ReadParameter("#3", ref pos, out double value).Should().Be(OpStatus.OK);

        value.Should().Be(12.5);
        pos.Should().Be(2);
    }

    [Fact]
    public void ReadParameter_ReportsWasExpression()
    {
        var e = Create();
        int pos = 0;

        e.ReadParameter("[1+2]", ref pos, out double value).Should().Be(OpStatus.OK);

        value.Should().Be(3.0);
        e.WasExpression.Should().BeTrue();
    }

    [Fact]
    public void GetNamedParameter_SelectedTool_WithNumericCode_ReturnsIt()
    {
        var machine = Substitute.For<IMachine>();
        machine.SelectedTool.Returns(new ToolInfo { Code = "3" });
        var e = new NGCExpr(machine);

        e.GetNamedParameter(NamedParam.selected_tool).Should().Be(3.0);
    }

    [Fact]
    public void GetNamedParameter_SelectedTool_WithNonNumericCode_ReturnsMinusOne()
    {
        // Tool codes come from the controller; a named tool must not abort
        // evaluation of the surrounding expression.
        var machine = Substitute.For<IMachine>();
        machine.SelectedTool.Returns(new ToolInfo { Code = "probe" });
        var e = new NGCExpr(machine);

        e.GetNamedParameter(NamedParam.selected_tool).Should().Be(-1.0);
    }

    [Fact]
    public void GetNamedParameter_Overrides_ComeFromTheMachine()
    {
        var machine = Substitute.For<IMachine>();
        machine.FeedOverride.Returns(150d);
        machine.SpindleOverride.Returns(80d);
        machine.FeedHold.Returns(true);
        var e = new NGCExpr(machine);

        e.GetNamedParameter(NamedParam.feed_override).Should().Be(150d);
        e.GetNamedParameter(NamedParam.speed_override).Should().Be(80d);
        e.GetNamedParameter(NamedParam.feed_hold).Should().Be(1d);
        e.GetNamedParameter(NamedParam.adaptive_feed).Should().Be(0d, "grbl has no adaptive feed");
    }

    [Fact]
    public void GetNamedParameter_FeedHold_IsZeroWhenNotHeld()
    {
        var machine = Substitute.For<IMachine>();
        machine.FeedHold.Returns(false);
        var e = new NGCExpr(machine);

        e.GetNamedParameter(NamedParam.feed_hold).Should().Be(0d);
    }

    [Fact]
    public void GetNamedParameter_AbsolutePosition_ReadsEachAxisOffTheMachine()
    {
        // These used to fall through to the default case and report 'not a number'.
        var machine = Substitute.For<IMachine>();
        machine.GetPosition(0).Returns(1d);
        machine.GetPosition(3).Returns(4d);
        machine.GetPosition(6).Returns(7d);
        var e = new NGCExpr(machine);

        e.GetNamedParameter(NamedParam.abs_x).Should().Be(1d);
        e.GetNamedParameter(NamedParam.abs_a).Should().Be(4d, "the fourth axis");
        e.GetNamedParameter(NamedParam.abs_u).Should().Be(7d, "the seventh axis");
    }

    [Fact]
    public void GetNamedParameter_Uvw_ReadTheMachinePosition()
    {
        // These were hardcoded zero, which hid the secondary axes from a program.
        var machine = Substitute.For<IMachine>();
        machine.GetPosition(6).Returns(7d);
        machine.GetPosition(7).Returns(8d);
        machine.GetPosition(8).Returns(9d);
        var e = new NGCExpr(machine);

        e.GetNamedParameter(NamedParam.u).Should().Be(7d);
        e.GetNamedParameter(NamedParam.v).Should().Be(8d);
        e.GetNamedParameter(NamedParam.w).Should().Be(9d);
    }

    [Fact]
    public void IsStartOfExpression_DetectsBracketAndHash()
    {
        var e = Create();

        e.IsStartOfExpression("[1]", 0).Should().BeTrue();
        e.IsStartOfExpression("X1", 1).Should().BeFalse();
    }

    [Fact]
    public void GetNamedParameter_HomedStateAndAxes_ReadTheMachine()
    {
        var machine = Substitute.For<IMachine>();
        machine.HomedState.Returns(GrblPilot.Core.Protocol.HomedState.Homed);
        machine.HomedAxes.Returns(7);
        var e = new NGCExpr(machine);

        e.GetNamedParameter(NamedParam.homed_state).Should().Be(1d);
        e.GetNamedParameter(NamedParam.homed_axes).Should().Be(7d);
    }

    [Fact]
    public void GetNamedParameter_HomedState_IsZeroWhenNotHomed()
    {
        var machine = Substitute.For<IMachine>();
        machine.HomedState.Returns(GrblPilot.Core.Protocol.HomedState.Unknown);
        var e = new NGCExpr(machine);

        e.GetNamedParameter(NamedParam.homed_state).Should().Be(0d);
    }

    [Fact]
    public void GetNamedParameter_EveryKnownName_ResolvesToANumber()
    {
        // A name that fell through the switch returned NaN, and NaN makes the expression using it
        // silently false instead of reporting a problem to the program. Every name the enum lists
        // has to answer with a number: the machine's when the model knows it, a documented neutral
        // value when the controller has nothing to say.
        var e = Create();

        foreach (NamedParam param in Enum.GetValues<NamedParam>())
        {
            if (param == NamedParam.NGCParamLast)
                continue; // the end marker, not a parameter

            e.GetNamedParameter(param).Should().NotBe(double.NaN, $"#<_{param}> must resolve to a number");
        }
    }

    [Fact]
    public void NumberedParameter_ProbePosition_ReadsEachAxisOffTheMachine()
    {
        // #5061..#5069 used to come from a static stub that nobody filled in, so a program probing
        // its work offset read zero for every axis.
        var machine = Substitute.For<IMachine>();
        machine.GetProbePosition(0).Returns(1d);
        machine.GetProbePosition(2).Returns(3d);
        machine.ProbeSucceeded.Returns(true);
        var e = new NGCExpr(machine);

        e.GetNumberedParameter(5061).Should().Be(1d);
        e.GetNumberedParameter(5063).Should().Be(3d);
        e.GetNumberedParameter(5070).Should().Be(1d);
    }

    [Fact]
    public void NumberedParameter_ProbeResult_IsZeroBeforeAnyProbe()
    {
        var e = new NGCExpr(Substitute.For<IMachine>());

        e.GetNumberedParameter(5070).Should().Be(0d);
    }

    [Fact]
    public void NumberedParameter_ToolNumber_ReadsTheMachine()
    {
        var machine = Substitute.For<IMachine>();
        machine.Tool.Returns(5);
        var e = new NGCExpr(machine);

        e.GetNumberedParameter(5400).Should().Be(5d);
    }

    [Fact]
    public void NamedParameter_ToolTableSize_CountsTheOperatorsTable()
    {
        // #<_tool_table_size> is the number of entries in the tool table. The app's table belongs to
        // the tools panel and reaches Core, and this evaluator, through IToolLengthSource.
        var table = Substitute.For<GrblPilot.Core.GCode.Viewer.IToolLengthSource>();
        table.GetToolLengths().Returns(new Dictionary<int, double> { [1] = 0d, [2] = 5d, [7] = 1d });
        var e = new NGCExpr(Substitute.For<IMachine>(), table);

        e.GetNamedParameter(NamedParam.tool_table_size).Should().Be(3d);
    }

    [Fact]
    public void NamedParameter_ToolTableSize_IsZeroWithoutATable()
    {
        var e = new NGCExpr(Substitute.For<IMachine>());

        e.GetNamedParameter(NamedParam.tool_table_size).Should().Be(0d);
    }

    [Fact]
    public void NumberedParameter_M66Result_HasNoResultToReport()
    {
        // grbl/grblHAL has no M66 (wait on a digital input), so nothing ever sets #5399. It answers
        // -1 — the value a failed M66 leaves in LinuxCNC — so a program gating on "ok" reads no,
        // rather than a 0 that would look like success.
        var e = new NGCExpr(Substitute.For<IMachine>());

        e.GetNumberedParameter(5399).Should().Be(-1d);
    }

    [Fact]
    public void NamedParameter_Pockets_HaveNoPocketToReport()
    {
        // This app's tool table is keyed by tool number, not by pocket, so there is no pocket these
        // could name. They keep LinuxCNC's "none" values instead of inventing one.
        var e = new NGCExpr(Substitute.For<IMachine>());

        e.GetNamedParameter(NamedParam.current_pocket).Should().Be(0d);
        e.GetNamedParameter(NamedParam.selected_pocket).Should().Be(-1d);
    }
}