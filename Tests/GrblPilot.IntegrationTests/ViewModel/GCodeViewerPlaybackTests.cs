using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.Viewer;
using GrblPilot.UI.Services;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The viewer's surface with the preview wired in: one tool and one highlight, answered by the preview
/// while it is up and by the machine's follow the moment it is taken down. What the two collaborators do
/// on their own is pinned elsewhere (<c>ViewerPlaybackTests</c>, <c>ViewerFollowTests</c>); here it is the
/// choice between them that is stated.
/// </summary>
public class GCodeViewerPlaybackTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    /// <summary>A program of three one-second cutting moves along X, on lines 3, 4 and 5.</summary>
    private static readonly string[] Program = ["G21", "G90", "G1 X10 F600", "G1 X20", "G1 X30"];

    private static GCodeViewerViewModel CreateViewModel(out IGCodeViewerConfig config)
    {
        config = new GCodeViewerConfig();

        var loader = new ViewerProgramLoader(
            new GCodeProgramCompiler(
                () => new GCodeParser(new NGCExpr(new MachineStateView(new MachineState(), new WorkOffsetSource())))),
            new GCodeGeometryBuilder(() => new GCodeEmulator(), new WorkOffsetSource(),
                new MachineState(), new NullToolLengthSource()));

        return new GCodeViewerViewModel(loader, Substitute.For<IJobRunner>(),
            Substitute.For<IControllerProtocol>(), Substitute.For<IMachineState>(),
            new ImmediateUiDispatcher(), config, new NullClipboardService());
    }

    private static bool WaitFor(Func<bool> condition)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();

        while (!condition() && watch.Elapsed < Timeout)
            Thread.Sleep(20);

        return condition();
    }

    [Fact]
    public void BeforeAProgramIsLoaded_ThereIsNothingToPlay()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out _);

        viewModel.CanPlay.Should().BeFalse();
        viewModel.IsPlaybackActive.Should().BeFalse();
        viewModel.PlaybackTotal.Should().Be(0d);
    }

    [Fact]
    public void ALloadedProgram_CanBePlayed_AndTheClockIsItsExpectedTime()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out _);
        viewModel.RenderCommand.Execute(Program);

        viewModel.CanPlay.Should().BeTrue();
        viewModel.PlaybackTotal.Should().BeApproximately(3d, 1e-6, "three 10 mm moves at 600 mm/min");

        viewModel.TogglePlaybackCommand.Execute(null);

        viewModel.IsPlaying.Should().BeTrue();
        WaitFor(() => viewModel.PlaybackElapsed > 0d).Should().BeTrue("the clock is running");
        viewModel.IsPlaybackActive.Should().BeTrue();

        viewModel.TogglePlaybackCommand.Execute(null);

        viewModel.IsPlaying.Should().BeFalse("the same button holds it again");
    }

    [Fact]
    public void WhileThePreviewIsUp_TheViewDrawsItsMarker_NotTheMachines()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out _);
        viewModel.RenderCommand.Execute(Program);

        // No report has come in, so the machine's own marker stands at the origin.
        viewModel.ToolMarker.X.Should().Be(0d);
        viewModel.ExecutedSegmentCount.Should().Be(0);

        // Scrub to the middle: the preview's marker is drawn, and the machine is nowhere in it.
        viewModel.PlaybackProgress = 0.5d;

        viewModel.IsPlaybackActive.Should().BeTrue();
        viewModel.ToolMarker.X.Should().BeApproximately(15d, 1e-6);
        viewModel.ExecutedSegmentCount.Should().Be(1);
    }

    [Fact]
    public void WhileThePreviewIsUp_TheListingFollowsIt()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out _);
        viewModel.RenderCommand.Execute(Program);

        viewModel.MachineLine.Should().Be(0, "nothing has run");

        viewModel.PlaybackProgress = 0.5d;

        viewModel.MachineLine.Should().Be(4, "the preview is cutting the second move, which is line 4");
    }

    [Fact]
    public void StoppingThePreview_GivesTheViewBackToTheMachine()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out _);
        viewModel.RenderCommand.Execute(Program);

        viewModel.PlaybackProgress = 0.5d;
        viewModel.ToolMarker.X.Should().BeApproximately(15d, 1e-6);

        viewModel.StopPlaybackCommand.Execute(null);

        viewModel.IsPlaybackActive.Should().BeFalse();
        viewModel.ToolMarker.X.Should().Be(0d, "the machine's own marker is what is drawn again");
        viewModel.ExecutedSegmentCount.Should().Be(0);
        viewModel.MachineLine.Should().Be(0);
    }

    [Fact]
    public void TheSpeed_IsStoredWithTheViewersOtherOptions()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out IGCodeViewerConfig config);

        viewModel.PlaybackSpeed = 4d;

        viewModel.PlaybackSpeed.Should().Be(4d);
        config.PlaybackSpeed.Should().Be(4d, "the settings panel is what persists it");
    }

    [Fact]
    public void ANewProgram_TakesThePreviewDown()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out _);
        viewModel.RenderCommand.Execute(Program);

        viewModel.PlaybackProgress = 0.5d;
        viewModel.IsPlaybackActive.Should().BeTrue();

        // The last program's preview was a place on the last program's path; a new one is not it.
        viewModel.RenderCommand.Execute(["G21", "G90", "G1 X50 F300"]);

        viewModel.IsPlaybackActive.Should().BeFalse();
        viewModel.PlaybackElapsed.Should().Be(0d);
        viewModel.ToolMarker.X.Should().Be(0d);
    }

    [Fact]
    public void TheClockReadout_CountsTheRunOut()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out _);
        viewModel.RenderCommand.Execute(Program);

        viewModel.PlaybackClock.Should().Be("0:00 / 0:03");

        viewModel.PlaybackProgress = 0.5d;

        viewModel.PlaybackClock.Should().Be("0:01 / 0:03");
    }
}
