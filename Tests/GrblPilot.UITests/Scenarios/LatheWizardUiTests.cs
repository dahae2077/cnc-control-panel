/*
 * LatheWizardUiTests.cs - part of GrblPilot UI tests
 *
 * The lathe console as the operator gets it: the action palette, the drawing with a box on every
 * dimension, the sequence the buttons stack up and edit, the GCode it transpiles to, the Korean script
 * it saves as, and the presses that export a step to the main screen or run the whole sequence.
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
using GrblPilot.UI.Features.Lathe;
using GrblPilot.App.Features.Lathe;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The console's own page, driven through the real shell. The surface audits cover its ids and its
/// wiring; what is checked here is the thing only a rendered page can show — that the palette, the
/// drawing and its dimension boxes are on screen, that a press stacks or edits a step and the program
/// follows, that the script mirrors the sequence, and that an export reaches the job without starting
/// the machine.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class LatheWizardUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>Every control the operator meets on the page as it opens, by automation id.</summary>
    private static readonly string[] PanelIds =
    [
        "lathe.view", "lathe.palette",
        // The six cuts, each with its own picture.
        "lathe.radio.facing", "lathe.radio.turning", "lathe.radio.profiling",
        "lathe.radio.grooving", "lathe.radio.boring", "lathe.radio.threading",
        // The moves and the rest.
        "lathe.radio.rapid", "lathe.radio.feed", "lathe.radio.spindleOn", "lathe.radio.spindleOff",
        "lathe.radio.dwell", "lathe.radio.comment",
        // The cut's sizes live on the drawing's dimension lines …
        "lathe.preview", "lathe.dim.stockDiameter", "lathe.dim.depth",
        // … and the settings every cut shares, under the drawing.
        "lathe.field.feed", "lathe.field.plungeFeed", "lathe.field.stepDown",
        "lathe.field.clearance", "lathe.field.toolWidth",
        "lathe.radio.fixedSpeed", "lathe.radio.constantSurface", "lathe.field.spindleRpm",
        // The presses and the sequence they feed.
        "lathe.button.exportMain", "lathe.button.addStep", "lathe.text.status",
        "lathe.button.runAll", "lathe.button.load", "lathe.button.clearSteps",
        "lathe.text.gcode",
        // The Korean script and its own buttons.
        "lathe.text.script", "lathe.button.scriptApply", "lathe.button.scriptSave",
        "lathe.button.scriptOpen", "lathe.button.scriptRefresh",
    ];

    /// <summary>The cut pictures, with the choice each one labels.</summary>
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
    public void TheLatheTab_ShowsTheConsole() =>
        RunScenario("lathe-console", (session, artifacts) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");

            session.Main.MainTabIndex.Should().Be(1, "the console is the rail's second screen");

            foreach (string id in PanelIds)
            {
                session.Ui.IsVisibleAndSized(id).Should().BeTrue(
                    $"'{id}' must be on screen: {session.Ui.Describe(id)}");
            }

            // The pictures are the drawings this app ships, and each has painted.
            foreach ((string icon, string radio) in OperationPictures)
            {
                var picture = session.Ui.Require<Image>(icon);

                picture.Source.Should().BeOfType<DrawingImage>(
                    $"'{icon}' must be a vector drawing, not an image file that may be missing");
                Painted(session, picture, Color.FromRgb(0x2A, 0x2A, 0x2A)).Should().BeGreaterThan(50,
                    $"'{icon}' must have painted its strokes inside '{radio}'");
            }

            // The cut the opened action would make is really drawn.
            var drawing = session.Ui.Require<LatheDrawingPanel>("lathe.preview");

            Painted(session, drawing, Color.FromRgb(0x1F, 0x1F, 0x1F)).Should().BeGreaterThan(1000,
                "the cut's own shape must have been drawn, not only laid out");

            // The script and the GCode are two views of one program, so their boxes are the same
            // height: one taller than the other would read as one of them being the important one.
            session.Ui.Require<TextBox>("lathe.text.script").ActualHeight.Should()
                .Be(session.Ui.Require<TextBox>("lathe.text.gcode").ActualHeight,
                    "the script and the GCode boxes are the same height");

            string page = Path.Combine(artifacts.Root, "lathe-console.png");
            session.Ui.CaptureElement("lathe.view", page);
            Output.WriteLine($"lathe console page: {page}");

            session.Ui.Capture(artifacts.ScreenPath);
        });

    /// <summary>
    /// The palette picks what the presses do: a cut shows the drawing and its sizes, a move shows where
    /// it goes instead, and the console's own value follows the choice.
    /// </summary>
    [Fact]
    public void ThePalette_ChoosesWhatTheButtonsDo() =>
        RunScenario("lathe-palette", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");

            session.Main.Lathe.Palette.Action.Should().Be(LatheStepType.Facing, "facing is what a bar starts with");
            session.Ui.IsVisibleAndSized("lathe.dim.depth").Should().BeTrue();

            session.Ui.Invoke("lathe.radio.turning");

            session.Main.Lathe.Palette.Action.Should().Be(LatheStepType.Turning);
            session.Ui.IsVisibleAndSized("lathe.preview").Should().BeTrue("a turn is drawn");
            session.Ui.IsVisibleAndSized("lathe.dim.length").Should().BeTrue();
            session.Ui.IsVisibleAndSized("lathe.dim.depth").Should().BeFalse(
                "a turn has no face depth to measure");

            session.Ui.Invoke("lathe.radio.rapid");

            session.Main.Lathe.Palette.Action.Should().Be(LatheStepType.Rapid);
            session.Ui.IsVisibleAndSized("lathe.field.moveX").Should().BeTrue("a move names where it goes");
            session.Ui.IsVisibleAndSized("lathe.preview").Should().BeFalse(
                "a move cuts nothing, so there is no drawing");
        });

    /// <summary>
    /// A press of 시퀀스에 추가 stacks the action, and the program the sequence transpiles to is on
    /// screen: the operator sees the GCode the press added without typing a G-word.
    /// </summary>
    [Fact]
    public void AddingAStep_ShowsTheStepAndTheProgram() =>
        RunScenario("lathe-sequence", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");

            session.Ui.Invoke("lathe.radio.turning");
            session.Ui.SetValue("lathe.field.stepDown", "2");
            session.Ui.Key("lathe.field.stepDown", Key.Enter);
            session.Main.Lathe.Numbers.Length = 30;

            session.Ui.Invoke("lathe.button.addStep");
            session.Ui.Pump();

            session.Main.Lathe.Sequence.Count.Should().Be(1, "the press stacks one step");
            session.Ui.IsVisibleAndSized("lathe.step.1").Should().BeTrue("the step is listed");

            string program = Program(session);

            program.Should().Contain("G21").And.Contain("G7").And.Contain("M30");
            program.Should().Contain("G1 X20 Z-30 F200",
                "the turn is what the numbers on screen asked for");
            session.Main.Lathe.Status.Should().NotBeEmpty();

            session.Ui.Require<Button>("lathe.button.runAll").IsEnabled.Should().BeTrue();
        });

    /// <summary>
    /// The export press loads the action's own program into the job and takes the operator to the main
    /// screen — and the machine does not start: running is that screen's cycle start.
    /// </summary>
    [Fact]
    public void ExportToMain_LoadsTheProgramAndGoesToTheMainScreen() =>
        RunScenario("lathe-export", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");
            session.Main.MainTabIndex.Should().Be(1, "the console was the screen in front");

            session.Ui.Invoke("lathe.radio.facing");
            session.Ui.Invoke("lathe.button.exportMain");
            session.Ui.Pump();

            IJobRunner runner = session.Services.GetRequiredService<IJobRunner>();

            runner.Lines.Should().Contain("G1 X0 F200", "the action's own program is what is loaded");
            runner.State.Should().Be(JobState.Idle,
                "exporting loads a program; a press next to a number must not start the machine");
            session.Main.Lathe.Sequence.IsEmpty.Should().BeTrue(
                "exporting the action does not disturb the sequence");
            session.Main.MainTabIndex.Should().Be(0, "the operator lands on the screen the program runs from");
            session.Main.Lathe.Status.Should().NotBeEmpty();
        });

    /// <summary>
    /// 지금 실행 takes the action on the controller now — the console is a semi-automatic mode, so the
    /// press is meant — and the step stays out of the sequence.
    /// </summary>
    [Fact]
    public void RunNow_TakesTheActionOnTheController() =>
        RunScenario("lathe-run-now", (session, _) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);
            Settle(session);

            session.Ui.SelectTab("shell.tab.lathe");
            session.Ui.Invoke("lathe.radio.facing");
            session.Ui.Invoke("lathe.button.runNow");

            session.Ui.WaitFor(() => session.Job.TotalLines > 0, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the pressed action becomes the loaded program\n{session.DumpState()}");

            IJobRunner runner = session.Services.GetRequiredService<IJobRunner>();

            runner.Lines.Should().Contain("G1 X0 F200", "a facing pass takes the face to the centre");
            session.Main.Lathe.Sequence.IsEmpty.Should().BeTrue(
                "an action taken on the spot is not part of the sequence");

            session.Ui.WaitFor(() => session.Log.Lines.Any(line => line.Contains("G1 X0 F200")),
                    TimeSpan.FromSeconds(10))
                .Should().BeTrue($"the action must reach the controller\n{session.DumpState()}");
        });

    /// <summary>The whole-sequence press runs every step the buttons stacked.</summary>
    [Fact]
    public void RunAll_RunsEveryStepOfTheSequence() =>
        RunScenario("lathe-run-all", (session, _) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);
            Settle(session);

            session.Ui.SelectTab("shell.tab.lathe");

            session.Ui.Invoke("lathe.radio.dwell");
            session.Ui.SetValue("lathe.field.dwell", "0.5");
            session.Ui.Key("lathe.field.dwell", Key.Enter);
            session.Ui.Invoke("lathe.button.addStep");

            session.Ui.Invoke("lathe.radio.facing");
            session.Ui.Invoke("lathe.button.addStep");
            session.Ui.Pump();

            session.Main.Lathe.Sequence.Count.Should().Be(2);

            session.Ui.Invoke("lathe.button.runAll");

            session.Ui.WaitFor(() => session.Log.Lines.Any(line => line.Contains("G4 P0.5")),
                    TimeSpan.FromSeconds(10))
                .Should().BeTrue($"the sequence must reach the controller\n{session.DumpState()}");
        });

    /// <summary>
    /// Loading hands the sequence program to the job without starting it, and takes the operator to the
    /// screen the main cycle start runs it from.
    /// </summary>
    [Fact]
    public void TheLoadButton_HandsTheProgramToTheJob_AndTakesTheOperatorToTheMainScreen() =>
        RunScenario("lathe-load", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");
            session.Main.MainTabIndex.Should().Be(1, "the console was the screen in front");

            session.Ui.Invoke("lathe.button.addStep");
            session.Ui.Pump();

            string shown = Program(session);

            session.Ui.Invoke("lathe.button.load");
            session.Ui.Pump();

            IJobRunner runner = session.Services.GetRequiredService<IJobRunner>();

            runner.Lines.Should().Equal(shown.Split(Environment.NewLine),
                "the job holds exactly the program the console showed");
            runner.State.Should().Be(JobState.Idle, "loading is not starting");
            session.Main.MainTabIndex.Should().Be(0, "the operator is shown where the program runs");
        });

    /// <summary>
    /// The script is the sequence in Korean, and reading it back replaces the sequence: the operator
    /// edits the text and presses 적용.
    /// </summary>
    [Fact]
    public void TheScript_ShowsTheSequence_AndReadsItBack() =>
        RunScenario("lathe-script", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");
            session.Ui.Invoke("lathe.radio.turning");
            session.Ui.Invoke("lathe.button.addStep");
            session.Ui.Pump();

            Script(session).Should().Contain("외경").And.Contain("[단계]",
                "the editor is the operator's own language");

            session.Ui.SetValue("lathe.text.script", "소재 = 30\n\n[단계]\n단면 깊이 = 2\n주축정지\n");
            session.Ui.Invoke("lathe.button.scriptApply");
            session.Ui.Pump();

            session.Main.Lathe.Sequence.Count.Should().Be(2);
            session.Main.Lathe.Sequence.Steps[0].Step.Should().Be(LatheStep.Facing(2));
            session.Main.Lathe.Sequence.Steps[1].Step.Should().Be(LatheStep.SpindleOff());
            session.Main.Lathe.Numbers.StockDiameter.Should().Be(30, "the script's settings become the console's");
            Program(session).Should().Contain("G0 X34 Z2",
                "the settings the script brought reach the program");
        });

    /// <summary>
    /// A step's own row buttons move it, take it out and — the 편집 button — load it back into the
    /// palette so its numbers can be changed where they stand.
    /// </summary>
    [Fact]
    public void AStepRow_CanBeMoved_EditedAndRemoved() =>
        RunScenario("lathe-step-editing", (session, artifacts) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");

            // Build: a pause, then a face.
            session.Ui.Invoke("lathe.radio.dwell");
            session.Ui.SetValue("lathe.field.dwell", "1");
            session.Ui.Key("lathe.field.dwell", Key.Enter);
            session.Ui.Invoke("lathe.button.addStep");

            session.Ui.Invoke("lathe.radio.facing");
            session.Ui.Invoke("lathe.button.addStep");
            session.Ui.Pump();

            session.Main.Lathe.Sequence.Steps[0].Step.Type.Should().Be(LatheStepType.Dwell);

            // A shot with rows in it, so the keys can be looked at rather than only counted.
            session.Ui.Capture(artifacts.ScreenPath);

            // 편집 loads the step into the palette, and applying changes it in its own place.
            session.Ui.Invoke("lathe.step.1.edit");
            session.Ui.Pump();

            session.Main.Lathe.Palette.IsEditing.Should().BeTrue("the palette is changing a step, not adding one");
            session.Main.Lathe.Palette.Action.Should().Be(LatheStepType.Dwell, "the step's own action is loaded");
            session.Ui.IsVisibleAndSized("lathe.field.dwell").Should().BeTrue();
            session.Ui.IsVisibleAndSized("lathe.button.applyEdit").Should().BeTrue();

            session.Ui.SetValue("lathe.field.dwell", "3");
            session.Ui.Key("lathe.field.dwell", Key.Enter);
            session.Ui.Invoke("lathe.button.applyEdit");
            session.Ui.Pump();

            session.Main.Lathe.Sequence.Steps[0].Step.Should().Be(LatheStep.Dwell(3));
            session.Main.Lathe.Sequence.Steps[0].Number.Should().Be(1, "the edit kept the row's place");
            session.Main.Lathe.Palette.IsEditing.Should().BeFalse();

            // Reorder and remove, unchanged.
            session.Ui.Invoke("lathe.step.2.up");
            session.Ui.Pump();
            session.Main.Lathe.Sequence.Steps[0].Step.Type.Should().Be(LatheStepType.Facing,
                "the moved step is now first");

            session.Ui.Invoke("lathe.step.1.remove");
            session.Ui.Pump();
            session.Main.Lathe.Sequence.Count.Should().Be(1);

            session.Ui.Invoke("lathe.button.clearSteps");
            session.Ui.Pump();
            session.Main.Lathe.Sequence.IsEmpty.Should().BeTrue();
        });

    /// <summary>
    /// The two panes are kept in step on screen: picking a script line highlights the whole block of
    /// program lines it stands for, because a step is one line of the script and several of the program.
    /// </summary>
    [Fact]
    public void TheScriptPane_HighlightsTheProgramBlockItsLineStandsFor() =>
        RunScenario("lathe-panes-in-step", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");

            session.Ui.Invoke("lathe.radio.turning");
            session.Ui.Invoke("lathe.button.addStep");
            session.Ui.Pump();

            LatheViewModel console = session.Main.Lathe;
            string[] script = console.Script.Text.Split(Environment.NewLine);
            int stepLine = Array.FindIndex(script, line => line.StartsWith("외경")) + 1;

            console.Script.Line = stepLine;
            session.Ui.Pump();

            session.Ui.Require<TextBox>("lathe.text.script").SelectedText
                .Should().StartWith("외경", "the script line the operator picked is the one highlighted");

            string selected = session.Ui.Require<TextBox>("lathe.text.gcode").SelectedText;

            selected.Should().NotBeNullOrWhiteSpace("the program lines it stands for are highlighted");
            selected.Split('\n').Length.Should().Be(console.Script.ProgramSpan,
                "the whole block, not only its first line");
        });

    /// <summary>
    /// The handles between the console's groups resize the groups they sit between. A handle is drawn
    /// at the right edge of a column but still <b>belongs</b> to it, so it must resize that column and
    /// the next one — with the default behaviour it took the column before and the one after the next,
    /// and dragging the 미리보기|시퀀스 handle moved the 동작 column instead.
    /// </summary>
    [Fact]
    public void TheGroupHandles_ResizeTheGroupsTheySitBetween() =>
        RunScenario("lathe-group-handles", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");

            List<GridSplitter> handles = session.Ui.FindAll<GridSplitter>()
                .Where(handle => handle.ResizeDirection == GridResizeDirection.Columns
                                 && handle.HorizontalAlignment == HorizontalAlignment.Right)
                .ToList();

            handles.Should().HaveCount(2, "one between each pair of groups");

            foreach (GridSplitter handle in handles)
            {
                handle.ResizeBehavior.Should().Be(GridResizeBehavior.CurrentAndNext,
                    $"the handle in column {Grid.GetColumn(handle)} must resize that column and the next");
            }
        });

    /// <summary>
    /// The console can be worked by talking: a line typed in is read by the same parser the palette is
    /// built on, the step it names goes into the same sequence, and the console answers with the
    /// sentence it understood — so a misreading is on screen before the cut is taken.
    /// </summary>
    [Fact]
    public void TheTalk_TakesALineAndAddsTheStepItNames() =>
        RunScenario("lathe-talk", (session, artifacts) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");

            LatheViewModel console = session.Main.Lathe;

            session.Ui.IsVisibleAndSized("lathe.text.guide").Should().BeTrue(
                "an empty console shows the three things a turner does in order");

            TextBlock[] steps = new[] { "lathe.text.guide.step1", "lathe.text.guide.step2", "lathe.text.guide.step3" }
                .Select(id => session.Ui.Require<TextBlock>(id))
                .ToArray();

            steps.Should().OnlyContain(step => step.Text.Length > 0 && step.IsVisible,
                "each step is a line of its own, not one wrapped paragraph");

            // The gap is measured on screen, not read off a margin: a step that wraps to two lines
            // must still be apart from the number below it, or the three read as one block.
            GapBetween(session, steps[0], steps[1]).Should().BeGreaterThan(4,
                "① and ② are separate steps even when ② wraps");
            GapBetween(session, steps[1], steps[2]).Should().BeGreaterThan(4,
                "a wrapped ② must not run into ③");

            // The guide at the width it really gets — ② wraps here, and the gap has to keep ③ apart.
            string guide = Path.Combine(artifacts.Root, "lathe-guide.png");
            session.Ui.CaptureElement("lathe.conversation", guide);
            Output.WriteLine($"lathe guide panel: {guide}");

            session.Ui.SetValue("lathe.field.command", "외경 16 30");
            session.Ui.Invoke("lathe.button.say");
            session.Ui.Pump();

            console.Sequence.Count.Should().Be(1, "the line the operator said became a step");
            console.Sequence.Steps[0].Step.Type.Should().Be(LatheStepType.Turning);
            console.Sequence.Steps[0].Step.EndDiameter.Should().Be(16);
            console.Sequence.Steps[0].Step.Length.Should().Be(30);

            console.Conversation.Lines.Should().HaveCountGreaterThan(1);
            console.Conversation.Lines[^2].IsOperator.Should().BeFalse("the console answered");
            console.Conversation.Lines[^2].Text.Should().Contain("Ø16", "the step is said back");
            console.Conversation.Lines[^1].Text.Should().Contain("번째 단계로 넣었습니다",
                "the console says which step the line became");

            session.Ui.IsVisibleAndSized("lathe.text.conversation").Should().BeTrue();
            session.Ui.IsVisibleAndSized("lathe.text.guide").Should().BeFalse(
                "the guide gives way to the list once there is a step");
            session.Ui.IsVisibleAndSized("lathe.text.echo").Should().BeTrue(
                "the console says what the action on screen would do");

            // A cut deeper than the bar is said before it runs: nothing is refused, it is named.
            session.Ui.SetValue("lathe.field.command", "외경 16 70");
            session.Ui.Invoke("lathe.button.say");
            session.Ui.Pump();

            console.HasWarnings.Should().BeTrue("a cut deeper than the bar is worth saying");
            console.WarningText.Should().Contain("바 뒤로");
            session.Ui.IsVisibleAndSized("lathe.text.warnings").Should().BeTrue();

            // …and a line that was misread is undone in the words it was said in: the warning goes
            // with the step it was about, and the answer says which step came out.
            session.Ui.SetValue("lathe.field.command", "지워");
            session.Ui.Invoke("lathe.button.say");
            session.Ui.Pump();

            console.Sequence.Count.Should().Be(1, "the last step — the one behind the bar — is gone");
            console.Conversation.Lines[^1].Text.Should().Contain("마지막 단계를 지웠습니다");
            console.HasWarnings.Should().BeFalse("nothing left in the sequence runs behind the bar");
            session.Ui.IsVisibleAndSized("lathe.text.warnings").Should().BeFalse();

            // …and the same correction with the hand that is not on the handwheel: the key beside the
            // line takes the last step back out, answers the way the word does, and goes dark when the
            // list runs out — the console's answer, not a silent press.
            session.Ui.Require<Button>("lathe.button.undo").IsEnabled.Should().BeTrue(
                "there is a step left to take back");
            session.Ui.Invoke("lathe.button.undo");
            session.Ui.Pump();

            console.Sequence.IsEmpty.Should().BeTrue("the key takes the last step back out");
            console.Conversation.Lines[^1].Text.Should().Contain("모두 지웠습니다");
            session.Ui.IsVisibleAndSized("lathe.text.guide").Should().BeTrue(
                "an empty console shows the guide again");
            session.Ui.IsVisibleAndSized("lathe.text.conversation").Should().BeTrue(
                "the guide sits above the talk — the answers said so far stay on screen beside it");
            session.Ui.Require<Button>("lathe.button.undo").IsEnabled.Should().BeFalse(
                "a dark key says there is nothing left to take back");

            ScrollViewer talkScroll = TalkScroll(session);
            talkScroll.VerticalOffset.Should().BeApproximately(talkScroll.ScrollableHeight, 1,
                "a one-line answer is followed to its last line — it is on screen, not below the fold");

            string talk = Path.Combine(artifacts.Root, "lathe-talk.png");
            session.Ui.CaptureElement("lathe.conversation", talk);
            Output.WriteLine($"lathe talk panel: {talk}");

            // The whole vocabulary, with an example of each: the answer is several lines, and it is
            // the one a turner reads when they do not know what to say.
            session.Ui.SetValue("lathe.field.command", "도움");
            session.Ui.Invoke("lathe.button.say");
            session.Ui.Pump();

            console.Conversation.Lines[^1].Text.Should().Contain("외경 20 16 30").And.Contain("전부 지워");
            session.Ui.IsVisibleAndSized("lathe.text.help").Should().BeTrue("the one-line hint stays under the box");

            // …and the list is taller than the panel, so it is the answer's first line that is on
            // screen — the whole vocabulary starts with "쓸 수 있는 말 전부", not with its last word.
            LineTop(session, console.Conversation.Lines.Count - 1).Should().BeApproximately(0, 1.5,
                "a tall answer is read from its first line");
            TalkScroll(session).VerticalOffset.Should().BeGreaterThan(0,
                "the talk moved down to that answer instead of trailing its end");

            string help = Path.Combine(artifacts.Root, "lathe-talk-help.png");
            session.Ui.CaptureElement("lathe.conversation", help);
            Output.WriteLine($"lathe talk help: {help}");

            // …and the same answer taken to its last line: the head capture stops at "쓸 수 있는 말
            // 전부" and the first examples, so where the examples end — only the 고치기 line under
            // them, the known words not said a second time — is on screen only after the talk is
            // scrolled there.
            ScrollViewer helpScroll = TalkScroll(session);
            helpScroll.ScrollToEnd();
            session.Ui.Pump();
            helpScroll.VerticalOffset.Should().BeApproximately(helpScroll.ScrollableHeight, 1,
                "the second capture shows the end of the answer, not its first line again");

            string helpTail = Path.Combine(artifacts.Root, "lathe-talk-help-tail.png");
            session.Ui.CaptureElement("lathe.conversation", helpTail);
            Output.WriteLine($"lathe talk help tail: {helpTail}");

            // …and it holds when the talk above the answer is long, which is the case the operator
            // actually hits: a few steps said after that first list, then "도움" again. The answer's
            // head still comes to the top instead of the view trailing the "고치기" line.
            for (int i = 0; i < 3; i++)
            {
                session.Ui.SetValue("lathe.field.command", "외경 " + (10 + i) + " 20");
                session.Ui.Invoke("lathe.button.say");
                session.Ui.Pump();
            }

            session.Ui.SetValue("lathe.field.command", "도움");
            session.Ui.Invoke("lathe.button.say");
            session.Ui.Pump();

            LineTop(session, console.Conversation.Lines.Count - 1).Should().BeApproximately(0, 1.5,
                "a tall answer starts at its first line however much talk sits above it");
            TalkScroll(session).VerticalOffset.Should().BeGreaterThan(TalkScroll(session).ViewportHeight,
                "reaching that line took more than one panel of list — the view was not trailing the end");

            string longHelp = Path.Combine(artifacts.Root, "lathe-talk-help-long.png");
            session.Ui.CaptureElement("lathe.conversation", longHelp);
            Output.WriteLine($"lathe talk help (long talk): {longHelp}");

            // The hint under the box already carries the samples and 도움, so an answer to a line it
            // could not read names only what went wrong — the same words are not said three times.
            session.Ui.SetValue("lathe.field.command", "우웩");
            session.Ui.Invoke("lathe.button.say");
            session.Ui.Pump();

            console.Conversation.Lines[^1].Text.Should().Be("'우웩' 는 모르는 말입니다.");
            session.Ui.IsVisibleAndSized("lathe.text.help").Should().BeTrue(
                "the hint stays under the box while the answer is on screen");

            string unknown = Path.Combine(artifacts.Root, "lathe-talk-unknown.png");
            session.Ui.CaptureElement("lathe.conversation", unknown);
            Output.WriteLine($"lathe talk unknown word: {unknown}");

            session.Ui.Capture(artifacts.ScreenPath);
        });

    /// <summary>
    /// Waits for the app's connect-time settings queries to finish before a run begins. The settings
    /// listing is a conversation of its own and a job started under it answers over its lines; the
    /// existing streaming scenarios leave the same gap by loading a file first, so this one waits.
    /// </summary>
    private static void Settle(UiSession session) => session.Ui.PumpFor(TimeSpan.FromSeconds(2));

    /// <summary>The program the GCode box is showing, as the operator reads it.</summary>
    private static string Program(UiSession session) =>
        session.Ui.Require<TextBox>("lathe.text.gcode").Text;

    /// <summary>The Korean script the editor is showing.</summary>
    private static string Script(UiSession session) =>
        session.Ui.Require<TextBox>("lathe.text.script").Text;

    /// <summary>The panel the talk scrolls in — the ScrollViewer around the conversation list.</summary>
    private static ScrollViewer TalkScroll(UiSession session)
    {
        ItemsControl talk = session.Ui.Require<ItemsControl>("lathe.text.conversation");
        return session.Ui.FindAll<ScrollViewer>().Single(scroll => scroll.IsAncestorOf(talk));
    }

    /// <summary>Where the top of the answered line at <paramref name="index"/> sits, in panel pixels.</summary>
    private static double LineTop(UiSession session, int index)
    {
        ItemsControl talk = session.Ui.Require<ItemsControl>("lathe.text.conversation");
        var line = (FrameworkElement)talk.ItemContainerGenerator.ContainerFromIndex(index);
        return line.TranslatePoint(new Point(0, 0), TalkScroll(session)).Y;
    }

    /// <summary>
    /// The blank pixels between the bottom of <paramref name="upper"/> and the top of
    /// <paramref name="lower"/> — the gap the eye uses to tell one step from the next.
    /// </summary>
    private static double GapBetween(UiSession session, FrameworkElement upper, FrameworkElement lower)
    {
        var ancestor = (Visual)session.Window.Content;
        double bottom = upper.TransformToAncestor(ancestor).Transform(new Point(0, upper.ActualHeight)).Y;
        double top = lower.TransformToAncestor(ancestor).Transform(new Point(0, 0)).Y;
        return top - bottom;
    }

    /// <summary>
    /// The pixels of <paramref name="element"/> that are not <paramref name="background"/> — what it
    /// actually drew, measured inside the region it occupies.
    /// </summary>
    private static int Painted(UiSession session, FrameworkElement element, Color background)
    {
        Point origin = element
            .TransformToAncestor((Visual)session.Window.Content)
            .Transform(new Point(0, 0));

        return Pixels.CountNonBackground(session.Window, background, new Rect(origin, element.RenderSize));
    }
}
