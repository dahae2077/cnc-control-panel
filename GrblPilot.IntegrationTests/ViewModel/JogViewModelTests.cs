using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using GrblPilot.IntegrationTests.Mocks;
using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// E2E tests for JogViewModel: step selection, axis commands, cancel.
/// </summary>
public class JogViewModelTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly MockCommunicationStream _mockStream;

    public JogViewModelTests()
    {
        _mockStream = new MockCommunicationStream();

        _services = new ServiceCollection()
            .AddSingleton<ICommunicationStream>(_mockStream)
            .AddSingleton<IGrblProtocol, GrblProtocol>()
            .AddSingleton<IMachineState, MachineState>()
            .AddSingleton<JogViewModel>()
            .BuildServiceProvider();
    }

    [Fact]
    public void JogViewModel_InitialState_ContinuousMode()
    {
        var vm = _services.GetRequiredService<JogViewModel>();
        vm.JogStepIndex.Should().Be(0); // default index
        vm.IsJogging.Should().BeFalse();
    }

    [Fact]
    public void JogViewModel_StepSelection_ChangesStepDistance()
    {
        var vm = _services.GetRequiredService<JogViewModel>();

        vm.JogStepIndex = 2; // 0.1mm
        vm.CurrentStepDistance.Should().Be(0.1);

        vm.JogStepIndex = 4; // 10.0mm
        vm.CurrentStepDistance.Should().Be(10.0);
    }

    [Fact]
    public async Task JogViewModel_JogXPlus_SendsJogCommand()
    {
        var vm = _services.GetRequiredService<JogViewModel>();
        vm.JogStepIndex = 2; // 0.1mm step
        vm.JogFeedRate = 500;

        await vm.JogXPlusCommand.ExecuteAsync(null);

        _mockStream.SentCommands.Should().Contain(c => c.StartsWith("$J=G91 X") && c.Contains("0.100"));
    }

    [Fact]
    public async Task JogViewModel_JogCancel_SendsCancelCommand()
    {
        var vm = _services.GetRequiredService<JogViewModel>();
        await vm.JogCancelCommand.ExecuteAsync(null);
        _mockStream.SentCommands.Should().Contain("0x85"); // CMD_JOG_CANCEL = 0x85
    }

    public void Dispose()
    {
        _services.Dispose();
    }
}
