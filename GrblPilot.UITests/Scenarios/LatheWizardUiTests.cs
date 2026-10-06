/*
 * LatheWizardUiTests.cs - part of GrblPilot UI tests
 *
 * The lathe wizard as the operator gets it: its tab on the rail, the operation pictures, the numbers
 * on the page as the operation changes them, the program they add up to, and the load that hands that
 * program to the job.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GrblPilot.Core.Job;
using GrblPilot.Core.Lathe;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The wizard's own page, driven through the real shell. The surface audits cover its ids and its
/// wiring; what is checked here is the thing only a rendered page can show — that the operation
/// pictures and the numbers are on screen, that they change with the operation, and that the load
/// reaches the job the rest of the app reads.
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
        "lathe.field.stockDiameter", "lathe.field.depth",
        "lathe.field.feed", "lathe.field.plungeFeed", "lathe.field.clearance",
        "lathe.radio.fixedSpeed", "lathe.radio.constantSurface", "lathe.field.spindleRpm",
        "lathe.text.summary", "lathe.text.preview", "lathe.button.load",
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
                Painted(session, picture).Should().BeGreaterThan(100,
                    $"'{icon}' must have painted its strokes inside '{radio}'");
            }

            // The program itself is on screen, not only in the view model: a lathe program states its
            // units, its plane and its diameter mode.
            string shown = Preview(session);

            shown.Should().Contain("G21").And.Contain("G18").And.Contain("G7").And.Contain("M30");

            // A page shot of its own, so the pictures can be looked at rather than only counted.
            string page = Path.Combine(artifacts.Root, "lathe-wizard.png");
            session.Ui.CaptureElement("lathe.view", page);
            Output.WriteLine($"lathe wizard page: {page}");

            session.Ui.Capture(artifacts.ScreenPath);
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

            session.Ui.Require<TextBox>("lathe.field.stockDiameter").IsVisible.Should().BeTrue();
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
            session.Ui.Require<TextBox>("lathe.field.stockDiameter").IsVisible.Should().BeFalse(
                "a thread is measured by its nominal diameter");
            Preview(session).Should().Contain("thread M30x1.5");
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
            Preview(session).Should().Contain("G96 M3 S120 D2000");
        });

    /// <summary>
    /// Typing a number rebuilds the program on the spot, and the load hands that program to the job: it
    /// becomes the loaded program, named in the job bar and startable from the main screen's cycle
    /// start — while the machine stays where it is.
    /// </summary>
    [Fact]
    public void TheLoadButton_HandsTheShownProgramToTheJob() =>
        RunScenario("lathe-load", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");

            session.Ui.SetValue("lathe.field.stockDiameter", "30");
            session.Ui.SetValue("lathe.field.depth", "1");

            string shown = Preview(session);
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

    /// <summary>The program the preview box is showing, as the operator reads it.</summary>
    private static string Preview(UiSession session) =>
        session.Ui.Require<TextBox>("lathe.text.preview").Text;

    /// <summary>
    /// The pixels <paramref name="element"/> painted within its own bounds.
    /// </summary>
    /// <remarks>
    /// Measured through the shown window, not by rendering the element on its own: the element's
    /// offset from its parent is carried into a lone render and its pixels are lost, and the operation
    /// card does not sit at the window's origin (<see cref="Pixels.CountNonBackground(Window, Color,
    /// Rect?)"/> documents that).
    /// </remarks>
    private static int Painted(UiSession session, FrameworkElement element)
    {
        Point origin = element
            .TransformToAncestor((Visual)session.Window.Content)
            .Transform(new Point(0, 0));

        // The card's own colour (PanelCardBrush) is what the icon is drawn on.
        return Pixels.CountNonBackground(session.Window, Color.FromRgb(0x2A, 0x2A, 0x2A),
            new Rect(origin, element.RenderSize));
    }
}
