/*
 * WindowFittingUiTests.cs - part of GrblPilot UI tests
 *
 * Phase 5 acceptance for the work-area cap: the arithmetic is pinned down without a window, and the
 * shell is measured against the monitor it actually opened on.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using GrblPilot.Wpf.App.Controls;
using GrblPilot.Wpf.App.Shell;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>Fitting a window to the work area of the monitor it opens on.</summary>
[Collection(UiCollection.Name)]
public sealed class WindowFittingUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Theory]
    [InlineData(1920, 1080, 1920, 1040, 1920, 1040)]  // a taskbar takes the last 40 rows
    [InlineData(1920, 1080, 1366, 768, 1366, 768)]    // a smaller screen shrinks the window
    [InlineData(1920, 1080, 2560, 1400, 1920, 1080)]  // room to spare never enlarges it
    [InlineData(1920, 1080, 1920, 1080, 1920, 1080)]  // exact fit
    public void Fitting_CapsTheRequestToTheWorkArea(
        double requestedWidth, double requestedHeight,
        double workWidth, double workHeight,
        double expectedWidth, double expectedHeight)
    {
        Size fitting = WindowFitting.Fitting(
            new Size(requestedWidth, requestedHeight), new Size(workWidth, workHeight));

        fitting.Should().Be(new Size(expectedWidth, expectedHeight));
    }

    [Fact]
    public void TheShellAsksToBeFittedToTheWorkArea() =>
        RunScenario("window-fitting-wired", (session, _) =>
        {
            WindowFitting.GetFitToWorkArea(session.Window).Should().BeTrue(
                "without this the window opens at 1920x1080 whatever the screen offers");
        });

    [Fact]
    public void TheShellFitsTheMonitorItOpenedOn() =>
        RunScenario("window-fitting-applied", (session, artifacts) =>
        {
            MainWindow window = session.Window;
            Size workArea = WindowFitting.WorkAreaOf(window);

            // The monitor has to be readable, otherwise the assertion below would be vacuous.
            workArea.Width.Should().BeGreaterThan(0, "the window has a handle and a monitor");
            workArea.Height.Should().BeGreaterThan(0);

            // The requested 1920x1080 is capped, but the minimum size wins over a screen smaller than
            // that — the window cannot be shrunk below it (MinWidth/MinHeight in MainWindow.xaml).
            window.Width.Should().BeLessThanOrEqualTo(Math.Max(workArea.Width, window.MinWidth));
            window.Height.Should().BeLessThanOrEqualTo(Math.Max(workArea.Height, window.MinHeight));

            // And the cap really is what is on screen, not just the Width/Height property.
            window.ActualWidth.Should().BeLessThanOrEqualTo(Math.Max(workArea.Width, window.MinWidth) + 1);

            session.Ui.Capture(artifacts.ScreenPath);
            Output.WriteLine($"monitor work area: {workArea.Width}x{workArea.Height}, " +
                             $"window: {window.ActualWidth:F0}x{window.ActualHeight:F0}");

            // This machine's work area (2560x1408) fits the requested 1920x1080, so the cap above is a
            // no-op. Asking for more than the monitor offers makes the P/Invoke path visible: the window
            // is cut back to the work area that was really read from the monitor.
            window.Width = workArea.Width + 500;
            window.Height = workArea.Height + 500;
            WindowFitting.Apply(window);

            window.Width.Should().Be(workArea.Width);
            window.Height.Should().Be(workArea.Height);
        });

    [Fact]
    public void ApplyingItToAWindowWithNoHandle_IsHarmless() =>
        RunScenario("window-fitting-no-handle", (session, _) =>
        {
            // A window that was never shown has no HWND: the work area is unknown, so nothing is
            // changed rather than the size being written as garbage.
            WindowFitting.WorkAreaOf(session.Window).Should().NotBe(default(Size));

            var unshown = new Window { Width = 800, Height = 600 };
            WindowFitting.WorkAreaOf(unshown).Should().Be(default(Size));
            WindowFitting.Apply(unshown);
            unshown.Width.Should().Be(800);
            unshown.Height.Should().Be(600);
        });
}
