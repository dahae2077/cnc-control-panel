/*
 * MillingWizardUiTests.cs - part of GrblPilot UI tests
 *
 * The milling wizard as the operator gets it: its tab on the rail, the operation pictures, the drawing
 * with a box on every dimension line, the step-by-step picture of the cut, the program they add up to,
 * and the load that hands that program to the job and takes the operator to it.
 *
 * v0.02 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GrblPilot.Core.Job;
using GrblPilot.Core.Milling;
using GrblPilot.App.Features.Milling;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The wizard's own page, driven through the real shell. The surface audits cover its ids and its wiring;
/// what is checked here is the thing only a rendered page can show — that the operation pictures, the
/// drawing and its dimension boxes are on screen, that they change with the operation, and that the load
/// reaches the job the rest of the app reads.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class MillingWizardUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>Every control the operator works with on the page as it opens, by automation id.</summary>
    private static readonly string[] PanelIds =
    [
        "milling.view",
        "milling.radio.face", "milling.radio.rect", "milling.radio.round",
        "milling.radio.slot", "milling.radio.contour", "milling.radio.drill",
        // The sizes live on the drawing's dimension lines …
        "milling.preview", "milling.dim.width", "milling.dim.height", "milling.dim.depth",
        // … and the cut settings in the corner box beside it.
        "milling.field.toolDiameter", "milling.field.stepDown", "milling.field.stepOver",
        "milling.field.feed", "milling.field.plungeFeed", "milling.field.safeZ",
        "milling.field.spindleRpm",
        "milling.preview.steps",
        "milling.text.summary", "milling.text.gcode", "milling.button.load",
    ];

    /// <summary>The operation pictures, with the choice each one labels.</summary>
    private static readonly (string Icon, string Radio)[] OperationPictures =
    [
        ("milling.icon.face", "milling.radio.face"),
        ("milling.icon.rect", "milling.radio.rect"),
        ("milling.icon.round", "milling.radio.round"),
        ("milling.icon.slot", "milling.radio.slot"),
        ("milling.icon.contour", "milling.radio.contour"),
        ("milling.icon.drill", "milling.radio.drill"),
    ];

    [Fact]
    public void TheMilllingTab_ShowsTheWizard() =>
        RunScenario("milling-panel", (session, artifacts) =>
        {
            session.Ui.SelectTab("shell.tab.milling");
            session.Ui.SelectTab("milling.tab.cam");

            session.Main.MainTabIndex.Should().Be(2, "the wizard is the rail's third screen");

            foreach (string id in PanelIds)
            {
                session.Ui.IsVisibleAndSized(id).Should().BeTrue(
                    $"'{id}' must be on screen: {session.Ui.Describe(id)}");
            }

            // The pictures are the drawings this app ships, and each has painted: an icon whose
            // drawing never resolved lays out perfectly and shows nothing, which is exactly what a
            // build cannot see. Whether they *look* right is the vision pass on the PNG below — pixel
            // counting answers "was something drawn" and nothing more (Support/Pixels.cs).
            foreach ((string icon, string radio) in OperationPictures)
            {
                var picture = session.Ui.Require<Image>(icon);

                picture.Source.Should().BeOfType<DrawingImage>(
                    $"'{icon}' must be a vector drawing, not an image file that may be missing");
                session.Ui.IsVisibleAndSized(icon).Should().BeTrue(
                    $"'{icon}' must be laid out inside '{radio}'");
                Painted(session, picture).Should().BeGreaterThan(100,
                    $"'{icon}' must have painted its strokes inside '{radio}'");
            }

            // The program itself is on screen, not only in the view model.
            Program(session).Should().Contain("G21").And.Contain("M30");

            // The drawing too: the block has really been drawn (not merely laid out).
            var drawing = session.Ui.Require<MillingDrawingPanel>("milling.preview");

            Painted(session, drawing, Color.FromRgb(0x1F, 0x1F, 0x1F)).Should().BeGreaterThan(1000,
                "the block must have been drawn, not only laid out");

            // A page shot of its own, so the pictures can be looked at rather than only counted.
            string page = Path.Combine(artifacts.Root, "milling-wizard.png");
            session.Ui.CaptureElement("milling.view", page);
            Output.WriteLine($"milling wizard page: {page}");

            session.Ui.Capture(artifacts.ScreenPath);
        });

    /// <summary>
    /// The operation decides which measurements the drawing asks for: a round pocket is measured by its
    /// diameter, and the area's width goes off the drawing rather than sitting there meaning nothing.
    /// </summary>
    [Fact]
    public void ChoosingARoundPocket_SwapsTheMeasurements() =>
        RunScenario("milling-operation", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.milling");
            session.Ui.SelectTab("milling.tab.cam");

            session.Ui.IsVisibleAndSized("milling.dim.width").Should().BeTrue();
            session.Ui.IsVisibleAndSized("milling.dim.diameter").Should().BeFalse(
                "a facing pass is not measured by a hole's diameter");

            // The radio is a command, not just a state: pressing it is what picks the operation.
            session.Ui.Invoke("milling.radio.round");

            session.Main.Milling.Operation.Should().Be(MillingOperation.CircularPocket);
            session.Ui.IsVisibleAndSized("milling.dim.diameter").Should().BeTrue();
            session.Ui.IsVisibleAndSized("milling.dim.width").Should().BeFalse(
                "a round pocket is measured by its diameter, so no width box is on the drawing");
            Program(session).Should().Contain("round pocket");
        });

    /// <summary>
    /// A number is committed when the operator says so — Enter, or the box being left — and not on every
    /// keystroke: typing "100" is one change, not three.
    /// </summary>
    [Fact]
    public void TypingANumber_DoesNotRebuildUntilItIsCommitted() =>
        RunScenario("milling-commit", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.milling");
            session.Ui.SelectTab("milling.tab.cam");
            string before = Program(session);

            session.Ui.SetValue("milling.dim.width", "100");
            session.Ui.Pump();

            Program(session).Should().Be(before,
                "typing must not rebuild for '1' and then '10' on the way to '100'");
            session.Main.Milling.Width.Should().Be(100, "the width already was 100, so nothing changed");

            session.Ui.SetValue("milling.dim.width", "42");
            session.Ui.Key("milling.dim.width", Key.Enter);

            session.Main.Milling.Width.Should().Be(42, "Enter commits the number");
            Program(session).Should().Contain("face 42x50");
        });

    /// <summary>
    /// Typing a number and committing it rebuilds the program on the spot, and the load hands that program
    /// to the job: it becomes the loaded program, named in the job bar and startable from the main
    /// screen's cycle start — while the machine stays where it is.
    /// </summary>
    [Fact]
    public void TheLoadButton_HandsTheShownProgramToTheJob() =>
        RunScenario("milling-load", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.milling");
            session.Ui.SelectTab("milling.tab.cam");

            session.Ui.SetValue("milling.dim.width", "20");
            session.Ui.Key("milling.dim.width", Key.Enter);
            session.Ui.SetValue("milling.dim.depth", "1");
            session.Ui.Key("milling.dim.depth", Key.Enter);

            string shown = Program(session);
            shown.Should().Contain("face 20x50", "the preview follows the number that was typed");
            shown.Should().Contain("G1 Z-1 F100", "and the depth with it");

            session.Ui.Invoke("milling.button.load");

            session.Ui.WaitFor(() => session.Job.TotalLines > 0, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the job must pick the program up\n{session.DumpState()}");

            IJobRunner runner = session.Services.GetRequiredService<IJobRunner>();
            runner.Lines.Should().Equal(shown.Split(Environment.NewLine),
                "the job holds exactly the program the wizard showed");
            runner.State.Should().Be(JobState.Idle, "the wizard loads; starting belongs to cycle start");

            session.Job.TotalLines.Should().Be(runner.TotalLines);
            session.Job.FileName.Should().NotBeNullOrEmpty("the job bar names the generated program");
            session.Job.CanStart.Should().BeTrue("a generated program is started like a file");
        });

    /// <summary>
    /// Loading also takes the operator to the main screen: the program is run from there, so the wizard
    /// does not leave them on its own page wondering where it went.
    /// </summary>
    [Fact]
    public void TheLoadButton_TakesTheOperatorToTheMainScreen() =>
        RunScenario("milling-load-navigates", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.milling");
            session.Ui.SelectTab("milling.tab.cam");
            session.Main.MainTabIndex.Should().Be(2, "the wizard was the screen in front");

            session.Ui.Invoke("milling.button.load");
            session.Ui.Pump();

            session.Main.MainTabIndex.Should().Be(0, "loading shows the screen the program is run from");
            session.Ui.Require<TabControl>("shell.tabs.main").SelectedIndex.Should().Be(0);
        });

    /// <summary>The program the GCode box is showing, as the operator reads it.</summary>
    private static string Program(UiSession session) =>
        session.Ui.Require<TextBox>("milling.text.gcode").Text;

    /// <summary>
    /// The pixels of <paramref name="element"/> that are not <paramref name="background"/> — what it
    /// actually drew, measured inside the region it occupies.
    /// </summary>
    /// <remarks>
    /// Measured through the shown window, not by rendering the element on its own: the element's offset
    /// from its parent is carried into a lone render and its pixels are lost, and the panels do not sit at
    /// the window's origin (<see cref="Pixels.CountNonBackground(Window, Color, Rect?)"/> documents that).
    /// </remarks>
    private static int Painted(UiSession session, FrameworkElement element,
                               Color background = default)
    {
        Point origin = element
            .TransformToAncestor((Visual)session.Window.Content)
            .Transform(new Point(0, 0));

        Color colour = background == default ? Color.FromRgb(0x2A, 0x2A, 0x2A) : background;

        return Pixels.CountNonBackground(session.Window, colour, new Rect(origin, element.RenderSize));
    }
}
