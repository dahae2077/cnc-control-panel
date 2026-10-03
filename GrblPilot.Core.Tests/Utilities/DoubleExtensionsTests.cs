/*
 * DoubleExtensionsTests.cs - part of ioSender Core test library
 *
 * v0.01 / 2025-06-20
 */

using GrblPilot.Core.Utilities;

namespace GrblPilot.Core.Tests.Utilities;

public class DoubleExtensionsTests
{
    [Fact]
    public void ToInvariantString_UsesPeriodAsDecimalSeparator()
    {
        var result = 3.14.ToInvariantString();
        result.Should().Be("3.14");
    }

    [Fact]
    public void Assign_NewValue_ReturnsTrue()
    {
        double holder = 5.0;
        var changed = DoubleExtensions.Assign(10.0, ref holder);
        changed.Should().BeTrue();
        holder.Should().Be(10.0);
    }

    [Fact]
    public void Assign_SameValue_ReturnsFalse()
    {
        double holder = 5.0;
        var changed = DoubleExtensions.Assign(5.0, ref holder);
        changed.Should().BeFalse();
    }

    [Fact]
    public void Assign_NaNToNaN_ReturnsFalse()
    {
        double holder = double.NaN;
        var changed = DoubleExtensions.Assign(double.NaN, ref holder);
        changed.Should().BeFalse();
    }

    [Fact]
    public void Parse_ValidNumber_ReturnsValue()
    {
        var result = DoubleExtensions.Parse("3.14");
        result.Should().Be(3.14);
    }

    [Fact]
    public void Parse_InvalidString_ReturnsNaN()
    {
        var result = DoubleExtensions.Parse("abc");
        result.Should().Be(double.NaN);
    }

    [Fact]
    public void Parse_Null_ReturnsNaN()
    {
        var result = DoubleExtensions.Parse(null!);
        result.Should().Be(double.NaN);
    }

    [Fact]
    public void ParseList_CommaSeparated_ParsesAll()
    {
        var result = DoubleExtensions.ParseList("1.0,2.5,3.0");
        result.Should().Equal(1.0, 2.5, 3.0);
    }
}
