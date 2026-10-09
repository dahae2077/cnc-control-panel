using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.UI.Features.Viewer;
using GrblPilot.UI.Services;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Pins the viewer's preview on its own: the clock over the path's own times, what it publishes while it
/// runs — the marker, the highlight, the line — and how play, pause, stop and scrubbing move it.
/// </summary>
/// <remarks>
/// The arithmetic is Core's (<c>ToolpathTimelineTests</c>); what is pinned here is the clock that drives it
/// and the surface the view model re-publishes.
/// </remarks>
public class ViewerPlaybackTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    /// <summary>Cutting moves along X, each taking one second, each on its own line (3, 4, …).</summary>
    private static ToolpathGeometry Path(params double[] x)
    {
        int moves = Math.Max(0, x.Length - 1);

        var segments = new float[moves * ToolpathGeometry.FloatsPerSegment];
        var kinds = new byte[moves];
        var lines = new uint[moves];
        var seconds = new float[moves];
        var bounds = new GcodeBoundingBox();

        for (int i = 0; i < moves; i++)
        {
            int offset = i * ToolpathGeometry.FloatsPerSegment;

            segments[offset] = (float)x[i];
            segments[offset + 3] = (float)x[i + 1];

            kinds[i] = (byte)ToolpathMoveType.Cut;
            lines[i] = (uint)(3 + i);
            seconds[i] = 1f;

            bounds.AddPoint(new Point3D(x[i], 0d, 0d));
            bounds.AddPoint(new Point3D(x[i + 1], 0d, 0d));
        }

        bounds.Conclude();

        return new ToolpathGeometry(segments, kinds, lines, bounds, LatheMode.Disabled, seconds);
    }

    private static ViewerPlayback Create(GCodeViewerConfig? config = null) =>
        new(new ImmediateUiDispatcher(), config ?? new GCodeViewerConfig());

    private static bool WaitFor(Func<bool> condition)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();

        while (!condition() && watch.Elapsed < Timeout)
            Thread.Sleep(20);

        return condition();
    }

    [Fact]
    public void BeforeAPathIsTracked_ThereIsNothingToPlay()
    {
        ViewerPlayback playback = Create();

        playback.HasTimeline.Should().BeFalse();
        playback.IsActive.Should().BeFalse();
    }

    [Fact]
    public void TrackingAPath_PublishesItsLengthAndStartsAtTheBeginning()
    {
        ViewerPlayback playback = Create();
        playback.Track(Path(0d, 10d, 20d, 30d));

        playback.HasTimeline.Should().BeTrue();
        playback.TotalSeconds.Should().BeApproximately(3d, 1e-6);
        playback.ElapsedSeconds.Should().Be(0d);
        playback.Progress.Should().Be(0d);
        playback.ExecutedSegments.Should().Be(0);
        playback.Line.Should().Be(3, "the first move is line 3");
        playback.IsActive.Should().BeFalse("a path that has not been started is not a preview");
    }

    [Fact]
    public void Seeking_PutsTheToolWhereTheTimeSays()
    {
        ViewerPlayback playback = Create();
        playback.Track(Path(0d, 10d, 20d));

        // One and a half seconds into a two-second run: the first move is done and the tool is half way
        // along the second.
        playback.Seek(1.5d);

        playback.ExecutedSegments.Should().Be(1);
        playback.Marker.X.Should().BeApproximately(15d, 1e-6);
        playback.Line.Should().Be(4);
        playback.ElapsedSeconds.Should().BeApproximately(1.5d, 1e-6);
        playback.Progress.Should().BeApproximately(0.75d, 1e-6);
        playback.IsActive.Should().BeTrue("the preview is up once it has been moved off the start");
    }

    [Fact]
    public void SeekingByFraction_IsTheTimelineSlidersDoor()
    {
        ViewerPlayback playback = Create();
        playback.Track(Path(0d, 10d, 20d));

        playback.SeekFraction(0.5d);

        playback.ElapsedSeconds.Should().BeApproximately(1d, 1e-6);
        playback.ExecutedSegments.Should().Be(1);
        playback.Marker.X.Should().BeApproximately(10d, 1e-6);
    }

    [Fact]
    public void Stopping_PutsTheClockBackAndTakesThePreviewDown()
    {
        ViewerPlayback playback = Create();
        playback.Track(Path(0d, 10d, 20d));

        playback.Seek(2d);
        playback.IsActive.Should().BeTrue();

        playback.Stop();

        playback.ElapsedSeconds.Should().Be(0d);
        playback.ExecutedSegments.Should().Be(0);
        playback.IsActive.Should().BeFalse("the preview is taken down, so the machine's marker is drawn again");
        playback.IsPlaying.Should().BeFalse();
    }

    [Fact]
    public void Playing_RunsTheClockForward()
    {
        ViewerPlayback playback = Create();
        playback.Track(Path(0d, 10_000d));

        playback.Play();

        playback.IsPlaying.Should().BeTrue();
        playback.IsActive.Should().BeTrue();

        WaitFor(() => playback.ElapsedSeconds > 0d).Should().BeTrue("the clock is running");
        WaitFor(() => playback.Marker.X > 0d).Should().BeTrue("and the tool is travelling");

        playback.Pause();

        playback.IsPlaying.Should().BeFalse();
    }

    [Fact]
    public void APausedPreview_KeepsWhereItStopped()
    {
        ViewerPlayback playback = Create();
        playback.Track(Path(0d, 10_000d));

        playback.Play();
        WaitFor(() => playback.ElapsedSeconds > 0.1d).Should().BeTrue();

        playback.Pause();
        double stopped = playback.ElapsedSeconds;

        Thread.Sleep(120);

        playback.ElapsedSeconds.Should().Be(stopped, "a held clock does not creep");
        playback.IsActive.Should().BeTrue("it is still where the operator left it");
    }

    [Fact]
    public void PlayingAShortProgram_StopsItselfAtTheEnd()
    {
        ViewerPlayback playback = Create();
        playback.Track(Path(0d, 10d));   // one second of path

        playback.Speed = 20d;            // run it out well within the timeout
        playback.Play();

        WaitFor(() => !playback.IsPlaying).Should().BeTrue("the clock stops on its own last frame");
        playback.ExecutedSegments.Should().Be(1);
        playback.Marker.X.Should().BeApproximately(10d, 1e-6);
        playback.IsActive.Should().BeTrue("the finished part stays up");
    }

    [Fact]
    public void PlayingWithNoPath_DoesNothing()
    {
        ViewerPlayback playback = Create();

        playback.Play();

        playback.IsPlaying.Should().BeFalse();
        playback.IsActive.Should().BeFalse();
    }

    [Fact]
    public void TheSpeed_ComesFromTheStoredSetting()
    {
        var config = new GCodeViewerConfig { PlaybackSpeed = 5d };
        ViewerPlayback playback = Create(config);

        playback.Speed.Should().Be(5d);

        playback.Speed = 0d;

        playback.Speed.Should().Be(1d, "a clock that runs at zero would never move");
        config.PlaybackSpeed.Should().Be(1d, "and the setting follows it");
    }

    [Fact]
    public void AfterDispose_AFinishedTimeoutChangesNothing()
    {
        ViewerPlayback playback = Create();
        playback.Track(Path(0d, 10_000d));

        playback.Play();
        WaitFor(() => playback.ElapsedSeconds > 0d).Should().BeTrue();

        playback.Dispose();
        double stopped = playback.ElapsedSeconds;

        Thread.Sleep(120);

        playback.ElapsedSeconds.Should().Be(stopped, "the run in flight has been ended");
        playback.IsPlaying.Should().BeFalse();
    }
}
