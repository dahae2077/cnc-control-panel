/*
 * ExecutedLineToForegroundConverterTests.cs - part of GrblPilot UI tests
 *
 * The program listing's row colour: behind the controller is dimmed, the line it is on is green while
 * the job runs, and the rest keeps the theme's own colour. Deliberately not the selection colour — the
 * selected row keeps its highlight and only its text says what the run is doing.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GrblPilot.Wpf.App.Converters;

namespace GrblPilot.UITests.Converters;

/// <summary>The listing's colour rule, as arithmetic (no window involved).</summary>
public class ExecutedLineToForegroundConverterTests
{
    private readonly ExecutedLineToForegroundConverter _converter = new();

    private object Convert(uint lineNumber, int executedLine, bool running) =>
        _converter.Convert([lineNumber, executedLine, running], typeof(Brush), null, CultureInfo.InvariantCulture);

    [Fact]
    public void TheLineTheControllerIsOn_IsGreen()
    {
        var brush = Convert(3, 3, running: true).Should().BeOfType<SolidColorBrush>().Subject;

        brush.Color.G.Should().BeGreaterThan(brush.Color.R, "green, not the selection's blue");
        brush.Color.G.Should().BeGreaterThan(brush.Color.B);
    }

    [Fact]
    public void LinesBehindTheController_AreDimmed()
    {
        var executed = Convert(2, 3, running: true).Should().BeOfType<SolidColorBrush>().Subject;
        var pending = Convert(4, 3, running: true);

        executed.Color.R.Should().Be(executed.Color.G).And.Be(executed.Color.B, "grey, not a hue");
        pending.Should().Be(DependencyProperty.UnsetValue,
            "a line still to come keeps the theme's own foreground");
    }

    [Fact]
    public void NothingIsGreenWhenNothingIsRunning()
    {
        // The job finished (or was stopped): the reached part stays dimmed, nothing is "in progress".
        Convert(3, 3, running: false).Should().Be(DependencyProperty.UnsetValue);
        Convert(2, 3, running: false).Should().BeOfType<SolidColorBrush>();
    }

    [Fact]
    public void BeforeAnythingHasRun_TheListingIsUntouched()
    {
        Convert(1, 0, running: false).Should().Be(DependencyProperty.UnsetValue);
        Convert(1, 0, running: true).Should().Be(DependencyProperty.UnsetValue);
    }
}
