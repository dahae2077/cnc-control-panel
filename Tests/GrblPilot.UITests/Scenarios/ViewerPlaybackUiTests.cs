/*
 * ViewerPlaybackUiTests.cs - part of GrblPilot UI tests
 *
 * Contract: the program can be played through the pane without the machine — the play button starts it,
 * the clock and the timeline move, the position slider scrubs it, and stop takes it back to the machine.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows.Controls;
using GrblPilot.App.Features.Viewer;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The playback bar in the real pane: a program long enough that the preview does not run out while it is
/// being inspected, driven from the controls the operator actually has.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class ViewerPlaybackUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>A program of minutes, so the preview is still running when it is looked at.</summary>
    private static readonly string[] Program =
    [
        "G21",
        "G0 X0 Y0 Z5",
        "G1 X600 Y0 Z-1 F60",
        "G1 X600 Y100 Z-1 F60",
        "G0 Z5",
        "M2",
    ];

    [Fact]
    public void ThePlaybackBar_DrivesThePreview() =>
        RunScenario("viewer-playback", (session, artifacts) =>
        {
            var viewModel = session.Main.GCodeViewer!;

            UiViewHost.OnInactiveWindow(session, new ToolpathView(), viewModel, ui =>
            {
                string path = Path.Combine(artifacts.Root, "viewer-playback.nc");
                File.WriteAllLines(path, Program);
                _ = session.Job.LoadFileCommand.ExecuteAsync(path);

                ui.WaitFor(() => viewModel.HasToolpath, TimeSpan.FromSeconds(5))
                    .Should().BeTrue($"the viewer must build geometry from the loaded program\n{session.DumpState()}");

                ui.PumpFor(TimeSpan.FromSeconds(1));

                // The bar is there the moment a program is, and every control in it is live.
                foreach (string id in new[]
                         {
                             "viewer.playback.play", "viewer.playback.stop", "viewer.playback.position",
                             "viewer.playback.clock", "viewer.playback.speed",
                         })
                {
                    ui.IsVisibleAndSized(id).Should().BeTrue($"{id} must be on screen and sized");
                }

                viewModel.CanPlay.Should().BeTrue("a playable path is loaded");
                viewModel.PlaybackTotal.Should().BeGreaterThan(60d, "the program is minutes long, not seconds");

                // Play: the button runs the preview, and the clock really moves.
                ui.Invoke("viewer.playback.play");

                viewModel.IsPlaying.Should().BeTrue("the play button is what starts the preview");
                ui.WaitFor(() => viewModel.PlaybackElapsed > 0d, TimeSpan.FromSeconds(5))
                    .Should().BeTrue("the clock is running");
                viewModel.IsPlaybackActive.Should().BeTrue();

                // The tool has left the start of the path (the first move is a rapid up in Z, so X is not
                // the signal here): what proves the preview is drawing is that the marker has moved off the
                // origin the machine is parked at.
                (viewModel.ToolMarker.X != 0d || viewModel.ToolMarker.Y != 0d || viewModel.ToolMarker.Z != 0d)
                    .Should().BeTrue("the preview is drawing the tool somewhere on the path");

                // The same button holds it again.
                ui.Invoke("viewer.playback.play");
                viewModel.IsPlaying.Should().BeFalse("the button toggles between play and pause");

                // The timeline slider scrubs the run, and the clock reads where it is.
                ui.Require<Slider>("viewer.playback.position").Value = 0.5d;
                ui.Pump();

                viewModel.PlaybackProgress.Should().BeApproximately(0.5d, 1e-3);
                viewModel.PlaybackElapsed.Should().BeGreaterThan(0d);
                ui.Text("viewer.playback.clock").Should().NotBeNullOrEmpty();

                // Stop: the preview is taken down and the machine's own marker is what is drawn again.
                ui.Invoke("viewer.playback.stop");
                ui.Pump();

                viewModel.IsPlaybackActive.Should().BeFalse("stop puts the preview away");
                viewModel.PlaybackElapsed.Should().Be(0d);

                ui.Capture(artifacts.ScreenPath);
                Output.WriteLine($"viewer playback: total={viewModel.PlaybackTotal:F1}s");
            });
        });
}
