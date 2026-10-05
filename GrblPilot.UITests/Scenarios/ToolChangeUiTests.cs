/*
 * ToolChangeUiTests.cs - part of GrblPilot UI tests
 *
 * A manual tool change (M6): the controller holds that line, the job asks for the tool with a modal
 * dialog, and answering it resumes the program. Before this the job sat on the M6 line until the
 * acknowledgement timeout and then died, with both cycle start and stop disabled
 * (docs/avalonia-app-review.md, finding D-6) — carried over from the Avalonia head's E2E suite before
 * that head was deleted.
 *
 * v0.02 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.UI.Features.Job;
using GrblPilot.Wpf.App.Features.Job;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>The two ways a tool change meets a running job: on its own, and while the link is busy.</summary>
public sealed class ToolChangeUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void AProgramWithAManualToolChange_AsksForTheTool_ThenFinishes() =>
        RunScenario("manual-tool-change-asks-then-finishes", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            // The app reads the firmware info and the settings right after connecting, and those
            // commands answer with "ok" too — a job started in the middle of that handshake has its
            // acknowledgements read from the settings traffic (finding D-7). Wait for the handshake,
            // like a user does.
            session.Ui.WaitFor(() => session.Main.Settings.Settings.Count > 0, TimeSpan.FromSeconds(10))
                .Should().BeTrue("the link must settle before a job starts\n" + session.DumpState());

            string path = Write(artifacts, ["G21", "G0 X0 Y0", "T1 M6", "G0 X5", "M2"]);
            _ = session.Job.LoadFileCommand.ExecuteAsync(path);

            session.Ui.WaitFor(() => session.Job.TotalLines > 0, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the program must load first\n{session.DumpState()}");

            var prompt = session.Ui.Require<TextBlock>("job.text.toolChangePrompt");
            prompt.IsVisible.Should().BeFalse("no tool change is pending yet");
            session.Ui.Require<Button>("job.button.cycleStart").Command
                .Should().BeSameAs(session.Job.StartJobCommand, "cycle start starts the run");

            // The dialog is raised by the app itself, so the trigger and the answer both run inside the
            // wait (see Ui.RunRaisedModal): a pumping call in between would leave the dialog's frame
            // nested outside the pump and hang the scenario.
            Window? dialog = session.Ui.RunRaisedModal(
                () => session.Job.StartJobCommand.Execute(null),
                window =>
            {
                var ui = new Ui(window);
                var model = (ToolChangePromptViewModel)window.DataContext;

                Ui.RequireView<ToolChangePromptView>(window).Should().BeOfType<ToolChangePromptView>();

                // The operator has to be told which tool: the parked block is the only place the
                // program says it.
                ui.Require<TextBlock>("toolChange.text.tool").Text.Should().Contain("T1",
                    "the dialog names the tool the M6 block asks for");
                ui.IsVisibleAndSized("toolChange.button.continue").Should().BeTrue(
                    "the dialog's answer must be on screen");
                ui.IsVisibleAndSized("toolChange.button.abort").Should().BeTrue(
                    "and so must the way out of it");

                // Both buttons must be wired to the prompt's own commands (the run is modal, so the
                // commands are what a test can execute — the wiring is what this checks).
                ui.Require<Button>("toolChange.button.continue").Command
                    .Should().BeSameAs(model.ContinueCommand, "the Continue button answers the prompt");
                ui.Require<Button>("toolChange.button.abort").Command
                    .Should().BeSameAs(model.AbortCommand, "the Abort button ends the job");

                // The panel as the operator sees it, for the vision pass. The dialog's own window does
                // not render into a bitmap (measured: blank), so the panel is what gets captured.
                window.UpdateLayout();
                ui.CaptureElement("toolChange.view", Path.Combine(artifacts.Root, "tool-change-dialog.png"));

                // The operator changed the tool: that is the acknowledgement cycle start sends.
                model.ContinueCommand.Execute(null);
            });

            dialog.Should().NotBeNull("a manual tool change must ask the operator, not just show a line");

            session.Ui.WaitFor(() => !dialog!.IsVisible, TimeSpan.FromSeconds(5))
                .Should().BeTrue("answering the dialog must close it");

            session.Ui.WaitFor(() => session.Job.State == JobState.Completed, TimeSpan.FromSeconds(20))
                .Should().BeTrue($"answering the dialog must release the tool change and finish the " +
                                 $"program\n{session.DumpState()}");

            session.Job.CurrentLine.Should().Be(5);
            session.Ui.Pump();
            prompt.IsVisible.Should().BeFalse("the prompt must go away once the job is done");
            session.Log.Lines.Should().Contain(line => line.Contains("TOOL_ACK"),
                "the app must acknowledge the tool change to the controller");

            session.Ui.Capture(artifacts.ScreenPath);
            Output.WriteLine($"tool change: finished at line {session.Job.CurrentLine}");
        });

    [Fact]
    public void CycleStartWhileTheSettingsHandshakeRuns_ParksTheJob_AndTheAppKeepsReceiving() =>
        RunScenario("cycle-start-during-settings-handshake", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            // The DebugAutoConnect flow: connect, load a program and press cycle start, all while the app
            // is still reading the firmware info and the settings. This used to kill reception — the job
            // stopped mid-program (the settings answers read as its acknowledgements) and no status report
            // came through any more, so the window looked frozen (finding D-7).
            string path = WriteFixture(artifacts);
            _ = session.Job.LoadFileCommand.ExecuteAsync(path);

            session.Ui.WaitFor(() => session.Job.TotalLines > 0, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the program must load first\n{session.DumpState()}");

            // The operator dismisses the dialog (its window button) instead of answering it: the panel's
            // own controls are then the way on, exactly as before the dialog existed.
            Window? dialog = session.Ui.RunRaisedModal(
                () => session.Job.StartJobCommand.Execute(null),
                window =>
                {
                    Ui.RequireView<ToolChangePromptView>(window).Should().BeOfType<ToolChangePromptView>();
                    window.Close();
                });

            dialog.Should().NotBeNull("the tool change must be asked for rather than waited through");

            session.Ui.WaitFor(() => !dialog!.IsVisible, TimeSpan.FromSeconds(5))
                .Should().BeTrue("the operator must be able to get the dialog out of the way");

            session.Status.GrblState.Should().Be(GrblStates.Tool,
                "the status reports must still be getting through");

            // The program is still parked, and cycle start is how the panel continues it.
            session.Job.StartJobCommand.Execute(null);

            session.Ui.WaitFor(() => session.Job.CurrentLine > 12, TimeSpan.FromSeconds(30))
                .Should().BeTrue($"the program must carry on past the tool change\n{session.DumpState()}");

            session.Log.Lines.Should().Contain(line => line.Contains("TOOL_ACK"),
                "the app must acknowledge the tool change to the controller");

            // The fixture is not run to the end on purpose: the simulator answers each move only after
            // simulating its duration, and its face-milling passes take seconds each.
            session.Job.StopJobCommand.Execute(null);

            session.Ui.WaitFor(() => session.Job.State == JobState.Idle, TimeSpan.FromSeconds(15))
                .Should().BeTrue($"the job must stop\n{session.DumpState()}");
        });

    private static string Write(UiArtifacts artifacts, string[] lines)
    {
        string path = Path.Combine(artifacts.Root, "tool-change.nc");
        File.WriteAllLines(path, lines);
        return path;
    }

    /// <summary>The debug fixture: a real program with a tool change, the one DebugAutoConnect loads.</summary>
    private static string WriteFixture(UiArtifacts artifacts)
    {
        string source = Path.Combine(AppContext.BaseDirectory, "test_gcode.nc");
        File.Exists(source).Should().BeTrue("test_gcode.nc must be deployed next to the test assembly");

        string path = Path.Combine(artifacts.Root, "handshake.nc");
        File.Copy(source, path, overwrite: true);
        return path;
    }
}
