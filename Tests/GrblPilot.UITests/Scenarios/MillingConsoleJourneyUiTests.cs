/*
 * MillingConsoleJourneyUiTests.cs - part of GrblPilot UI tests
 *
 * Somebody who has never run a mill, walking the console from the stock on the bench to the finished
 * part — on the real controller path, pressing only what the screen offers.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows.Controls;
using GrblPilot.App.Features.Milling;
using GrblPilot.UI.Features.Milling;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The whole eight-step journey as the operator takes it: the big words, the keypad and the jog keys,
/// with no typed character anywhere and a real controller answering.
/// </summary>
/// <remarks>
/// <para>
/// The other console scenarios decide one question each. This one is the journey a first-timer makes:
/// a small block measured on the keypad, the cutter pressed, the zero jogged and set, a face pass
/// agreed, the material's numbers read back, the air run, the cut, and the measure — with the band
/// moving ① to ⑧ and the machine actually travelling.
/// </para>
/// <para>
/// The block is 12 × 8 × 3 mm rather than ①'s recommended 100 × 50 × 20 because the simulator moves in
/// real time: the recommended block is a six-minute cut, and what this scenario is about is the
/// conversation, not the length of the program. Everything else is the recommended answer.
/// </para>
/// <para>
/// Pictures of the page are left at 1280 × 800 and 1920 × 1080 (the industrial panels of
/// <c>agent/specs/milling-wizard.md</c> §5), because what the console looks like at those sizes is
/// something only a rendered frame can answer.
/// </para>
/// </remarks>
[Collection(UiCollection.Name)]
public sealed class MillingConsoleJourneyUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void AFirstTimer_CutsASmallPart_WithNothingButTheKeys() =>
        RunScenario("milling-console-journey", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            session.Ui.SelectTab("shell.tab.milling");
            session.Ui.SelectTab("milling.tab.console");

            MillingConsoleViewModel console = session.Main.MillingConsole;

            // ── ① The block, measured on the keypad ─────────────────────────────────────────
            console.Step.Should().Be(MillingConsoleStep.Stock);
            session.Ui.IsVisibleAndSized("milling.keypad.fields").Should().BeTrue(
                "① asks for three sizes, so the keypad is the answer board's neighbour");

            EnterNumber(session, "width", "12");
            EnterNumber(session, "height", "8");
            EnterNumber(session, "thickness", "3");
            session.Ui.Invoke("milling.key.confirm");
            session.Ui.Pump();

            console.Step.Should().Be(MillingConsoleStep.Tool, $"the stock has been answered\n{session.DumpState()}");
            console.Stock.Width.Should().Be(12);
            console.Stock.Height.Should().Be(8);
            console.Stock.Thickness.Should().Be(3);
            Said(console, "가로 12").Should().BeTrue("the console says the sizes back before moving on");

            // ── ② The cutter: the recommended one is the first big word ────────────────────
            session.Ui.Invoke("milling.choice.tool:EndMill:6");
            session.Ui.Pump();

            console.Step.Should().Be(MillingConsoleStep.Origin, $"the cutter has been answered\n{session.DumpState()}");
            console.Tool.Diameter.Should().Be(6);

            // ── ③ The zero: jog to clear the machine's edge, then the two presses ──────────
            session.Ui.WaitFor(() => session.Ui.Find("milling.jog.xpos") is not null, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"③ must put the jog keys on screen\n{session.DumpState()}");
            session.Ui.IsVisibleAndSized("milling.jog.xpos").Should().BeTrue();
            session.Ui.IsVisibleAndSized("milling.jog.zpos").Should().BeTrue();
            session.Ui.IsVisibleAndSized("milling.keypad.fields").Should().BeFalse(
                "③ is moved with the jog keys; the number keypad belongs to the questions that take a number");

            session.Ui.Invoke("milling.jog.step.10");

            session.Ui.Invoke("milling.jog.xpos");
            WaitForAxis(session, () => session.Main.Status.MposX, 10, "X");

            session.Ui.Invoke("milling.jog.ypos");
            WaitForAxis(session, () => session.Main.Status.MposY, 10, "Y");

            session.Ui.Invoke("milling.choice.origin:xy");
            session.Ui.WaitFor(() => console.Prompt == MillingPrompt.OriginZ, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"X0 Y0 must be taken before Z0 is asked for\n{session.DumpState()}");
            console.Origin.XSet.Should().BeTrue();
            console.Origin.YSet.Should().BeTrue();

            session.Ui.Invoke("milling.jog.zpos");
            WaitForAxis(session, () => session.Main.Status.MposZ, 10, "Z");

            session.Ui.Invoke("milling.choice.origin:z");

            // The check move is the console's own proof that Z0 is on the top face: up ten, back one.
            session.Ui.WaitFor(() => console.Prompt == MillingPrompt.Shape, TimeSpan.FromSeconds(10))
                .Should().BeTrue($"Z0 must be accepted\n{session.DumpState()}");
            WaitForAxis(session, () => session.Main.Status.MposZ, 19, "Z (the check move's end)");

            console.Origin.IsSet.Should().BeTrue("X, Y and Z all have a zero");
            console.Step.Should().Be(MillingConsoleStep.Shape);

            // ── ④ The shape, read back and agreed ──────────────────────────────────────────
            session.Ui.Invoke("milling.choice.shape:Face");
            session.Ui.Pump();

            console.Prompt.Should().Be(MillingPrompt.ShapeReview);
            Said(console, "면 다듬기. 가로 12, 세로 8").Should().BeTrue(
                "the shape and the sizes the block gives it are read back before the material is asked");

            session.Ui.Invoke("milling.choice.shape:yes");
            session.Ui.Pump();
            console.Step.Should().Be(MillingConsoleStep.CutSettings);

            // ── ⑤ The material, and the numbers it recommends ─────────────────────────────
            // Wood rather than the first row's aluminium: the simulator moves in real time, and the
            // aluminium row's 0.5 mm steps make the same 12 × 8 mm face a three-minute cut.
            session.Ui.Invoke("milling.choice.material:Wood");
            session.Ui.WaitFor(() => console.Prompt == MillingPrompt.Advice, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the recommendation must come back as a question\n{session.DumpState()}");

            session.Ui.IsVisibleAndSized("milling.keypad.fields").Should().BeTrue(
                "⑤ offers the depth and the feed in the keypad, so the operator can put their own in");
            console.Question.Should().Contain("이대로 할까요");

            session.Ui.Invoke("milling.choice.advice:apply");
            session.Ui.WaitFor(() => console.Step == MillingConsoleStep.AirRun, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"accepting the numbers asks for the air run\n{session.DumpState()}");

            console.Job.Operations.Should().HaveCount(1);
            console.Preview.IsValid.Should().BeTrue("the picture shows the job that is about to be traced");

            // The picture is bound to the conversation's answers: it has to be the job and the block
            // the operator actually entered, not the ones the console opened with.
            var picture = session.Ui.Require<MillingConsolePreviewPanel>("milling.preview");
            picture.Preview.Should().NotBeNull("the panel must have been told the job changed");
            picture.Preview!.IsValid.Should().BeTrue();
            picture.Stock.Should().NotBeNull("and told the stock was measured");
            picture.Stock!.Width.Should().Be(12, "the block on the picture is the 12 mm one on the bench");

            CaptureForPanel(session, artifacts, 1280, 800, "console-1280-airrun.png");
            CaptureForPanel(session, artifacts, 1920, 1080, "console-1920-airrun.png");

            // ── ⑥ The air run: the same paths, above the stock ────────────────────────────
            session.Ui.Invoke("milling.choice.air-run:start");

            session.Ui.WaitFor(() => console.Prompt == MillingPrompt.CutConfirm, TimeSpan.FromSeconds(90))
                .Should().BeTrue($"the air run must finish and hand over to the cut\n{session.DumpState()}");

            console.AirRunDone.Should().BeTrue("the trace is what opens the cut");
            Said(console, "헛돌리기 끝").Should().BeTrue("the console says the block was not touched");

            // ── ⑦ The cut: the spindle is the operator's, then the program runs ───────────
            session.Ui.Invoke("milling.choice.spindle:on");
            session.Ui.WaitFor(() => session.Ui.Find("milling.choice.spindle:on") is null, TimeSpan.FromSeconds(5))
                .Should().BeTrue("the key that says the spindle is on must go once the operator has pressed it, " +
                                 "or the screen keeps asking a question that has been answered");

            session.Ui.Invoke("milling.choice.cut:start");
            session.Ui.WaitFor(() => console.State == MillingConsoleState.Cutting, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the cut must be in flight\n{session.DumpState()}");

            // The progress line is the operator's only sign that the program is moving.
            session.Ui.WaitFor(() => Progress(session).Contains("단계"), TimeSpan.FromSeconds(10))
                .Should().BeTrue($"the cut must say where it is\n{session.DumpState()}");

            session.Ui.WaitFor(() => console.Prompt == MillingPrompt.Finish, TimeSpan.FromSeconds(120))
                .Should().BeTrue($"the cut must run to the end and hand over to the measure\n{session.DumpState()}");

            console.Step.Should().Be(MillingConsoleStep.Finish);
            console.StepIndex.Should().Be(7, "the band has reached ⑧");

            // The program the console sent is the one the job bar is showing: one sender, one program.
            session.Job.FileName.Should().Contain("면 다듬기",
                "the console hands the program to the job runner, so the operator sees what is running");
            session.Job.TotalLines.Should().BeGreaterThan(0);

            CaptureForPanel(session, artifacts, 1920, 1080, "console-1920-finish.png");
            CaptureForPanel(session, artifacts, 1280, 800, "console-1280-finish.png");

            // ── ⑧ The measure, and the way out ────────────────────────────────────────────
            session.Ui.Invoke("milling.choice.finish:done");
            session.Ui.Pump();

            console.Prompt.Should().Be(MillingPrompt.Done);
            console.Choices.Should().BeEmpty("the conversation is over; there is nothing left to press");
            session.Ui.IsVisibleAndSized("milling.answers").Should().BeFalse(
                "the answer board goes with the question: an empty card titled '답' is a panel that " +
                "looks like it failed to load");
            Said(console, "지금까지: 면 다듬기").Should().BeTrue(
                "the console says what was cut, not just that it is finished");
            Said(console, "원점은 그대로입니다").Should().BeTrue(
                "and where the zero still is, so the next operation can be set up without measuring again");

            session.Ui.CaptureElement("milling.console", Path.Combine(artifacts.Root, "console-panel-done.png"));
            Output.WriteLine($"milling console journey: {artifacts.Root}");
        });

    /// <summary>Presses a keypad box, clears it, and presses the digits into it.</summary>
    private static void EnterNumber(UiSession session, string field, string digits)
    {
        session.Ui.Invoke($"milling.key.field.{field}");
        session.Ui.Invoke("milling.key.clear");

        foreach (char digit in digits)
            session.Ui.Invoke($"milling.key.{digit}");
    }

    /// <summary>
    /// Waits until the controller reports an axis at the place a jog was asked to take it — the machine
    /// moves in real time, and a zero pressed mid-jog would be set somewhere nobody meant.
    /// </summary>
    private static void WaitForAxis(UiSession session, Func<double> axis, double target, string name) =>
        session.Ui.WaitFor(() => Math.Abs(axis() - target) <= 0.1, TimeSpan.FromSeconds(30))
            .Should().BeTrue($"the machine must reach {name} {target}\n{session.DumpState()}");

    /// <summary>The cut's own progress line, as the panel draws it.</summary>
    private static string Progress(UiSession session) =>
        session.Ui.Require<TextBlock>("milling.text.progress").Text;

    /// <summary>Whether the console has said <paramref name="text"/> anywhere in the talk.</summary>
    private static bool Said(MillingConsoleViewModel console, string text) =>
        console.Lines.Any(line => line.Text.Contains(text, StringComparison.Ordinal));

    /// <summary>
    /// Sizes the window to one of the touch panels the console is built for and leaves its picture in
    /// the bundle — the frame a vision read judges the layout by.
    /// </summary>
    private static void CaptureForPanel(UiSession session, UiArtifacts artifacts,
                                        double width, double height, string name)
    {
        session.Window.Width = width;
        session.Window.Height = height;
        session.Ui.Pump();

        session.Ui.WaitFor(() => Math.Abs(session.Window.ActualWidth - width) <= 2,
                TimeSpan.FromSeconds(5))
            .Should().BeTrue($"the window must be {width} wide for this picture\n{session.DumpState()}");

        session.Ui.Capture(Path.Combine(artifacts.Root, name));
    }
}
