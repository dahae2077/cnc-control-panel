using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Job;
using GrblPilot.Core.Macros;
using GrblPilot.UI.Features.Macros;
using GrblPilot.UI.Services;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The macro panel: it shows the stored set, a press asks before it runs, a press while a program is
/// streaming asks its own question, a run that did not go through says so, and what the editor saved
/// is on the buttons when it closes.
/// </summary>
public class MacroExecuteViewModelTests
{
    private static readonly IMessageBoxService NoDialog = Substitute.For<IMessageBoxService>();

    private static InMemoryMacroStore Store(bool confirmOnExecute = true, params string[] names) =>
        InMemoryMacroStore.Holding([.. (names.Length == 0 ? ["Home"] : names)
            .Select(name => new Macro { Name = name, Code = "G28", ConfirmOnExecute = confirmOnExecute })]);

    private static MacroExecuteViewModel Create(InMemoryMacroStore store, IMacroRunner runner,
                                               IMessageBoxService box, JobState job = JobState.Idle)
    {
        var jobRunner = Substitute.For<IJobRunner>();
        jobRunner.State.Returns(job);

        return new MacroExecuteViewModel(store, runner, box, job: jobRunner,
            diagnostics: Substitute.For<IDiagnosticsService>());
    }

    // ── The stored set ───────────────────────────────────

    [Fact]
    public void ThePanel_ShowsTheStoredMacros_NumberedForTheirButtons()
    {
        var viewModel = new MacroExecuteViewModel(Store(names: ["Home", "Spindle off"]),
            Substitute.For<IMacroRunner>(), NoDialog);

        viewModel.Macros.Select(macro => macro.Name).Should().Equal("Home", "Spindle off");
        viewModel.Macros.Select(macro => macro.Id).Should().Equal([1, 2],
            "a button's AutomationId is built from its macro's id, so two buttons cannot share one");
        viewModel.IsMessageVisible.Should().BeFalse();
    }

    [Fact]
    public void WithNothingStored_ThePanelSaysHowToAddOne()
    {
        var viewModel = new MacroExecuteViewModel(new InMemoryMacroStore(),
            Substitute.For<IMacroRunner>(), NoDialog);

        viewModel.Macros.Should().BeEmpty();
        viewModel.IsMessageVisible.Should().BeTrue();
    }

    // ── Running one ──────────────────────────────────────

