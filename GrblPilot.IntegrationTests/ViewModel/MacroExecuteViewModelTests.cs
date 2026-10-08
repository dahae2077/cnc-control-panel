using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.Macros;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Macro execution used to show a message box for confirmation and then run the macro
/// regardless of the answer; the confirmation result is now honoured.
/// </summary>
public class MacroExecuteViewModelTests
{
    private static (MacroExecuteViewModel Vm, IControllerProtocol Controller, IMessageBoxService Box) Create(
        bool confirmOnExecute = true)
    {
        var controller = Substitute.For<IControllerProtocol>();
        var box = Substitute.For<IMessageBoxService>();
        var viewModel = new MacroExecuteViewModel(controller, box);
        viewModel.LoadMacros(
        [
            new Macro { Id = 1, Name = "Home", Code = "G28", ConfirmOnExecute = confirmOnExecute },
        ]);
        return (viewModel, controller, box);
    }

    [Fact]
    public async Task ExecuteMacro_Asks_And_Sends_When_Confirmed()
    {
        var (viewModel, controller, box) = Create();
        box.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>()).Returns(true);

        await viewModel.ExecuteMacroCommand.ExecuteAsync(viewModel.Macros[0]);

        await box.Received(1).ConfirmAsync(Arg.Any<string>(), Arg.Is<string>(m => m.Contains("Home")));
        await controller.Received(1).SendLineAsync("G28", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteMacro_Declined_Does_Not_Touch_The_Controller()
    {
        var (viewModel, controller, box) = Create();
        box.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>()).Returns(false);

        await viewModel.ExecuteMacroCommand.ExecuteAsync(viewModel.Macros[0]);

        await controller.DidNotReceive().SendLineAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteMacro_Without_Confirmation_Sends_Directly()
    {
        var (viewModel, controller, box) = Create(confirmOnExecute: false);

        await viewModel.ExecuteMacroCommand.ExecuteAsync(viewModel.Macros[0]);

        await box.DidNotReceive().ConfirmAsync(Arg.Any<string>(), Arg.Any<string>());
        await controller.Received(1).SendLineAsync("G28", Arg.Any<CancellationToken>());
    }
}
