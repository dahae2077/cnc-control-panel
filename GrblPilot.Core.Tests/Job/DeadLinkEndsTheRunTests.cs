using FluentAssertions;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;
using NSubstitute;
using Xunit;

namespace GrblPilot.Core.Tests.Job;

/// <summary>
/// The requirement this pins: a controller that stops answering — cable out, crash, reset — must
/// end the run in <see cref="JobState.Error"/>. It used to wait for ever while the job still looked
/// active, which is what made a dead link look like a dead app.
/// </summary>
public class DeadLinkEndsTheRunTests
{
    private static readonly TimeSpan Warn = TimeSpan.FromMilliseconds(60);
    private static readonly TimeSpan Fail = TimeSpan.FromMilliseconds(240);
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(20);

    [Fact]
    public async Task ARunEndsWhenTheControllerGoesQuiet()
    {
        var controller = Substitute.For<IControllerProtocol>();
        controller.SendLineAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        using var watchdog = new LinkWatchdog(controller, Warn, Fail, Tick);
        var runner = new JobRunner(controller, new GCodeStreamer(controller), watchdog);

        string path = Path.GetTempFileName();

        try
        {
            await File.WriteAllLinesAsync(path, ["G1 X1", "G1 X2", "G1 X3"]);
            await runner.LoadFileAsync(path);

            // The link never answers: no "ok" ever comes back and no status report is raised.
            Task run = runner.StartAsync();
            await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(5)));

            runner.State.Should().Be(JobState.Error,
                "a run must not wait for a controller that never answers again");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task SilenceIsAnnouncedWhileTheRunIsWaiting()
    {
        var controller = Substitute.For<IControllerProtocol>();
        controller.SendLineAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        using var watchdog = new LinkWatchdog(controller, Warn, Fail, Tick);
        var runner = new JobRunner(controller, new GCodeStreamer(controller), watchdog);
        var reported = new List<int>();
        runner.ControllerSilence += (_, seconds) => { lock (reported) reported.Add(seconds); };

        string path = Path.GetTempFileName();

        try
        {
            await File.WriteAllLinesAsync(path, ["G1 X1", "G1 X2"]);
            await runner.LoadFileAsync(path);

            _ = runner.StartAsync();
            await Task.Delay(180);

            lock (reported)
                reported.Should().Contain(seconds => seconds > 0);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
