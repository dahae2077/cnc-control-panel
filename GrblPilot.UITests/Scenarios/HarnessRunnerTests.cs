/*
 * HarnessRunnerTests.cs - part of GrblPilot UI tests
 *
 * The viewer harness measures frame rate while a scripted job pretends to run, so its runner has to
 * behave like a controller: the same states, the same line events, one line at a time. If it stops
 * doing that, the measured number stops meaning anything.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using FluentAssertions;
using GrblPilot.Core.Job;
using GrblPilot.Wpf.ViewerHarness;
using Xunit;

namespace GrblPilot.UITests.Scenarios;

/// <summary>The scripted controller behind the frame-rate measurement (docs/project-status.md §3.9).</summary>
public sealed class HarnessRunnerTests
{
    [Fact]
    public void PublishingAProgram_ReportsTheFileChangeTheViewerWaitsFor()
    {
        var runner = new ScriptedJobRunner();
        bool changed = false;
        runner.FileChanged += (_, _) => changed = true;

        runner.Publish(["G21", "G0 X0", "M2"]);

        changed.Should().BeTrue("the viewer rebuilds its geometry on this event");
        runner.TotalLines.Should().Be(3);
        runner.CurrentLine.Should().Be(0);
        runner.State.Should().Be(JobState.Idle);
    }

    [Fact]
    public void AdvancingReportsOneLineAtATime_AndCompletesPastTheEnd()
    {
        var runner = new ScriptedJobRunner();
        var reported = new List<int>();
        runner.LineCompleted += (_, line) => reported.Add(line);
        runner.Publish(["G21", "G0 X0"]);

        runner.Advance(2).Should().Be(2);
        reported.Should().Equal(1, 2);
        runner.State.Should().Be(JobState.Idle,
            "reporting the last line is not the same as the controller saying it finished");

        // Completion is reported by the next advance past the end — which is how the harness's timer
        // notices it and stops (the Avalonia harness runner behaved the same way).
        runner.Advance().Should().Be(2, "a completed program does not advance past its end");
        runner.State.Should().Be(JobState.Completed);
        reported.Should().Equal(1, 2);
    }

    [Fact]
    public async Task StartingPausingAndStoppingFollowTheJobStates()
    {
        var states = new List<JobState>();
        var runner = new ScriptedJobRunner();
        runner.StateChanged += (_, state) => states.Add(state);
        runner.Publish(["G21", "G0 X0", "M2"]);

        await runner.StartAsync();
        runner.State.Should().Be(JobState.Running);

        await runner.PauseAsync();
        runner.State.Should().Be(JobState.Paused);

        await runner.ResumeAsync();
        runner.State.Should().Be(JobState.Running);

        await runner.StopAsync();
        runner.State.Should().Be(JobState.Idle);
        runner.CurrentLine.Should().Be(0);

        states.Should().Equal(JobState.Running, JobState.Paused, JobState.Running, JobState.Idle);
    }

    [Fact]
    public async Task AStartingLine_ResumesFromThere()
    {
        var runner = new ScriptedJobRunner();
        runner.Publish(["G21", "G0 X0", "G1 X1", "M2"]);

        await runner.StartAsync(3);

        runner.CurrentLine.Should().Be(2, "resuming at line 3 means two lines are behind us");
        runner.Advance().Should().Be(3);
    }

    [Fact]
    public void ToolChangeAndSilenceAreReproducibleOnDemand()
    {
        var runner = new ScriptedJobRunner();
        int silence = -1;
        runner.ControllerSilence += (_, seconds) => silence = seconds;

        runner.AwaitToolChange();
        runner.State.Should().Be(JobState.AwaitingToolChange);

        // "링크 침묵" and its release; the status bar warning comes from this.
        runner.ReportSilence(12);
        silence.Should().Be(12);

        runner.ReportSilence(0);
        silence.Should().Be(0);
    }

    [Fact]
    public void UnloadingEmptiesTheProgram()
    {
        var runner = new ScriptedJobRunner();
        runner.Publish(["G21", "G0 X0"]);

        runner.Unload();

        runner.TotalLines.Should().Be(0);
        runner.Lines.Should().BeEmpty();
    }
}
