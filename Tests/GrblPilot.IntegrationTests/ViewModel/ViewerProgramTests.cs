using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Job;
using GrblPilot.UI.Services;

using GrblPilot.UI.Features.Viewer;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Pins what the viewer's program does on its own: the snapshot it publishes, the counts it answers with,
/// and that a new path is announced so whoever holds the pane can start over with it.
/// </summary>
public class ViewerProgramTests
{
    /// <summary>A program whose loader builds a known path, over a runner that has no file.</summary>
    private static ViewerProgram Create(out IViewerProgramLoader loader, out IJobRunner jobs,
                                        IGCodeViewerConfig? config = null)
    {
        loader = Substitute.For<IViewerProgramLoader>();
        jobs = Substitute.For<IJobRunner>();

        jobs.Lines.Returns([]);
        loader.Load(Arg.Any<IReadOnlyList<string>>(), Arg.Any<IGCodeViewerConfig>())
              .Returns(ViewerGeometryFixture.AlongX(0d, 10d, 20d));

        return new ViewerProgram(loader, jobs, new ImmediateUiDispatcher(),
            config ?? new GCodeViewerConfig());
    }

    [Fact]
    public void Load_PublishesWhatTheLoaderBuilds()
    {
        ViewerProgram program = Create(out _, out _);

        program.Load(["G21", "G1 X10", "G1 X20"]);

        program.HasToolpath.Should().BeTrue();
        program.SegmentCount.Should().Be(2);
        program.CutCount.Should().Be(2);
        program.RapidCount.Should().Be(0);
        program.RetractCount.Should().Be(0);
        program.Bounds.Max[0].Should().Be(20d);
    }

    [Fact]
    public void Load_AnnouncesTheNewPath()
    {
        ViewerProgram program = Create(out _, out _);
        var announced = new List<ToolpathGeometry>();
        program.GeometryReplaced += (_, geometry) => announced.Add(geometry);

        program.Load(["G1 X10"]);

        announced.Should().ContainSingle("one load is one new path");
        announced[0].Should().BeSameAs(program.Geometry, "the announcement carries the snapshot itself");
    }

    [Fact]
    public void Load_TellsTheLoaderTheViewerOptions()
    {
        // The arc resolution decides how finely the path is subdivided, so the loader has to be given the
        // options the viewer is holding — not a default set of its own.
        var config = new GCodeViewerConfig { ArcResolution = 0.5d };
        ViewerProgram program = Create(out IViewerProgramLoader loader, out _, config);

        program.Load(["G1 X10"]);

        loader.Received(1).Load(
            Arg.Is<IReadOnlyList<string>>(lines => lines.Count == 1), config);
    }

    [Fact]
    public void WithoutAProgram_ThereIsNothingToDraw()
    {
        ViewerProgram program = Create(out _, out _);

        program.HasToolpath.Should().BeFalse();
        program.SegmentCount.Should().Be(0);
        program.Bounds.Max[0].Should().Be(0d);
        program.Bounds.Min[0].Should().Be(0d);
    }

    [Fact]
    public void Clear_DropsTheToolpath_AndAnnouncesIt()
    {
        ViewerProgram program = Create(out _, out _);
        program.Load(["G1 X10"]);

        var announced = new List<ToolpathGeometry>();
        program.GeometryReplaced += (_, geometry) => announced.Add(geometry);

        program.Clear();

        program.HasToolpath.Should().BeFalse();
        announced.Should().ContainSingle("dropping the program is a new (empty) path");
        announced[0].IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void Dispose_StopsFollowingTheRunner()
    {
        ViewerProgram program = Create(out _, out IJobRunner jobs);
        program.Load(["G1 X10"]);
        ToolpathGeometry loaded = program.Geometry;

        program.Dispose();
        jobs.FileChanged += Raise.Event<EventHandler>(jobs, EventArgs.Empty);

        program.Geometry.Should().BeSameAs(loaded, "the viewer has stopped listening to the runner");
    }
}
