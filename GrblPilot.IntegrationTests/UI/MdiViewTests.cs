using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using GrblPilot.Avalonia.App.Controls;
using GrblPilot.Avalonia.App.Views;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using GrblPilot.IntegrationTests.Mocks;
using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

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
        MdiInput.CommandForKey(_mdi, Key.Enter).Should().BeNull("Enter is not an MDI shortcut");

        MdiInput.GetTarget(Find<TextBox>(view, "MdiInput")).Should().BeSameAs(_mdi,
            "the box has to find the ViewModel");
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
