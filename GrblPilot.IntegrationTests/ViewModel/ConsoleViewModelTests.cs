using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.IntegrationTests.Mocks;
using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The console is where protocol trouble gets diagnosed, so it must not be buried under the
/// status poll: the app asks the controller for its state four times a second, and logging
/// every answer produced a column of identical <c>&lt;Idle|...&gt;</c> lines. A report is
/// logged when the machine state changes — the state itself is the status lamp's job.
/// </summary>
public class ConsoleViewModelTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly MockCommunicationStream _stream;
    private readonly ConsoleViewModel _console;

    public ConsoleViewModelTests()
    {
        _stream = new MockCommunicationStream();

        _services = new ServiceCollection()
            .AddSingleton<ICommunicationStream>(_stream)
            .AddSingleton<IGrblProtocol, GrblProtocol>()
            .AddSingleton<ConsoleViewModel>()
            .BuildServiceProvider();

        _console = _services.GetRequiredService<ConsoleViewModel>();
    }

    private void Report(string line)
    {
        _stream.SimulateResponse(line);
    }

    private static string IdleReport => "<Idle|WPos:0.000,0.000,0.000|Bf:15,128|FS:0,0>";

    [Fact]
    public void RepeatedStatusReports_AreNotLogged()
    {
        Report(IdleReport);
        Report(IdleReport);
        Report(IdleReport);

        _console.OutputLog.Should().ContainSingle(
            "only the first report says anything new — the rest are the polling echo");
    }

    [Fact]
    public void AStateChange_IsLogged()
    {
        Report(IdleReport);
        Report("<Run|WPos:1.000,0.000,0.000|Bf:15,128|FS:500,0>");
        Report("<Run|WPos:2.000,0.000,0.000|Bf:15,128|FS:500,0>");

        _console.OutputLog.Should().HaveCount(2, "Idle → Run is news, Run → Run is not");
        _console.OutputLog[1].Should().StartWith("<Run");
    }

    [Fact]
    public void ShowAllRealTime_LogsTheWholePollingTrace()
    {
        _console.ShowAllRealTime = true;

        Report(IdleReport);
        Report(IdleReport);

        _console.OutputLog.Should().HaveCount(2, "the operator asked for every report");
    }

    [Fact]
    public void FilterRealTime_HidesTheReportsAltogether()
    {
        _console.FilterRealTime = true;

        Report(IdleReport);
        Report("<Run|WPos:1.000,0.000,0.000|Bf:15,128|FS:500,0>");

        _console.OutputLog.Should().BeEmpty();
    }

    /// <summary>An alarm explains itself in the console; the lamp only says "something is wrong".</summary>
    [Fact]
    public void AlarmsAndErrors_AreAlwaysLogged()
    {
        _console.FilterRealTime = true;

        Report("ALARM:1");
        Report("error:9");

        _console.OutputLog.Should().Equal("ALARM:1", "error:9");
    }

    [Fact]
    public void Chatter_IsLoggedOnlyWhenVerbose()
    {
        Report("ok");
        _console.OutputLog.Should().ContainSingle();

        _console.IsVerbose = false;
        Report("ok");
        _console.OutputLog.Should().ContainSingle("verbose off keeps only what matters");
    }

    /// <summary>
    /// The status request itself is the app's heartbeat, not an operator action: four markers a
    /// second would be most of the log.
    /// </summary>
    [Fact]
    public async Task StatusPollRequests_AreNotLogged()
    {
        await _services.GetRequiredService<IGrblProtocol>().StatusReportAsync();

        _console.OutputLog.Should().BeEmpty("the poll request is not worth a line of its own");
    }

    [Fact]
    public async Task OtherRealTimeCommands_AreLogged()
    {
        await _services.GetRequiredService<IGrblProtocol>().FeedHoldAsync();

        _console.OutputLog.Should().ContainSingle().Which.Should().StartWith("[RT:0x82]");
    }

    /// <summary>Clearing the log also forgets the last state, so the next report is news again.</summary>
    [Fact]
    public void Clear_ResetsTheStateTracking()
    {
        Report(IdleReport);
        _console.ClearCommand.Execute(null);
        Report(IdleReport);

        _console.OutputLog.Should().ContainSingle();
    }

    public void Dispose() => _services.Dispose();
}
