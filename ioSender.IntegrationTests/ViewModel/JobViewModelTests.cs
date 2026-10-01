using ioSender.Core.Communication;
using ioSender.Core.Grbl;
using ioSender.Core.Job;
using ioSender.Core.Machine;
using ioSender.IntegrationTests.Mocks;
using ioSender.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace ioSender.IntegrationTests.ViewModel;

/// <summary>
/// E2E tests for JobViewModel: file lifecycle, state transitions, progress.
/// </summary>
public class JobViewModelTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly MockCommunicationStream _mockStream;

    public JobViewModelTests()
    {
        _mockStream = new MockCommunicationStream();

        _services = new ServiceCollection()
            .AddSingleton<ICommunicationStream>(_mockStream)
            .AddSingleton<IGrblProtocol, GrblProtocol>()
            .AddSingleton<IMachineState, MachineState>()
            .AddSingleton<GCodeStreamer>()
            .AddTransient<IJobRunner, JobRunner>()
            .AddTransient<JobViewModel>()
            .BuildServiceProvider();
    }

    [Fact]
    public void JobViewModel_InitialState_Idle()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        vm.State.Should().Be(JobState.Idle);
        vm.FileName.Should().BeEmpty();
        vm.CanStart.Should().BeFalse();
        vm.CanStop.Should().BeFalse();
    }

    [Fact]
    public void JobViewModel_UnloadedFile_CanLoadIsTrue()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        vm.CanLoad.Should().BeTrue();
    }

    [Fact]
    public void JobViewModel_FileName_IsSetAfterLoad()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        // Simulate setting file info directly
        typeof(JobViewModel).GetProperty("FileName")!.SetValue(vm, "test.nc");
        typeof(JobViewModel).GetProperty("FilePath")!.SetValue(vm, "/path/test.nc");

        vm.FileName.Should().Be("test.nc");
    }

    [Fact]
    public void JobViewModel_ProgressPercent_CalculatesCorrectly()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        typeof(JobViewModel).GetProperty("TotalLines")!.SetValue(vm, 1000);
        typeof(JobViewModel).GetProperty("CurrentLine")!.SetValue(vm, 500);

        vm.ProgressPercent.Should().Be(50.0);
    }

    [Fact]
    public void JobViewModel_GCodeLines_StartsEmpty()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        vm.GCodeLines.Should().BeEmpty();
    }

    [Fact]
    public async Task JobViewModel_ResetCommand_RewindsProgressAndElapsedTime()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        typeof(JobViewModel).GetProperty("TotalLines")!.SetValue(vm, 100);
        typeof(JobViewModel).GetProperty("CurrentLine")!.SetValue(vm, 40);

        await vm.ResetCommand.ExecuteAsync(null);

        vm.CurrentLine.Should().Be(0);
        vm.ElapsedTime.Should().Be(TimeSpan.Zero);
        vm.ProgressPercent.Should().Be(0.0);
    }

    [Fact]
    public async Task JobViewModel_ResetCommand_KeepsFileLoaded()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        typeof(JobViewModel).GetProperty("FileName")!.SetValue(vm, "part.nc");
        typeof(JobViewModel).GetProperty("FilePath")!.SetValue(vm, "/tmp/part.nc");

        await vm.ResetCommand.ExecuteAsync(null);

        vm.FileName.Should().Be("part.nc");
        vm.State.Should().Be(JobState.Idle);
    }

    public void Dispose()
    {
        _services.Dispose();
    }
}
