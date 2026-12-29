/*
 * MillingWizardUiTests.cs - part of GrblPilot UI tests
 *
 * The milling screen as the operator gets it: its tab on the rail, the operation pictures, the drawing
 * with a box on every dimension line, the job the operations add up to, the safety gate, the air run
 * above the stock, and the load that hands the program to the main screen.
 *
 * v0.03 / 2026-11-14 / Io Engineering (Terje Io)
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
/// The milling page, driven through the real shell. The surface audits cover its ids and its wiring;
/// what is checked here is the thing only a rendered page can show — that the operation pictures, the
/// drawing and its dimension boxes are on screen, that they change with the operation, that the job and
/// its picture grow as operations are added, and that the air run and the load reach the machine and the
/// job the rest of the app reads.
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
        // The stock, the material and the cutter.
        "milling.field.stockWidth", "milling.field.stockHeight", "milling.field.stockThickness",
        "milling.material.aluminium", "milling.material.wood",
        "milling.field.toolDiameter", "milling.tool.endmill",
        // The sizes live on the drawing's dimension lines …
        "milling.preview", "milling.dim.width", "milling.dim.height", "milling.dim.depth",
        // … and the cut settings in the corner box beside it, with the recommendation above them.
        "milling.button.recommend", "milling.button.slower",
        "milling.field.stepDown", "milling.field.stepOver", "milling.field.feed",
        "milling.field.plungeFeed", "milling.field.safeZ", "milling.field.spindleRpm",
        "milling.preview.steps",
        // The job: the picture of every operation and the buttons that build it. (The list itself is
        // zero-height until an operation is in it, and the plan line is empty until then too, so both are
        // checked in the job scenario below.)
        "milling.job.preview",
        "milling.button.add", "milling.button.repeat", "milling.button.clear",
        // The run, and the program it hands over.
        "milling.text.safetyNoJob",
        "milling.button.airRun", "milling.button.pause", "milling.button.resume",
        "milling.button.stop", "milling.check.spindle", "milling.text.status",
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
    public void TheMillingTab_ShowsTheScreen() =>
        RunScenario("milling-panel", (session, artifacts) =>
        {
            session.Ui.SelectTab("shell.tab.milling");

            session.Main.MainTabIndex.Should().Be(2, "the milling screen is the rail's third tab");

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

            // With no operation in the job the screen says so rather than showing an empty card.
            session.Ui.IsVisibleAndSized("milling.text.jobEmpty").Should().BeTrue();

            // A page shot of its own, so the pictures can be looked at rather than only counted.
            string page = Path.Combine(artifacts.Root, "milling-screen.png");
            session.Ui.CaptureElement("milling.view", page);
            Output.WriteLine($"milling screen page: {page}");

            session.Ui.Capture(artifacts.ScreenPath);
        });

    /// <summary>
    /// The setup column is read at a glance: on a 1920×1080 screen the material and the cutter are on
    /// screen without scrolling — the column says what is cut out of what, and a scroll hides half of it.
    /// </summary>
    [Fact]
    public void TheSetupColumn_FitsWithoutAScroll_At1920x1080() =>
        RunScenario("milling-setup-fit", (session, artifacts) =>
        {
            session.Window.Width = 1920;
            session.Window.Height = 1080;
            session.Ui.Pump();
            session.Ui.SelectTab("shell.tab.milling");
            session.Ui.Pump();

            var column = session.Ui.Require<ScrollViewer>("milling.setup.scroll");

            column.ScrollableHeight.Should().Be(0,
                $"the material and the cutter must be reachable without a scroll at 1920×1080 " +
                $"(viewport {column.ViewportHeight:F0}, content {column.ExtentHeight:F0})");

            session.Ui.IsVisibleAndSized("milling.material.brass").Should().BeTrue(
                "the last material is on screen");
            session.Ui.IsVisibleAndSized("milling.tool.drill").Should().BeTrue(
                "the cutter's kind is the column's last row");

            // A page shot of its own, so the column can be looked at rather than only measured.
            string page = Path.Combine(artifacts.Root, "milling-setup.png");
            session.Ui.CaptureElement("milling.view", page);
            Output.WriteLine($"milling screen page: {page}");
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
    /// The recommendation is a button on the screen and it really fills the numbers in: the sentence
    /// under it is the read-back of the cut it just filled in.
    /// </summary>
    [Fact]
    public void TheRecommendButton_FillsTheNumbers_AndSaysWhatItDid() =>
        RunScenario("milling-recommend", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.milling");
            session.Ui.Invoke("milling.material.wood");

            session.Ui.Invoke("milling.button.recommend");

            session.Main.Milling.HasAdvice.Should().BeTrue();
            session.Main.Milling.AdviceText.Should().Contain("목재");
            session.Ui.Require<TextBlock>("milling.text.advice").Text.Should().Contain("목재",
                "the read-back is on screen, not only in the view model");
        });

    /// <summary>
    /// Adding an operation really builds the job: the list grows, the picture is the job's own, and the
    /// program box is the multi-operation program the load would hand over.
    /// </summary>
    [Fact]
    public void AddingAnOperation_BuildsTheJobAndItsProgram() =>
        RunScenario("milling-job", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.milling");

            session.Ui.SetValue("milling.dim.width", "20");
            session.Ui.Key("milling.dim.width", Key.Enter);
            session.Ui.Invoke("milling.button.add");

            session.Main.Milling.HasJob.Should().BeTrue();
            session.Main.Milling.Entries.Should().HaveCount(1);
            session.Main.Milling.JobPreview.IsValid.Should().BeTrue("the job's picture is drawn");

            Program(session).Should().Contain("Milling job: 1 operations").And.Contain("face 20x50");
            session.Ui.IsVisibleAndSized("milling.text.jobEmpty").Should().BeFalse(
                "the empty-job hint leaves once an operation is in the job");
            session.Ui.IsVisibleAndSized("milling.job.list").Should().BeTrue(
                "the list of operations is drawn once it holds one");
            session.Ui.IsVisibleAndSized("milling.text.plan").Should().BeTrue(
                "the job is said in one line once it has an operation");
            session.Ui.Require<ItemsControl>("milling.job.list").Items.Count.Should().Be(1);
        });

    /// <summary>
    /// Without a work zero nothing is offered: the gate's own sentence is on screen and the load button
    /// is dead, rather than a start that would be refused on the press.
    /// </summary>
    [Fact]
    public void WithoutAWorkZero_TheRunAndTheLoadAreRefused_InWords() =>
        RunScenario("milling-gate", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.milling");
            session.Ui.Invoke("milling.button.add");

            session.Main.Milling.SafetyIssues.Should().Contain(text => text.Contains("원점"));
            session.Ui.Require<Button>("milling.button.airRun").IsEnabled.Should().BeFalse(
                "the gate has not passed");
            session.Ui.Require<Button>("milling.button.load").IsEnabled.Should().BeFalse(
                "nothing may be loaded before the job has been traced");
        });

    /// <summary>
    /// The list is the operator's: a row moves one place with the arrows, a row comes back to the
    /// drawing with "고치기" and is saved over itself, and a row's own numbers are changed in the list.
    /// </summary>
    [Fact]
    public void TheJobList_ReordersReopensAndRetunesItsRows() =>
        RunScenario("milling-list-edit", (session, artifacts) =>
        {
            session.Ui.SelectTab("shell.tab.milling");

            session.Ui.SetValue("milling.dim.width", "20");
            session.Ui.Key("milling.dim.width", Key.Enter);
            session.Ui.Invoke("milling.button.add");

            session.Ui.Invoke("milling.radio.round");
            session.Ui.Invoke("milling.button.add");

            session.Main.Milling.Entries.Should().HaveCount(2);
            session.Main.Milling.Entries[0].Text.Should().Contain("면치기");

            // The ends say so: the first row cannot go up, the last cannot go down.
            session.Ui.Require<Button>("milling.job.up.0").IsEnabled.Should().BeFalse();
            session.Ui.Require<Button>("milling.job.down.1").IsEnabled.Should().BeFalse();

            session.Ui.Invoke("milling.job.down.0");

            session.Main.Milling.Entries[0].Text.Should().Contain("원형 포켓",
                "the arrow took the row to the place below it, and nothing re-sorted the list");

            // "고치기" puts the operation back on the drawing; the same button then saves over it.
            session.Ui.Invoke("milling.job.open.0");
            session.Main.Milling.IsEditing.Should().BeTrue();
            session.Ui.IsVisibleAndSized("milling.text.editing").Should().BeTrue(
                "the row being changed is said on the drawing's card");
            session.Ui.Require<Button>("milling.button.add").Content.ToString()
                .Should().Contain("고친 것 저장");

            session.Ui.SetValue("milling.dim.depth", "7");
            session.Ui.Key("milling.dim.depth", Key.Enter);
            session.Ui.Invoke("milling.button.add");

            session.Main.Milling.IsEditing.Should().BeFalse("the change was saved");
            session.Main.Milling.Entries.Should().HaveCount(2, "a change saves over its row");
            session.Main.Milling.Entries[0].Text.Should().Contain("깊이 7");

            // A depth that was simply mistyped is changed in the list itself.
            session.Ui.Invoke("milling.job.inline.0");
            session.Main.Milling.IsInlineEditing.Should().BeTrue();
            session.Ui.SetValue("milling.job.inlineFeed.0", "500");
            session.Ui.Key("milling.job.inlineFeed.0", Key.Enter);
            session.Ui.Invoke("milling.job.inlineApply.0");

            session.Main.Milling.IsInlineEditing.Should().BeFalse("the numbers were applied");
            Program(session).Should().Contain("F500", "the job is cut at the row's new feed");

            // The list with a row open, so the buttons and the inline boxes can be looked at.
            session.Ui.Invoke("milling.job.inline.0");
            session.Ui.Pump();

            session.Ui.Require<ScrollViewer>("milling.center.scroll").ScrollToEnd();
            session.Ui.Pump();

            string page = Path.Combine(artifacts.Root, "milling-list.png");
            session.Ui.CaptureElement("milling.job.list", page);
            Output.WriteLine($"milling job list: {page}");
        });

    /// <summary>
    /// The whole screen, end to end: the zero is set at the machine, the operation is added, the air run
    /// traces the job above the stock, the spindle is confirmed, and the load hands the program to the
    /// job and takes the operator to the screen that runs it.
    /// </summary>
    [Fact]
    public void TheAirRun_TracesTheJob_ThenTheLoadHandsItToTheJob() =>
        RunScenario("milling-air-run", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            SetWorkZero(session);
            session.Ui.SelectTab("shell.tab.milling");

            // A short program to trace: the scenario is about the flow — gate, trace, load — not about a
            // long cut, and the air run is streamed at the program's own feeds.
            session.Main.Milling.Height = 10;
            session.Main.Milling.Feed = 1500;
            session.Main.Milling.PlungeFeed = 800;
            session.Main.Milling.StepOverPercent = 100;
            session.Ui.Pump();

            session.Ui.Invoke("milling.button.add");
            session.Main.Milling.HasJob.Should().BeTrue();

            session.Ui.WaitFor(() => session.Main.Milling.CanStartAirRun, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the gate must clear with a zero set\n{session.DumpState()}");

            session.Ui.IsVisibleAndSized("milling.text.safetyClear").Should().BeTrue(
                "a clear gate is said on screen, not left blank");

            session.Ui.Invoke("milling.button.airRun");

            session.Ui.WaitFor(() => session.Main.Milling.AirRunDone, TimeSpan.FromSeconds(40))
                .Should().BeTrue($"the air run must finish\n{session.DumpState()}");

            session.Main.Milling.Status.Should().Contain("공중 주행 끝");
            session.Main.Milling.CanLoad.Should().BeFalse("the spindle has not been confirmed");

            session.Main.Milling.SpindleConfirmed = true;
            session.Ui.Pump();

            session.Ui.Require<Button>("milling.button.load").IsEnabled.Should().BeTrue();

            session.Ui.Invoke("milling.button.load");
            session.Ui.Pump();

            IJobRunner runner = session.Services.GetRequiredService<IJobRunner>();

            session.Ui.WaitFor(() => session.Job.TotalLines > 0, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the job must pick the program up\n{session.DumpState()}");

            runner.ProgramName.Should().Contain("면치기");
            runner.Lines.Should().Contain("M30");
            runner.State.Should().Be(JobState.Idle, "the screen loads; starting belongs to cycle start");
            session.Main.MainTabIndex.Should().Be(0, "loading shows the screen the program is run from");

            session.Ui.Capture(artifacts.ScreenPath);
        });

    /// <summary>
    /// Puts the work zero where the operator would: the machine off the origin, then the DRO's own zero
    /// buttons — the same work zero the main screen shows and the milling gate reads.
    /// </summary>
    /// <remarks>
    /// Each jog waits for the machine to report its new place before the next one goes out: the app is
    /// still asking the controller for its settings when it has just connected, and a jog queued behind
    /// that dump would otherwise be read before the controller is ready for it. The retry is the test's,
    /// not the app's — the app sends each jog once.
    /// </remarks>
    private static void SetWorkZero(UiSession session)
    {
        var status = session.Main.Status;

        JogTo(session, session.Main.Jog.JogXPlusCommand, () => status.MposX, 10);
        JogTo(session, session.Main.Jog.JogYPlusCommand, () => status.MposY, 10);
        // The simulator's Z grows upwards from its origin, so the head is taken off the top rather than
        // below the stock; the zero reads the same distance either way.
        JogTo(session, session.Main.Jog.JogZPlusCommand, () => status.MposZ, 10);

        session.Ui.Invoke("jogdro.strip.zero.x");
        session.Ui.Invoke("jogdro.strip.zero.y");
        session.Ui.Invoke("jogdro.strip.zero.z");

        session.Ui.WaitFor(() => Math.Abs(status.PosX) < 0.05 && Math.Abs(status.PosY) < 0.05
                                 && Math.Abs(status.PosZ) < 0.05, TimeSpan.FromSeconds(10))
            .Should().BeTrue($"the DRO must read zero\n{session.DumpState()}");
    }

    /// <summary>One 10 mm jog, waited for, with a retry while the controller is still answering startup queries.</summary>
    private static void JogTo(UiSession session, ICommand command, Func<double> read, double target)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            session.Main.Jog.JogStepIndex = 5;   // 10 mm

            command.Execute(null);

            if (session.Ui.WaitFor(() => Math.Abs(read() - target) < 0.05, TimeSpan.FromSeconds(8)))
                return;
        }

        throw new InvalidOperationException(
            $"the machine did not jog to {target} mm\n{session.DumpState()}");
    }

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
