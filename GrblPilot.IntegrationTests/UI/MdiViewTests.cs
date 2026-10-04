using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using GrblPilot.Avalonia.App.Controls;
using GrblPilot.Avalonia.App.Features.Mdi;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using GrblPilot.IntegrationTests.Mocks;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.UI.Features.Mdi;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// The MDI box as a command line: its keys are wired to the ViewModel's history and completion,
/// and the completion is shown where Tab can take it.
/// </summary>
public class MdiViewTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly MockCommunicationStream _stream;
    private readonly MDIViewModel _mdi;

    public MdiViewTests()
    {
        _stream = new MockCommunicationStream();

        _services = new ServiceCollection()
            .AddSingleton<ICommunicationStream>(_stream)
            .AddSingleton<IGrblProtocol, GrblProtocol>()
            .AddSingleton<IMachineState, MachineState>()
            .AddSingleton<MDIViewModel>()
            .BuildServiceProvider();

        _mdi = _services.GetRequiredService<MDIViewModel>();
    }

    [AvaloniaFact]
    public void MdiInput_IsWired_ToHistoryRecallAndCompletion()
    {
        var view = ShowView();

        MdiInput.CommandForKey(_mdi, Key.Up).Should().BeSameAs(_mdi.RecallPreviousCommand);
        MdiInput.CommandForKey(_mdi, Key.Down).Should().BeSameAs(_mdi.RecallNextCommand);
        MdiInput.CommandForKey(_mdi, Key.Tab).Should().BeSameAs(_mdi.AcceptSuggestionCommand);
        MdiInput.CommandForKey(_mdi, Key.Enter).Should().BeNull(
            "Enter is decided by the caret, not a fixed command");

        var input = Find<TextBox>(view, "MdiInput");

        MdiInput.GetTarget(input).Should().BeSameAs(_mdi, "the box has to find the ViewModel");
        input.AcceptsReturn.Should().BeTrue("a command may be written over several lines");
    }

    /// <summary>
    /// Enter opens a line; a second Enter on the empty line it opened sends. This is the rule the
    /// view applies, so it is pinned here without driving key events.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("G0 X10", 6, false)]         // pressed while writing the command
    [InlineData("G0 X10", 3, false)]         // even in the middle of it
    [InlineData("G0 X10\n", 7, true)]        // on the empty line the first Enter opened
    [InlineData("G0 X10\r\n", 8, true)]      // the same with Windows line endings
    [InlineData("G0 X10\nG1 Y0", 14, false)] // a second command line has content of its own
    [InlineData("G0 X10\n\n", 8, true)]      // a deliberately blank line also sends
    [InlineData("G0 X10\n   ", 11, true)]    // whitespace alone is still an empty line
    [InlineData("", 0, false)]               // nothing to send: Enter just opens the line
    [InlineData("   ", 3, false)]
    [InlineData("G0 X10\n", 0, false)]       // the first line holds the command
    public void Enter_Sends_OnlyFromAnEmptyLineThatHasSomethingAboveIt(string text, int caret, bool sends)
    {
        MdiInput.EnterSends(text, caret).Should().Be(sends);
    }

    /// <summary>
    /// While a multi-line command is being written, ↑/↓ move the caret; only at the ends of the
    /// text do they walk the history instead.
    /// </summary>
    [AvaloniaFact]
    public void Arrows_WalkTheHistory_OnlyFromTheEndsOfTheText()
    {
        const string text = "G0 X10\nG1 Y0\nM3";

        MdiInput.IsOnFirstLine(text, 3).Should().BeTrue("the caret is in the first line");
        MdiInput.IsOnFirstLine(text, 8).Should().BeFalse("and now it is in the second");

        MdiInput.IsOnLastLine(text, 8).Should().BeFalse("the second line is not the last one");
        MdiInput.IsOnLastLine(text, 17).Should().BeTrue("the third line is");
    }

    [AvaloniaFact]
    public async Task MdiPanel_ShowsTheCompletionHint_WhileThereIsOne()
    {
        var view = ShowView();
        var hintRow = Find<StackPanel>(view, "CompletionHintPanel");
        var hint = Find<TextBlock>(view, "CompletionHint");

        hintRow.IsVisible.Should().BeFalse("there is nothing to complete yet");

        await Send("G0 X10 Y20");
        _mdi.MdiText = "G0 X1";
        Dispatcher.UIThread.RunJobs();

        hintRow.IsVisible.Should().BeTrue();
        hint.Text.Should().Be("G0 X10 Y20", "the hint shows exactly what Tab would insert");
    }

    private MDIView ShowView()
    {
        var view = new MDIView { DataContext = _mdi };
        var host = new Window { Content = view, Width = 460, Height = 180 };
        host.Show();
        Dispatcher.UIThread.RunJobs();

        return view;
    }

    private static T Find<T>(MDIView view, string name) where T : Control =>
        view.GetLogicalDescendants().OfType<T>().Single(control => control.Name == name);

    /// <summary>Sends through the ViewModel, answering like the controller would.</summary>
    private async Task Send(string command)
    {
        _mdi.MdiText = command;

        Task sending = _mdi.SendMDICommand.ExecuteAsync(null);
        _stream.SimulateResponse("ok");

        await sending;
    }

    public void Dispose() => _services.Dispose();
}
