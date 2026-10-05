/*
 * NumericFieldViewModelTests.cs - part of GrblPilot integration tests
 *
 * The arithmetic of the numeric entry field (the NumericUpDown replacement, R14). No window is
 * involved: the logic lives in GrblPilot.UI so it can be pinned down here.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Globalization;
using FluentAssertions;
using GrblPilot.UI.Controls;
using Xunit;

namespace GrblPilot.IntegrationTests.Controls;

/// <summary>Parsing, clamping, stepping and formatting of a numeric field.</summary>
public sealed class NumericFieldViewModelTests
{
    private static NumericFieldViewModel FeedRate() => new()
    {
        Minimum = 1,
        Maximum = 5000,
        Increment = 10,
        DecimalPlaces = 0,
        Value = 50,
    };

    [Fact]
    public void ParsingATypedNumber_SetsTheValue()
    {
        var field = FeedRate();

        field.Text = "1234";

        field.Value.Should().Be(1234);
    }

    [Fact]
    public void TypingOutsideTheBounds_ClampsTheValue_ButKeepsWhatWasTyped()
    {
        var field = FeedRate();

        field.Text = "7000";

        // The value is what the machine will use, so it is inside the bounds…
        field.Value.Should().Be(5000);

        // …while the box still shows the entry: it is rewritten by Commit, so the operator can see
        // their own typing until they leave the field.
        field.Text.Should().Be("7000");

        field.Commit();

        field.Text.Should().Be("5000");
    }

    [Fact]
    public void TypingSomethingThatIsNotANumber_LeavesTheValueAlone()
    {
        var field = FeedRate();

        field.Text = "abc";

        field.Value.Should().Be(50);
        field.Text.Should().Be("abc", "the operator's typing is theirs until they commit");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("-")]
    [InlineData("1.2.3")]
    public void HalfTypedText_IsNotANumber(string text)
    {
        NumericFieldViewModel.TryParse(text, out _).Should().BeFalse();
    }

    [Fact]
    public void SteppingUpAndDown_MovesByTheIncrement()
    {
        var field = FeedRate();

        field.StepUpCommand.Execute(null);
        field.Value.Should().Be(60);

        field.StepDownCommand.Execute(null);
        field.Value.Should().Be(50);
    }

    [Fact]
    public void Stepping_StopsAtTheBounds()
    {
        var field = FeedRate();

        field.Value = 4995;
        field.StepUpCommand.Execute(null);
        field.Value.Should().Be(5000);

        field.Value = 5;
        field.StepDownCommand.Execute(null);
        field.Value.Should().Be(1);
    }

    [Fact]
    public void SettingTheValueItselfIsClamped()
    {
        var field = FeedRate();

        field.Value = 99999;
        field.Value.Should().Be(5000);

        field.Value = -10;
        field.Value.Should().Be(1);
    }

    [Fact]
    public void NarrowingTheBounds_ReclampsTheValue()
    {
        var field = FeedRate();
        field.Value = 4000;

        field.Maximum = 1000;

        field.Value.Should().Be(1000);
        field.Text.Should().Be("1000", "the field shows what it will use");
    }

    [Fact]
    public void TheTextFollowsTheValue_WithTheConfiguredDigits()
    {
        var field = new NumericFieldViewModel
        {
            Minimum = 0.1,
            Maximum = 500,
            Increment = 0.1,
            DecimalPlaces = 1,
            Value = 10,
        };

        field.Text.Should().Be("10.0");

        field.StepUpCommand.Execute(null);
        field.Text.Should().Be("10.1");
    }

    [Fact]
    public void AnIncrementOfZero_IsRefused()
    {
        var field = FeedRate();

        field.Increment = 0;

        field.Increment.Should().Be(1, "a step of nothing would make the spinner dead");
    }

    [Fact]
    public void NumbersWrittenWithAComma_AreUnderstoodInSuchACulture()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            var field = new NumericFieldViewModel { DecimalPlaces = 2, Value = 0 };
            field.Text = "1,5";

            field.Value.Should().Be(1.5);

            field.Commit();
            field.Text.Should().Be("1,50", "the box shows the number in the culture's own notation");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void NumbersWrittenWithADot_AreUnderstoodInSuchACulture()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;

        try
        {
            // G-code and the settings files write a dot whatever the operator's culture is.
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            var field = new NumericFieldViewModel { DecimalPlaces = 2, Value = 0 };
            field.Text = "1.5";

            field.Value.Should().Be(1.5);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