    [Fact]
    public async Task ExecuteMacro_Asks_AndRuns_WhenConfirmed()
    {
        var box = Substitute.For<IMessageBoxService>();
        box.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        var runner = Substitute.For<IMacroRunner>();
        runner.RunAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(MacroRunOutcome.Completed);

        var viewModel = Create(Store(), runner, box);

        await viewModel.ExecuteMacroCommand.ExecuteAsync(viewModel.Macros[0]);

        await box.Received(1).ConfirmAsync(Arg.Any<string>(), Arg.Is<string>(m => m.Contains("Home")));
        await runner.Received(1).RunAsync("G28", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteMacro_Declined_DoesNotTouchTheController()
    {
        var box = Substitute.For<IMessageBoxService>();
        box.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>()).Returns(false);
        var runner = Substitute.For<IMacroRunner>();

        var viewModel = Create(Store(), runner, box);

        await viewModel.ExecuteMacroCommand.ExecuteAsync(viewModel.Macros[0]);

        await runner.DidNotReceive().RunAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteMacro_WithoutConfirmation_RunsDirectly()
    {
        var box = Substitute.For<IMessageBoxService>();
        var runner = Substitute.For<IMacroRunner>();
        runner.RunAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(MacroRunOutcome.Completed);

        var viewModel = Create(Store(confirmOnExecute: false), runner, box);

        await viewModel.ExecuteMacroCommand.ExecuteAsync(viewModel.Macros[0]);

        await box.DidNotReceive().ConfirmAsync(Arg.Any<string>(), Arg.Any<string>());
        await runner.Received(1).RunAsync("G28", Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// A macro pressed while a program is streaming goes out <i>between</i> the program's lines, which
    /// is rarely what a setup macro means mid-cut: that press is asked about even when the macro itself
    /// is set to run without a question.
    /// </summary>
    [Fact]
    public async Task WhileAProgramRuns_ThePressIsConfirmed_EvenWithoutTheMacrosOwnSetting()
    {
        var box = Substitute.For<IMessageBoxService>();
        box.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>()).Returns(false);
        var runner = Substitute.For<IMacroRunner>();

        var viewModel = Create(Store(confirmOnExecute: false), runner, box, JobState.Running);

        await viewModel.ExecuteMacroCommand.ExecuteAsync(viewModel.Macros[0]);

        await box.Received(1).ConfirmAsync(Arg.Any<string>(),
            Arg.Is<string>(message => message.Contains("실행 중")));
        await runner.DidNotReceive().RunAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AParkedProgram_IsAskedAboutToo()
    {
        var box = Substitute.For<IMessageBoxService>();
        box.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        var runner = Substitute.For<IMacroRunner>();
        runner.RunAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(MacroRunOutcome.Completed);

        var viewModel = Create(Store(confirmOnExecute: false), runner, box, JobState.AwaitingToolChange);

        await viewModel.ExecuteMacroCommand.ExecuteAsync(viewModel.Macros[0]);

        await box.Received(1).ConfirmAsync(Arg.Any<string>(), Arg.Any<string>());
    }

    /// <summary>
    /// A macro that did not run to the end is the operator's business: a refusal and a silence both look
    /// like nothing happening on the panel, which is how a half-sent macro goes unnoticed.
    /// </summary>
    [Theory]
    [InlineData(MacroRunOutcome.Rejected)]
    [InlineData(MacroRunOutcome.TimedOut)]
    public async Task ARunThatDidNotFinish_IsReported(MacroRunOutcome outcome)
    {
        var box = Substitute.For<IMessageBoxService>();
        var runner = Substitute.For<IMacroRunner>();
        runner.RunAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(outcome);

        var viewModel = Create(Store(confirmOnExecute: false), runner, box);

        await viewModel.ExecuteMacroCommand.ExecuteAsync(viewModel.Macros[0]);

        box.Received(1).ShowError(Arg.Any<string>(), Arg.Is<string>(message => message.Contains("Home")));
    }

    [Fact]
    public async Task WhileAMacroIsRunning_TheButtonsCannotStartAnother()
    {
        var running = new TaskCompletionSource<MacroRunOutcome>();
        var runner = Substitute.For<IMacroRunner>();
        runner.RunAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(running.Task);

        var viewModel = Create(Store(confirmOnExecute: false), runner, NoDialog);

        Task run = viewModel.ExecuteMacroCommand.ExecuteAsync(viewModel.Macros[0]);

        viewModel.IsRunning.Should().BeTrue();
        viewModel.ExecuteMacroCommand.CanExecute(viewModel.Macros[0]).Should().BeFalse();

        running.SetResult(MacroRunOutcome.Completed);
        await run;

        viewModel.IsRunning.Should().BeFalse();
        viewModel.ExecuteMacroCommand.CanExecute(viewModel.Macros[0]).Should().BeTrue();
    }

    // ── The editor ───────────────────────────────────────

    [Fact]
    public async Task OpeningTheEditor_TakesUpWhatItSaved()
    {
        InMemoryMacroStore store = Store();
        var editor = new MacroEditorViewModel(store, Substitute.For<IDiagnosticsService>());

        var viewModel = new MacroExecuteViewModel(store, Substitute.For<IMacroRunner>(), NoDialog,
            windows: new NullWindowService(), editor: editor);

        await viewModel.OpenEditorCommand.ExecuteAsync(null);

        viewModel.Macros.Should().ContainSingle().Which.Name.Should().Be("Home");

        // What the operator does in the dialog, as the dialog itself does it.
        editor.Open();
        editor.AddMacroCommand.Execute(null);
        editor.SelectedMacro!.Name = "Zero X";
        editor.SelectedMacro.Code = "G10 L20 P1 X0";
        editor.SaveMacrosCommand.Execute(null);

        await viewModel.OpenEditorCommand.ExecuteAsync(null);

        viewModel.Macros.Select(macro => macro.Name).Should().Equal("Home", "Zero X");
        viewModel.Macros.Select(macro => macro.Id).Should().Equal(1, 2);
    }

    /// <summary>Without a window service there is nothing to open — and nothing to fail over.</summary>
    [Fact]
    public async Task OpeningTheEditor_WithNoHead_DoesNothing()
    {
        var viewModel = Create(Store(), Substitute.For<IMacroRunner>(), NoDialog);

        await viewModel.OpenEditorCommand.ExecuteAsync(null);

        viewModel.Macros.Should().HaveCount(1);
    }
}
