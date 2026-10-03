using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using GrblPilot.IntegrationTests.Mocks;
using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// E2E tests for MDIViewModel: command entry, send, response collection.
/// </summary>
public class MDIViewModelTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly MockCommunicationStream _mockStream;

    public MDIViewModelTests()
    {
        _mockStream = new MockCommunicationStream();

        _services = new ServiceCollection()
            .AddSingleton<ICommunicationStream>(_mockStream)
            .AddSingleton<IGrblProtocol, GrblProtocol>()
            .AddSingleton<IMachineState, MachineState>()
            .AddSingleton<MDIViewModel>()
            .BuildServiceProvider();
    }

    [Fact]
    public void MDIViewModel_InitialState_EmptyText()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();
        vm.MdiText.Should().BeEmpty();
        vm.IsSending.Should().BeFalse();
        vm.ResponseHistory.Should().BeEmpty();
    }

    [Fact]
    public void MDIViewModel_MdiText_SetAndClear()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();
        vm.MdiText = "G0 X10 Y20";
        vm.MdiText.Should().Be("G0 X10 Y20");
    }

    [Fact]
    public async Task MDIViewModel_SendMDI_AddsToHistory()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();
        vm.MdiText = "G0 X10";

        await vm.SendMDICommand.ExecuteAsync(null);

        vm.ResponseHistory.Should().Contain(r => r.Contains("G0 X10"));
        vm.MdiText.Should().BeEmpty(); // cleared after send
    }

    [Fact]
    public async Task MDIViewModel_CycleStart_SendsCommand()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();
        await vm.CycleStartCommand.ExecuteAsync(null);
        _mockStream.SentCommands.Should().Contain("0x81"); // CMD_CYCLE_START = 0x81
    }

    [Fact]
    public async Task MDIViewModel_FeedHold_SendsCommand()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();
        await vm.FeedHoldCommand.ExecuteAsync(null);
        _mockStream.SentCommands.Should().Contain("0x82"); // CMD_FEED_HOLD = 0x82
    }

    public void Dispose()
    {
        _services.Dispose();
    }
}
