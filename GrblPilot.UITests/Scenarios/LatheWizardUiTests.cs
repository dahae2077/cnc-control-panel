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
using GrblPilot.Wpf.App.Features.Lathe;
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
        // The machine, and the bar that goes into it …
        "lathe.machine", "lathe.field.stockDiameter", "lathe.field.stockLength",
        "lathe.button.addStock", "lathe.text.machineEmpty",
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

            // The machine is really drawn: an empty lathe is still a machine, not blank paper.
            var machine = session.Ui.Require<LatheDrawingPanel>("lathe.machine");

            Painted(session, machine, Color.FromRgb(0x1F, 0x1F, 0x1F)).Should().BeGreaterThan(1000,
                "the machine's own shape must have been drawn, not only laid out");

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
    /// The palette picks what the presses do: the machine is always drawn, a bar on screen can be
    /// chucked and its sizes go on the drawing, and a move shows where it goes instead.
    /// </summary>
    [Fact]
    public void ThePalette_ChoosesWhatTheButtonsDo() =>
        RunScenario("lathe-palette", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.lathe");

            session.Main.Lathe.Action.Should().Be(LatheStepType.Facing, "facing is what a bar starts with");
            session.Ui.IsVisibleAndSized("lathe.machine").Should().BeTrue("the machine is always there");
            session.Ui.IsVisibleAndSized("lathe.text.machineEmpty").Should().BeTrue(
                "and it says there is nothing in the chuck yet");

            session.Ui.Invoke("lathe.radio.turning");
            session.Ui.Invoke("lathe.button.addStock");
            session.Ui.Pump();

            session.Main.Lathe.Action.Should().Be(LatheStepType.Turning);
            session.Main.Lathe.Machine.HasStock.Should().BeTrue("the bar went into the chuck");
            session.Ui.IsVisibleAndSized("lathe.text.machineEmpty").Should().BeFalse();
            session.Ui.IsVisibleAndSized("lathe.dim.length").Should().BeTrue(
                "the sizes the turn is judged by are on the drawing");
            session.Ui.IsVisibleAndSized("lathe.dim.depth").Should().BeFalse(
                "a turn has no face depth to measure");

            session.Ui.Invoke("lathe.radio.rapid");

            session.Main.Lathe.Action.Should().Be(LatheStepType.Rapid);
            session.Ui.IsVisibleAndSized("lathe.field.moveX").Should().BeTrue("a move names where it goes");
            session.Ui.IsVisibleAndSized("lathe.dim.length").Should().BeFalse(
                "a move cuts nothing, so there is nothing to measure");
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
            session.Main.Lathe.Length = 30;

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
            session.Main.Lathe.StockDiameter.Should().Be(30, "the script's settings become the console's");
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

            session.Main.Lathe.IsEditing.Should().BeTrue("the palette is changing a step, not adding one");
            session.Main.Lathe.Action.Should().Be(LatheStepType.Dwell, "the step's own action is loaded");
            session.Ui.IsVisibleAndSized("lathe.field.dwell").Should().BeTrue();
            session.Ui.IsVisibleAndSized("lathe.button.applyEdit").Should().BeTrue();

            session.Ui.SetValue("lathe.field.dwell", "3");
            session.Ui.Key("lathe.field.dwell", Key.Enter);
            session.Ui.Invoke("lathe.button.applyEdit");
            session.Ui.Pump();

            session.Main.Lathe.Sequence.Steps[0].Step.Should().Be(LatheStep.Dwell(3));
            session.Main.Lathe.Sequence.Steps[0].Number.Should().Be(1, "the edit kept the row's place");
            session.Main.Lathe.IsEditing.Should().BeFalse();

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
            string[] script = console.ScriptText.Split(Environment.NewLine);
            int stepLine = Array.FindIndex(script, line => line.StartsWith("외경")) + 1;

            console.ScriptLine = stepLine;
            session.Ui.Pump();

            session.Ui.Require<TextBox>("lathe.text.script").SelectedText
                .Should().StartWith("외경", "the script line the operator picked is the one highlighted");

            string selected = session.Ui.Require<TextBox>("lathe.text.gcode").SelectedText;

            selected.Should().NotBeNullOrWhiteSpace("the program lines it stands for are highlighted");
            selected.Split('\n').Length.Should().Be(console.ProgramSpan,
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
    /// The machine view is the console's interactive half: the bar goes into the chuck from the sizes on
    /// screen, the controller's own stroke reaches the drawing, and the tool is drawn where the DRO says
    /// it is — which is what makes the picture follow the machine rather than describe a plan.
    /// </summary>
    [Fact]
    public void TheMachineView_ShowsTheBarAndFollowsTheMachine() =>
        RunScenario("lathe-machine", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);
            Settle(session);

            session.Ui.SelectTab("shell.tab.lathe");

            session.Main.Lathe.Machine.HasStock.Should().BeFalse("nothing is in the chuck yet");
            session.Ui.Invoke("lathe.button.addStock");
            session.Ui.Pump();

            session.Main.Lathe.Machine.HasStock.Should().BeTrue();
            session.Main.Lathe.Machine.Scene.HasMaterial.Should().BeTrue("the bar is drawn in the jaws");
            session.Ui.IsVisibleAndSized("lathe.button.removeStock").Should().BeTrue(
                "a bar in the chuck can be taken back out");

            // The controller has said where the tool is and how far its slides go, so the picture has
            // both — a jog is the same thing arriving as a report.
            session.Ui.WaitFor(() => session.Main.Lathe.Machine.Scene.HasTool, TimeSpan.FromSeconds(10))
                .Should().BeTrue($"the tool must be drawn where the DRO says\n{session.DumpState()}");

            session.Ui.WaitFor(() => session.Main.Lathe.Machine.HasStroke, TimeSpan.FromSeconds(10))
                .Should().BeTrue($"the machine's own stroke must reach the picture\n{session.DumpState()}");

            session.Ui.IsVisibleAndSized("lathe.text.stroke").Should().BeTrue();

            Painted(session, session.Ui.Require<LatheDrawingPanel>("lathe.machine"),
                    Color.FromRgb(0x1F, 0x1F, 0x1F)).Should().BeGreaterThan(1000,
                "the machine and the bar in its chuck are drawn, not only laid out");

            session.Ui.Capture(artifacts.ScreenPath);

            // Taking the bar back out empties the picture again.
            session.Ui.Invoke("lathe.button.removeStock");
            session.Ui.Pump();

            session.Main.Lathe.Machine.HasStock.Should().BeFalse();
            session.Ui.IsVisibleAndSized("lathe.text.machineEmpty").Should().BeTrue(
                "the console says why the machine is empty");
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
