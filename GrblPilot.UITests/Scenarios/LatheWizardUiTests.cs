/*
 * LatheWizardUiTests.cs - part of GrblPilot UI tests
 *
 * The lathe wizard as the operator gets it: its tab on the rail, the operation pictures, the drawing
 * with a box on every dimension line, the step-by-step picture of the cut, the program they add up to,
 * and the load that hands that program to the job and takes the operator to it.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GrblPilot.Core.Job;
using GrblPilot.Core.Lathe;
using GrblPilot.Wpf.App.Features.Lathe;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The wizard's own page, driven through the real shell. The surface audits cover its ids and its
/// wiring; what is checked here is the thing only a rendered page can show — that the operation
/// pictures, the drawing and its dimension boxes are on screen, that they change with the operation,
/// and that the load reaches the job the rest of the app reads.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class LatheWizardUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>Every control the operator meets on the page as it opens, by automation id.</summary>
    private static readonly string[] PanelIds =
    [
        "lathe.view",
        "lathe.radio.facing", "lathe.radio.turning", "lathe.radio.profiling",
        "lathe.radio.grooving", "lathe.radio.boring", "lathe.radio.threading",
        // The sizes live on the drawing's dimension lines …
        "lathe.preview", "lathe.dim.stockDiameter", "lathe.dim.depth",
        // … and the cut settings in the corner box beside it.
        "lathe.field.feed", "lathe.field.plungeFeed", "lathe.field.clearance",
        "lathe.radio.fixedSpeed", "lathe.radio.constantSurface", "lathe.field.spindleRpm",
        "lathe.preview.steps",
        "lathe.text.summary", "lathe.text.gcode", "lathe.button.load",
    ];

    /// <summary>The operation pictures, with the choice each one labels.</summary>
    private static readonly (string Icon, string Radio)[] OperationPictures =
    [
        ("lathe.icon.facing", "lathe.radio.facing"),
        ("lathe.icon.turning", "lathe.radio.turning"),
        ("lathe.icon.profiling", "lathe.radio.profiling"),
        ("lathe.icon.grooving", "lathe.radio.grooving"),
        ("lathe.icon.boring", "lathe.radio.boring"),
        ("lathe.icon.threading", "lathe.radio.threading"),
    ];

    [Fact]
    public void TheLatheTab_ShowsTheWizard() =>
        RunScenario("lathe-panel", (session, artifacts) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");

            session.Main.MainTabIndex.Should().Be(1, "the wizard is the rail's second screen");

            foreach (string id in PanelIds)
            {
                session.Ui.IsVisibleAndSized(id).Should().BeTrue(
                    $"'{id}' must be on screen: {session.Ui.Describe(id)}");
            }

            // The pictures are the drawings this app ships, and each has painted: an icon whose
            // drawing never resolved lays out perfectly and shows nothing, which is exactly what a
            // build cannot see. Whether they *look* right is the vision pass on the PNG below — pixel
            // counting answers "was something drawn" and nothing more.
            foreach ((string icon, string radio) in OperationPictures)
            {
                var picture = session.Ui.Require<Image>(icon);

                picture.Source.Should().BeOfType<DrawingImage>(
                    $"'{icon}' must be a vector drawing, not an image file that may be missing");
                session.Ui.IsVisibleAndSized(icon).Should().BeTrue(
                    $"'{icon}' must be laid out inside '{radio}'");
                Painted(session, picture, Color.FromRgb(0x2A, 0x2A, 0x2A)).Should().BeGreaterThan(100,
                    $"'{icon}' must have painted its strokes inside '{radio}'");
            }

            // The program itself is on screen, not only in the view model: a lathe program states its
            // units, its plane and its diameter mode.
            string shown = Program(session);

            shown.Should().Contain("G21").And.Contain("G18").And.Contain("G7").And.Contain("M30");

            // The drawing too: the material of the finished part has really been drawn (not merely laid
            // out), which is what the wizard's drawing is for.
            var drawing = session.Ui.Require<LatheDrawingPanel>("lathe.preview");

            Painted(session, drawing, Color.FromRgb(0x1F, 0x1F, 0x1F)).Should().BeGreaterThan(1000,
                "the finished part must have been drawn, not only laid out");

            // A page shot of its own, so the pictures can be looked at rather than only counted.
            string page = Path.Combine(artifacts.Root, "lathe-wizard.png");
            session.Ui.CaptureElement("lathe.view", page);
            Output.WriteLine($"lathe wizard page: {page}");

            session.Ui.Capture(artifacts.ScreenPath);
        });

    /// <summary>
    /// The sizes are typed onto the drawing: each dimension line carries a box, and the operation
    /// decides which ones there are.
    /// </summary>
    [Fact]
    public void TheDimensionBoxes_SitOnTheSizesTheOperationDraws() =>
        RunScenario("lathe-inline-dimensions", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");
            session.Ui.Invoke("lathe.radio.turning");

            // A turn is measured by its stock, its length and the size it comes down to.
            foreach (string id in new[] { "lathe.dim.stockDiameter", "lathe.dim.length", "lathe.dim.endDiameter" })
                session.Ui.IsVisibleAndSized(id).Should().BeTrue(
                    $"'{id}' must be on the drawing: {session.Ui.Describe(id)}");

            // A turn cuts no face, so the depth box is not on the drawing at all.
            session.Ui.IsVisibleAndSized("lathe.dim.depth").Should().BeFalse(
                "a turn has no face depth to measure");

            // A box edits the size it sits on: the drawing and the program follow it.
            session.Ui.SetValue("lathe.dim.length", "35");
            session.Ui.Key("lathe.dim.length", Key.Enter);

            session.Main.Lathe.Length.Should().Be(35);
            Program(session).Should().Contain("over 35", "the program is rebuilt from the box's number");
        });

    /// <summary>
    /// A number is committed when the operator says so — Enter, or the box being left — and not on
    /// every keystroke: typing "100" is one change, not three.
    /// </summary>
    [Fact]
    public void TypingANumber_DoesNotRebuildUntilItIsCommitted() =>
        RunScenario("lathe-commit", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");
            string before = Program(session);

            session.Ui.SetValue("lathe.dim.stockDiameter", "100");
            session.Ui.Pump();

            Program(session).Should().Be(before,
                "typing must not rebuild for '1' and then '10' on the way to '100'");
            session.Main.Lathe.StockDiameter.Should().Be(40, "uncommitted text is not the wizard's value");

            session.Ui.Key("lathe.dim.stockDiameter", Key.Enter);

            session.Main.Lathe.StockDiameter.Should().Be(100, "Enter commits the number");
            Program(session).Should().Contain("face Ø100");

            // Leaving the box commits too — that is the box's own LostFocus trigger, which a click
            // elsewhere raises. The harness window is never activated, so keyboard focus cannot be
            // moved here; the event the binding waits for is raised instead.
            session.Ui.SetValue("lathe.dim.stockDiameter", "42");
            session.Ui.Pump();

            var box = session.Ui.Require<TextBox>("lathe.dim.stockDiameter");
            box.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, box));
            session.Ui.Pump();

            session.Main.Lathe.StockDiameter.Should().Be(42, "leaving the box commits it");
        });

    /// <summary>
    /// The drawing is a manual in pictures: the stock it starts from, then one card per pass, each
    /// drawn — the series the operator reads the cut by.
    /// </summary>
    [Fact]
    public void TheDrawing_ShowsTheCutStepByStep() =>
        RunScenario("lathe-preview", (session, artifacts) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");

            // A turn is several passes over the stock, so there is a series to see.
            session.Ui.Invoke("lathe.radio.turning");
            session.Ui.SetValue("lathe.field.stepDown", "2");
            session.Ui.Key("lathe.field.stepDown", Key.Enter);

            List<LatheProfileView> cards = session.Ui.FindAll<LatheProfileView>().ToList();

            cards.Should().HaveCount(session.Main.Lathe.Steps.Count, "one card per step of the cut");
            cards.Should().HaveCountGreaterThan(2, "a turn is more than one pass over the stock");

            foreach (LatheProfileView card in cards)
            {
                card.ActualWidth.Should().BeGreaterThan(0);
                card.ActualHeight.Should().BeGreaterThan(0);
            }

            // A shot of a turned part, so the drawing can be looked at rather than only counted.
            string page = Path.Combine(artifacts.Root, "lathe-turning.png");
            session.Ui.CaptureElement("lathe.view", page);
            Output.WriteLine($"lathe turning page: {page}");
        });

    /// <summary>
    /// The operation decides which numbers the page asks for: a thread is measured by its nominal
    /// diameter and its pitch, and the stock's diameter goes away rather than sitting there meaning
    /// nothing.
    /// </summary>
    [Fact]
    public void ChoosingAThread_SwapsTheNumbers() =>
        RunScenario("lathe-operation", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");

            session.Ui.IsVisibleAndSized("lathe.dim.stockDiameter").Should().BeTrue();
            session.Ui.IsVisibleAndSized("lathe.field.pitch").Should().BeFalse(
                "a facing pass has no thread pitch");
            session.Ui.IsVisibleAndSized("lathe.radio.threadCanned").Should().BeFalse(
                "and nothing to say about how a thread is written");

            // The radio is a command, not just a state: pressing it is what picks the operation.
            session.Ui.Invoke("lathe.radio.threading");

            session.Main.Lathe.Operation.Should().Be(LatheOperation.Threading);
            session.Ui.IsVisibleAndSized("lathe.field.pitch").Should().BeTrue();
            session.Ui.IsVisibleAndSized("lathe.field.threadPasses").Should().BeTrue();
            session.Ui.IsVisibleAndSized("lathe.radio.threadCanned").Should().BeTrue();
            session.Ui.IsVisibleAndSized("lathe.dim.stockDiameter").Should().BeFalse(
                "a thread is measured by its nominal diameter, so no stock box is on the drawing");
            Program(session).Should().Contain("thread M30x1.5");
        });

    /// <summary>
    /// The spindle's speed mode swaps its own field: a surface speed is asked for in metres per minute
    /// with a ceiling, a fixed speed in rpm.
    /// </summary>
    [Fact]
    public void ChoosingASurfaceSpeed_SwapsTheSpindleFields() =>
        RunScenario("lathe-spindle", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");

            session.Ui.IsVisibleAndSized("lathe.field.spindleRpm").Should().BeTrue();
            session.Ui.IsVisibleAndSized("lathe.field.surfaceSpeed").Should().BeFalse();

            session.Ui.Invoke("lathe.radio.constantSurface");

            session.Main.Lathe.IsConstantSurface.Should().BeTrue();
            session.Ui.IsVisibleAndSized("lathe.field.surfaceSpeed").Should().BeTrue();
            session.Ui.IsVisibleAndSized("lathe.field.maxRpm").Should().BeTrue();
            session.Ui.IsVisibleAndSized("lathe.field.spindleRpm").Should().BeFalse();
            Program(session).Should().Contain("G96 M3 S120 D2000");
        });

    /// <summary>
    /// Typing a number and committing it rebuilds the program on the spot, and the load hands that
    /// program to the job: it becomes the loaded program, named in the job bar and startable from the
    /// main screen's cycle start — while the machine stays where it is.
    /// </summary>
    [Fact]
    public void TheLoadButton_HandsTheShownProgramToTheJob() =>
        RunScenario("lathe-load", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");

            session.Ui.SetValue("lathe.dim.stockDiameter", "30");
            session.Ui.Key("lathe.dim.stockDiameter", Key.Enter);
            session.Ui.SetValue("lathe.dim.depth", "1");
            session.Ui.Key("lathe.dim.depth", Key.Enter);

            string shown = Program(session);
            shown.Should().Contain("face Ø30", "the preview follows the number that was typed");
            shown.Should().Contain("G1 X0 F200", "and takes the face to the centre");

            session.Ui.Invoke("lathe.button.load");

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
        RunScenario("lathe-load-navigates", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");
            session.Main.MainTabIndex.Should().Be(1, "the wizard was the screen in front");

            session.Ui.Invoke("lathe.button.load");
            session.Ui.Pump();

            session.Main.MainTabIndex.Should().Be(0, "loading shows the screen the program is run from");
            session.Ui.Require<TabControl>("shell.tabs.main").SelectedIndex.Should().Be(0);
        });

    /// <summary>The program the GCode box is showing, as the operator reads it.</summary>
    private static string Program(UiSession session) =>
        session.Ui.Require<TextBox>("lathe.text.gcode").Text;

    /// <summary>
    /// The pixels of <paramref name="element"/> that are not <paramref name="background"/> — what it
    /// actually drew, measured inside the region it occupies.
    /// </summary>
    /// <remarks>
    /// Measured through the shown window, not by rendering the element on its own: the element's
    /// offset from its parent is carried into a lone render and its pixels are lost, and the panels do
    /// not sit at the window's origin (<see cref="Pixels.CountNonBackground(Window, Color, Rect?)"/>
    /// documents that). The background is the element's own paper, so the count is "what was drawn on
    /// it" rather than "how much of the window it covers".
    /// </remarks>
    private static int Painted(UiSession session, FrameworkElement element, Color background)
    {
        Point origin = element
            .TransformToAncestor((Visual)session.Window.Content)
            .Transform(new Point(0, 0));

        return Pixels.CountNonBackground(session.Window, background, new Rect(origin, element.RenderSize));
    }
}
