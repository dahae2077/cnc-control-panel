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
        var pending = Convert(4, 3, running: true).Should().BeOfType<SolidColorBrush>().Subject;

        executed.Color.R.Should().Be(executed.Color.G).And.Be(executed.Color.B, "grey, not a hue");
        pending.Color.R.Should().Be(0xE0, "a line still to come keeps the head's light text colour");
    }

    [Fact]
    public void NothingIsGreenWhenNothingIsRunning()
    {
        // The job finished (or was stopped): the reached part stays dimmed, nothing is "in progress".
        Convert(3, 3, running: false).Should().BeOfType<SolidColorBrush>().Which.Color.R
            .Should().Be(0xE0, "the last line is no longer 'the line being cut'");
        Convert(2, 3, running: false).Should().BeOfType<SolidColorBrush>();
    }

    [Fact]
    public void BeforeAnythingHasRun_TheListingIsUntouched()
    {
        Color pending = ((SolidColorBrush)Convert(1, 0, running: false)).Color;

        ((SolidColorBrush)Convert(1, 0, running: true)).Color.Should().Be(pending,
            "nothing has been reached, so nothing is coloured");
    }

    /// <summary>
    /// Readability is the point of the colours: on the listing's own surface every state has to be
    /// legible (the operator reported black-on-grey while the surface was still the theme's).
    /// </summary>
    [Theory]
    [InlineData(0x1E, 0x1E, 0x1E)]
    [InlineData(0x2D, 0x2D, 0x2D)]
    public void EveryState_IsLegibleOnTheListingSurface(byte r, byte g, byte b)
    {
        var surface = Color.FromRgb(r, g, b);

        Contrast.Ratio(ColorOf(Convert(2, 3, running: true)), surface).Should().BeGreaterThanOrEqualTo(3.0,
            "a dimmed line must still be readable");
        Contrast.Ratio(ColorOf(Convert(4, 3, running: true)), surface).Should().BeGreaterThanOrEqualTo(4.5,
            "a line still to come must be comfortably readable");
        Contrast.Ratio(ColorOf(Convert(3, 3, running: true)), surface).Should().BeGreaterThanOrEqualTo(4.5,
            "the line being cut must be read at a glance");
    }

    private static Color ColorOf(object brush) => ((SolidColorBrush)brush).Color;
}
