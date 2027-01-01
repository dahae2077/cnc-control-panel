using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;
using GrblPilot.IntegrationTests.Mocks;

namespace GrblPilot.IntegrationTests.Scenarios;

/// <summary>
/// Drives a manual tool change through the real protocol stack over a mock stream: a job parks on
/// the M6 line, the operator acknowledges the change with cycle start, and the program continues.
/// <para>
/// The real end-to-end path (real simulator over TCP) is covered by
/// <c>GrblPilot.UITests</c>; this scenario pins the same sequence down without a socket, so it can be
/// debugged line by line.
/// </para>
/// </summary>
public class ManualToolChangeScenarioTests : IDisposable
{
    private readonly MockCommunicationStream _stream = new();
    private readonly IControllerProtocol _controller;
    private readonly GCodeStreamer _streamer;
    private readonly JobRunner _runner;
    private readonly string _file;

    public ManualToolChangeScenarioTests()
    {
        _controller = new GrblProtocol(_stream);

        // Answer every line except the tool change, which the controller holds back.
        _controller.CommandSent += (_, command) =>
        {
            if (!command.StartsWith("> ", StringComparison.Ordinal))
                return;

            if (command.Contains("M6", StringComparison.Ordinal))
                return;

            _stream.SimulateResponse("ok");
        };

        _streamer = new GCodeStreamer(_controller, TimeSpan.FromSeconds(5));
        _runner = new JobRunner(_controller, _streamer);
        _file = Path.Combine(Path.GetTempPath(), $"toolchange-{Guid.NewGuid():N}.nc");
    }

    [Fact]
    public async Task ManualToolChange_ParksAndResumes_OverTheRealProtocol()
    {
        await File.WriteAllLinesAsync(_file, ["G21", "G0 X0 Y0", "T1 M6", "G0 X5", "M2"]);
        await _runner.LoadFileAsync(_file);

        Task run = _runner.StartAsync();
        await WaitForAsync(() => _runner.CurrentLine == 2, "the M6 line must be in flight");
        _stream.SentCommands.Should().EndWith("N3 T1 M6");

        // What the controller reports while the change is pending.
        _stream.SimulateStatusReport("<Tool|MPos:0.000,0.000,0.000|Bf:15,128|FS:0.0,0>");
        await WaitForAsync(() => _runner.State == JobState.AwaitingToolChange, "the job must park");

        // Cycle start: the operator changed the tool. The app acknowledges the change and then
        // starts the cycle - grblHAL only leaves the secondary input buffer on the cycle start
        // (agent/specs/grbl-protocol.md §8).
        Task resuming = _runner.ResumeAsync();
        await WaitForAsync(() => _stream.SentCommands.Contains("0xA3"),
            "the tool change must be acknowledged");
        await WaitForAsync(() => _stream.SentCommands.LastOrDefault() == "0x81",
            "the cycle start must follow the acknowledgement");
        _stream.SimulateResponse("ok");

        await WaitForAsync(() => _runner.State == JobState.Completed, "the program must run to the end");
        await resuming;
        await run;

        _stream.SentCommands.Should().Contain("N4 G0 X5").And.Contain("N5 M2");
        _runner.CurrentLine.Should().Be(5);
    }

    /// <summary>Pumps until the condition holds, so a stall fails the assert instead of hanging.</summary>
    private static async Task WaitForAsync(Func<bool> condition, string because)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
                return;

            await Task.Delay(10);
        }

        condition().Should().BeTrue(because);
    }

    public void Dispose()
    {
        File.Delete(_file);
        _stream.Dispose();
    }
}
