/*
 * MillingWizardUiTests.cs - part of GrblPilot UI tests
 *
 * The milling wizard as the operator gets it: its tab on the rail, the numbers on the page, the
 * program they add up to, and the load that hands that program to the job.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;
using GrblPilot.Core.Job;
using GrblPilot.Core.Milling;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The wizard's own page, driven through the real shell. The surface audits cover its ids and its
/// wiring; what is checked here is the thing only a rendered page can show — that the numbers and the
/// program are on screen, and that the load reaches the job the rest of the app reads.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class MillingWizardUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>Every control the operator works with on the page, by automation id.</summary>
    private static readonly string[] PanelIds =
    [
        "milling.view",
        "milling.radio.face", "milling.radio.rect", "milling.radio.round",
        "milling.field.toolDiameter", "milling.field.stepOver",
        "milling.field.feed", "milling.field.plungeFeed", "milling.field.spindleRpm",
        "milling.field.safeZ", "milling.field.stepDown",
        "milling.field.width", "milling.field.height", "milling.field.depth",
        "milling.text.summary", "milling.text.preview", "milling.button.load",
    ];

    [Fact]
    public void TheMilllingTab_ShowsTheWizard() =>
        RunScenario("milling-panel", (session, artifacts) =>
        {
            session.Ui.SelectTab("shell.tab.milling");

            session.Main.MainTabIndex.Should().Be(2, "the wizard is the rail's third screen");

            foreach (string id in PanelIds)
            {
                session.Ui.IsVisibleAndSized(id).Should().BeTrue(
                    $"'{id}' must be on screen: {session.Ui.Describe(id)}");
            }

            // The program itself is on screen, not only in the view model.
            Preview(session).Should().Contain("G21").And.Contain("M30");

            session.Ui.Capture(artifacts.ScreenPath);
        });

    /// <summary>
    /// The operation decides which measurements the page asks for: a round pocket is measured by its
    /// diameter, and the area's width and height go away rather than sitting there meaning nothing.
    /// </summary>
    [Fact]
    public void ChoosingARoundPocket_SwapsTheMeasurements() =>
        RunScenario("milling-operation", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.milling");

            session.Ui.Require<TextBox>("milling.field.width").IsVisible.Should().BeTrue();
            session.Ui.IsVisibleAndSized("milling.field.diameter").Should().BeFalse(
                "a facing pass is not measured by a hole's diameter");

            // The radio is a command, not just a state: pressing it is what picks the operation.
            session.Ui.Invoke("milling.radio.round");

            session.Main.Milling.Operation.Should().Be(MillingOperation.CircularPocket);
            session.Ui.IsVisibleAndSized("milling.field.diameter").Should().BeTrue();
            session.Ui.Require<TextBox>("milling.field.width").IsVisible.Should().BeFalse();
            Preview(session).Should().Contain("round pocket");
        });

    /// <summary>
    /// Typing a number rebuilds the program on the spot, and the load hands that program to the job: it
    /// becomes the loaded program, named in the job bar and startable from the main screen's cycle
    /// start — while the machine stays where it is.
    /// </summary>
    [Fact]
    public void TheLoadButton_HandsTheShownProgramToTheJob() =>
        RunScenario("milling-load", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.milling");

            session.Ui.SetValue("milling.field.width", "20");
            session.Ui.SetValue("milling.field.depth", "1");

            string shown = Preview(session);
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

    /// <summary>The program the preview box is showing, as the operator reads it.</summary>
    private static string Preview(UiSession session) =>
        session.Ui.Require<TextBox>("milling.text.preview").Text;
}
