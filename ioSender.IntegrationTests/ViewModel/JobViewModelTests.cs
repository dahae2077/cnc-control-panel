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

    /// <summary>
    /// Loading a file must make the total line count real. Nothing used to assign
    /// <c>TotalLines</c>, so progress stayed at 0% (and the readout showed "/0") even
    /// though the file had loaded — the debug auto-connect logged "0 lines" for a
    /// 126-line fixture.
    /// </summary>
    [Fact]
    public async Task JobViewModel_LoadFile_SetsTotalLines_FromTheRunner()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        string path = Path.Combine(Path.GetTempPath(), $"iosender-job-{Guid.NewGuid():N}.nc");
        await File.WriteAllLinesAsync(path, ["G21", "G0 X0 Y0", "G1 Z-1 F100", "M2"]);

        try
        {
            await vm.LoadFileCommand.ExecuteAsync(path);

            vm.TotalLines.Should().Be(4);
            vm.CurrentLine.Should().Be(0);
            vm.ProgressPercent.Should().Be(0.0);
            vm.FileName.Should().Be(Path.GetFileName(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Loading a file must re-evaluate <see cref="JobViewModel.CanStart"/>. The job panel binds
    /// the "▶ 사이클 시작" button's IsEnabled to it, and a binding only re-reads its source when
    /// the property raises PropertyChanged: <c>FilePath</c> is assigned during the load, and the
    /// runner stays in <c>Idle</c> (so the State setter raised nothing either). Without the
    /// notification the button stayed greyed out after a program was loaded, so a job could not
    /// be started from the job panel at all — found by running the Avalonia app against the
    /// simulator.
    /// </summary>
    [Fact]
    public async Task JobViewModel_LoadFile_NotifiesCanStart()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        var changed = new List<string>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not null)
                changed.Add(e.PropertyName);
        };

        string path = Path.Combine(Path.GetTempPath(), $"iosender-canstart-{Guid.NewGuid():N}.nc");
        await File.WriteAllLinesAsync(path, ["G21", "M2"]);

        try
        {
            await vm.LoadFileCommand.ExecuteAsync(path);

            vm.CanStart.Should().BeTrue("a loaded program can be started");
            changed.Should().Contain(nameof(JobViewModel.CanStart),
                "the start button's IsEnabled binding only updates on this notification");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task JobViewModel_UnloadFile_NotifiesCanStart()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        string path = Path.Combine(Path.GetTempPath(), $"iosender-canstart-{Guid.NewGuid():N}.nc");
        await File.WriteAllLinesAsync(path, ["G21", "M2"]);

        try
        {
            await vm.LoadFileCommand.ExecuteAsync(path);

            var changed = new List<string>();
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is not null)
                    changed.Add(e.PropertyName);
            };

            vm.UnloadFileCommand.Execute(null);

            vm.CanStart.Should().BeFalse();
            changed.Should().Contain(nameof(JobViewModel.CanStart),
                "unloading must disable the start button again");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void JobViewModel_UnloadFile_ClearsTotalLines()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        typeof(JobViewModel).GetProperty("TotalLines")!.SetValue(vm, 42);

        vm.UnloadFileCommand.Execute(null);

        vm.TotalLines.Should().Be(0);
        vm.CurrentLine.Should().Be(0);
        vm.FileName.Should().BeEmpty();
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
