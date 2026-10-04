using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using GrblPilot.Avalonia.App.Features.Console;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.IntegrationTests.Mocks;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.UI.Features.Console;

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
        _console.OutputLog[1].Text.Should().StartWith("<Run");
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

        _console.OutputLog.Select(line => line.Text).Should().Equal("ALARM:1", "error:9");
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

        _console.OutputLog.Should().ContainSingle().Which.Text.Should().StartWith("[RT:0x82]");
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

    // -- Line numbers -----------------------------------

    [Fact]
    public void Lines_AreNumberedFromOne()
    {
        Report("ok");
        Report("ok");
        Report("ALARM:1");

        _console.OutputLog.Select(line => line.Number).Should().Equal(1, 2, 3);
    }

    /// <summary>
    /// The log keeps only its most recent lines. Renumbering everything as old lines fall off
    /// would move the numbers under the reader's eyes, so the count runs on instead.
    /// </summary>
    [Fact]
    public void LineNumbers_KeepCounting_WhenOldLinesFallOffTheLog()
    {
        for (int i = 0; i < 250; i++)
            Report($"ALARM:{i}");

        _console.OutputLog.Should().HaveCount(200, "the log keeps its most recent lines");
        _console.OutputLog[0].Number.Should().Be(51, "line 51 is the oldest one still held");
        _console.OutputLog[^1].Number.Should().Be(250);
    }

    [Fact]
    public void Clear_StartsANewCount()
    {
        Report("ok");
        _console.ClearCommand.Execute(null);
        Report("ok");

        _console.OutputLog.Should().ContainSingle().Which.Number.Should().Be(1);
    }

    /// <summary>
    /// The numbers have to reach the screen, not just the collection: the item template is what
    /// puts them to the left of every line.
    /// </summary>
    [AvaloniaFact]
    public void ConsoleView_RendersTheLineNumbers()
    {
        Report("ok");
        Report("ALARM:1");

        var view = new ConsoleView { DataContext = _console };
        var host = new Window { Content = view, Width = 600, Height = 300 };
        host.Show();
        Dispatcher.UIThread.RunJobs();

        var texts = host.GetLogicalDescendants()
            .OfType<TextBlock>()
            .Select(text => text.Text)
            .ToList();

        texts.Should().Contain("1");
        texts.Should().Contain("2");
        texts.Should().Contain("ALARM:1");
    }

    public void Dispose() => _services.Dispose();
}
