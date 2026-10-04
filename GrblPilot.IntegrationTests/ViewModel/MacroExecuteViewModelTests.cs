using System.Collections.ObjectModel;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Grbl;
using GrblPilot.UI.Features.Macros;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Macro execution used to show a message box for confirmation and then run the macro
/// regardless of the answer; the confirmation result is now honoured.
/// </summary>
public class MacroExecuteViewModelTests
{
    private static (MacroExecuteViewModel Vm, IGrblProtocol Grbl, IMessageBoxService Box) Create(
        bool confirmOnExecute = true)
    {
        var grbl = Substitute.For<IGrblProtocol>();
        var box = Substitute.For<IMessageBoxService>();
        var viewModel = new MacroExecuteViewModel(grbl, box, Substitute.For<IMacroEditorService>());
        viewModel.LoadMacros(
        [
            new Macro { Id = 1, Name = "Home", Code = "G28", ConfirmOnExecute = confirmOnExecute },
        ]);
        return (viewModel, grbl, box);
    }

    [Fact]
    public async Task ExecuteMacro_Asks_And_Sends_When_Confirmed()
    {
        var (viewModel, grbl, box) = Create();
        box.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>()).Returns(true);

        await viewModel.ExecuteMacroCommand.ExecuteAsync(viewModel.Macros[0]);

        await box.Received(1).ConfirmAsync(Arg.Any<string>(), Arg.Is<string>(m => m.Contains("Home")));
        await grbl.Received(1).SendLineAsync("G28", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteMacro_Declined_Does_Not_Touch_The_Controller()
    {
        var (viewModel, grbl, box) = Create();
        box.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>()).Returns(false);

        await viewModel.ExecuteMacroCommand.ExecuteAsync(viewModel.Macros[0]);

        await grbl.DidNotReceive().SendLineAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteMacro_Without_Confirmation_Sends_Directly()
    {
        var (viewModel, grbl, box) = Create(confirmOnExecute: false);

        await viewModel.ExecuteMacroCommand.ExecuteAsync(viewModel.Macros[0]);

        await box.DidNotReceive().ConfirmAsync(Arg.Any<string>(), Arg.Any<string>());
        await grbl.Received(1).SendLineAsync("G28", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void EditMacros_Is_A_NoOp_When_The_Host_Has_No_Editor()
    {
        var editor = Substitute.For<IMacroEditorService>();
        editor.IsAvailable.Returns(false);
        var viewModel = new MacroExecuteViewModel(
            Substitute.For<IGrblProtocol>(),
            Substitute.For<IMessageBoxService>(),
            editor);

        viewModel.CanEditMacros.Should().BeFalse();
        viewModel.EditMacrosCommand.Execute(null);

        editor.DidNotReceive().ShowEditor(Arg.Any<ObservableCollection<Macro>>());
    }
}
