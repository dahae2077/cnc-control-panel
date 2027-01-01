/*
 * DroCoordinateFormatTests.cs - part of GrblPilot integration tests
 *
 * Contract: the DRO text has exactly the chosen decimals, a fixed width and no negative zero.
 */

using System.Globalization;
using GrblPilot.UI.Features.MachineStatus;

namespace GrblPilot.IntegrationTests.ViewModel;

public sealed class DroCoordinateFormatTests
{
    [Theory]
    [InlineData(12.3456, 0, 5, "   12")]
    [InlineData(12.3456, 1, 5, "   12.3")]
    [InlineData(12.3456, 3, 5, "   12.346")]
    [InlineData(12.3456, 4, 5, "   12.3456")]
    [InlineData(-1234.567, 3, 5, "-1234.567")]
    [InlineData(-360, 2, 4, "-360.00")]
    [InlineData(12.3456, 2, 0, "12.35")]
    [InlineData(-0.04, 1, 0, "0.0")]
    [InlineData(-0.4, 0, 0, "0")]
    [InlineData(-0.05, 2, 0, "-0.05")]
    [InlineData(1.5, 9, 0, "1.5000")]
    [InlineData(1.6, -1, 0, "2")]
    public void Format_WritesTheChosenDecimals(double value, int decimals, int width, string expected) =>
        DroCoordinateFormat.Format(value, decimals, width, CultureInfo.InvariantCulture).Should().Be(expected);

    [Fact]
    public void DecimalPlaces_NotifyAndStayInRange()
    {
        var dro = new DroViewModel();
        var changed = new List<string?>();
        dro.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        dro.DecimalPlaces.Should().Be(3);

        dro.DecimalPlaces = 1;
        changed.Should().Equal(nameof(DroViewModel.DecimalPlaces));

        dro.DecimalPlaces = 42;
        dro.DecimalPlaces.Should().Be(DroCoordinateFormat.MaxDecimalPlaces);
    }
}
