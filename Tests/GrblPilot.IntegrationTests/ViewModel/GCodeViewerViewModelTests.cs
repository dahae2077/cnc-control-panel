using GrblPilot.UI.Extensions;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.UI.Features.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Pins the viewer ViewModel contract: a loaded program becomes one snapshot with real bounds,
/// the progress highlight follows the machine's reported coordinates
/// (<c>GCodeViewerToolMotionTests</c>), and the camera round-trips through the viewer settings.
/// </summary>
public class GCodeViewerViewModelTests
{
    private readonly ServiceProvider _provider;

    public GCodeViewerViewModelTests()
    {
        _provider = SharedComposition.Create().BuildServiceProvider();
    }

    private GCodeViewerViewModel CreateViewModel() =>
        _provider.GetRequiredService<GCodeViewerViewModel>();

    /// <summary>Load program lines the way the file-does: straight into the viewer.</summary>
    private static void Load(GCodeViewerViewModel viewModel, params string[] lines) =>
        viewModel.RenderCommand.Execute(lines);

    [Fact]
    public void Render_ExposesTheToolpathSnapshot()
    {
        var viewModel = CreateViewModel();

        Load(viewModel, "G0 X-5 Y0", "G1 X10 Y0", "G1 X10 Y10");

        viewModel.HasToolpath.Should().BeTrue();
        viewModel.SegmentCount.Should().Be(3);
        viewModel.RapidCount.Should().Be(1);
        viewModel.CutCount.Should().Be(2);
        viewModel.ExecutedSegmentCount.Should().Be(0);
    }

    [Fact]
    public void Render_ExposesRealBounds()
    {
        // The bounds used to stay at their zero initialisation forever.
        var viewModel = CreateViewModel();

        Load(viewModel, "G0 X0 Y0", "G1 X10 Y20 Z-3");

        viewModel.Bounds.Max[0].Should().Be(10d);
        viewModel.Bounds.Max[1].Should().Be(20d);
        viewModel.Bounds.Min[2].Should().Be(-3d);
    }

    [Fact]
    public void Render_NotifiesOncePerSnapshotInsteadOfPerMove()
    {
        var viewModel = CreateViewModel();
        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Load(viewModel, "G1 X1", "G1 X2", "G1 X3", "G1 X4");

        // One geometry change plus its derived properties; not one notification per move.
        changed.Should().Contain(nameof(GCodeViewerViewModel.SegmentCount));
        changed.Where(name => name == nameof(GCodeViewerViewModel.SegmentCount))
               .Should().HaveCount(1);
    }

    [Fact]
    public void Clear_DropsTheToolpath()
    {
        var viewModel = CreateViewModel();
        Load(viewModel, "G1 X10");

        viewModel.ClearCommand.Execute(null);

        viewModel.HasToolpath.Should().BeFalse();
        viewModel.SegmentCount.Should().Be(0);
        viewModel.ExecutedSegmentCount.Should().Be(0);
        viewModel.Bounds.Max[0].Should().Be(0d);
    }

    [Fact]
    public void Render_WithoutTokens_LeavesAnEmptyToolpath()
    {
        var viewModel = CreateViewModel();

        viewModel.RenderCommand.Execute(null);

        viewModel.HasToolpath.Should().BeFalse();
    }

    [Fact]
    public void FitToView_FramesTheToolpathInTheViewport()
    {
        var viewModel = CreateViewModel();
        viewModel.SetViewport(new ViewportSize(800, 600));
        Load(viewModel, "G0 X0 Y0", "G1 X100 Y50");

        ((double)viewModel.Camera.Target.X).Should().BeApproximately(50d, 1e-3);

        foreach (float x in new[] { 0f, 100f })
        {
            viewModel.Camera.Project(new System.Numerics.Vector3(x, 0f, 0f),
                new ViewportSize(800, 600), out System.Numerics.Vector2 screen, out _)
                .Should().BeTrue();
            screen.X.Should().BeInRange(0f, 800f);
        }
    }

    [Fact]
    public void FitToView_WithoutAViewport_LeavesTheCameraAlone()
    {
        var viewModel = CreateViewModel();
        double before = viewModel.Camera.Distance;

        Load(viewModel, "G0 X0 Y0", "G1 X100 Y50");
        viewModel.FitToViewCommand.Execute(null);

        viewModel.Camera.Distance.Should().Be(before);
    }

    [Fact]
    public void SetViewMode_RecordsTheModeInTheSettings()
    {
        var viewModel = CreateViewModel();

        viewModel.SetViewModeCommand.Execute(ViewerCamera.ModeXZ);

        viewModel.Camera.ViewMode.Should().Be(ViewerCamera.ModeXZ);
        _provider.GetRequiredService<IGCodeViewerConfig>().ViewMode.Should().Be(ViewerCamera.ModeXZ);
    }

    [Fact]
    public void Navigate_OrbitingAPlaneView_LeavesItAndRecordsTheFreeView()
    {
        var viewModel = CreateViewModel();
        viewModel.SetViewport(new ViewportSize(800, 600));
        viewModel.SetViewModeCommand.Execute(ViewerCamera.ModeXY);

        viewModel.Navigate(ViewerDrag.Rotate, 40d, 0d);

        viewModel.Camera.ViewMode.Should().Be(ViewerCamera.Mode3D);
        viewModel.Camera.IsPlaneLocked.Should().BeFalse();
        _provider.GetRequiredService<IGCodeViewerConfig>().ViewMode.Should().Be(ViewerCamera.Mode3D,
            "the saved mode must follow the camera out of the plane view it was dragged off");
    }

    [Fact]
    public void ZoomAtPointer_ZoomsAboutThePointerRatherThanThePane()
    {
        var viewModel = CreateViewModel();
        viewModel.SetViewport(new ViewportSize(800, 600));
        Load(viewModel, "G0 X0 Y0", "G1 X100 Y50");

        System.Numerics.Vector3 target = viewModel.Camera.Target;
        double before = viewModel.Camera.Distance;

        // The top right corner of the pane: zooming there must pull the target towards it.
        viewModel.ZoomAtPointer(1d, new System.Numerics.Vector2(790f, 10f));

        viewModel.Camera.Distance.Should().BeLessThan(before);
        viewModel.Camera.Target.Should().NotBe(target,
            "zooming about a corner moves the target out to it, not about the middle of the pane");
    }

    [Fact]
    public void RestoreView_WithoutASavedView_LeavesTheCameraWhereItIs()
    {
        var viewModel = CreateViewModel();
        viewModel.SetViewport(new ViewportSize(800, 600));
        Load(viewModel, "G0 X-5 Y0", "G1 X10 Y10");

        // Tilt off the pole first: at a straight top view the camera position does not depend
        // on the yaw, so an orbit in yaw alone would leave it where it was.
        viewModel.Camera.Orbit(0d, -60d);
        viewModel.Camera.Zoom(2d);
        var position = viewModel.Camera.Position;

        viewModel.RestoreViewCommand.Execute(null);

        viewModel.CanRestoreView.Should().BeFalse();
        viewModel.Camera.Position.Should().Be(position);
    }

    [Fact]
    public void SaveAndRestoreView_RoundTripsTheCameraThroughTheSettings()
    {
        // The camera fields in IGCodeViewerConfig were never written or read.
        var viewModel = CreateViewModel();
        viewModel.SetViewport(new ViewportSize(800, 600));
        Load(viewModel, "G0 X0 Y0", "G1 X40 Y20");
        viewModel.SetViewModeCommand.Execute(ViewerCamera.ModeYZ);
        viewModel.Camera.Zoom(3d);

        viewModel.SaveViewCommand.Execute(null);
        var saved = viewModel.Camera.Position;

        viewModel.Camera.Orbit(120d, -60d);
        viewModel.Camera.Zoom(-5d);
        viewModel.Camera.Position.Should().NotBe(saved);

        viewModel.RestoreViewCommand.Execute(null);

        viewModel.Camera.Position.X.Should().BeApproximately(saved.X, 1e-3f);
        viewModel.Camera.Position.Y.Should().BeApproximately(saved.Y, 1e-3f);
        viewModel.Camera.Position.Z.Should().BeApproximately(saved.Z, 1e-3f);
        viewModel.Camera.ViewMode.Should().Be(ViewerCamera.ModeYZ);
        viewModel.Camera.IsPlaneLocked.Should().BeTrue();
    }

    [Fact]
    public void Camera_SavesTheLegacyConfigFields()
    {
        var viewModel = CreateViewModel();
        Load(viewModel, "G1 X10");

        viewModel.SaveViewCommand.Execute(null);

        var config = _provider.GetRequiredService<IGCodeViewerConfig>();
        config.CameraPosX.Should().BeApproximately(viewModel.Camera.Position.X, 1e-4);
        config.CameraPosY.Should().BeApproximately(viewModel.Camera.Position.Y, 1e-4);
        config.CameraPosZ.Should().BeApproximately(viewModel.Camera.Position.Z, 1e-4);
        config.CameraLookDirZ.Should().BeApproximately(viewModel.Camera.LookDirection.Z, 1e-4);
        config.CameraUpDirY.Should().BeApproximately(viewModel.Camera.UpDirection.Y, 1e-4);
    }

    [Fact]
    public async Task LoadFromFile_ThroughTheJobRunner_ProducesTheToolpath()
    {
        // The path the app takes: the job runner loads a file, the viewer hears about it and
        // builds the toolpath off the UI thread. Covers the whole chain, not just the VM.
        string path = Path.Combine(AppContext.BaseDirectory, "test_gcode.nc");
        File.Exists(path).Should().BeTrue("the debug fixture is copied next to the test assembly");

        var viewModel = CreateViewModel();
        IJobRunner jobRunner = _provider.GetRequiredService<IJobRunner>();

        await jobRunner.LoadFileAsync(path);

        WaitFor(() => viewModel.HasToolpath);

        viewModel.RapidCount.Should().BeGreaterThan(10);
        viewModel.CutCount.Should().BeGreaterThan(50);
        ((double)viewModel.Bounds.Min[0]).Should().BeApproximately(-5d, 1e-3);
        ((double)viewModel.Bounds.Max[0]).Should().BeApproximately(55d, 1e-3);
        ((double)viewModel.Bounds.Min[2]).Should().BeApproximately(-3d, 1e-3);
        ((double)viewModel.Bounds.Max[2]).Should().BeApproximately(10d, 1e-3);
    }

    [Fact]
    public void Render_OnTheDebugFixture_ProducesACompleteToolpath()
    {
        // The program the app auto-loads while debugging: facing, a pocket with corner radii,
        // a drill grid, a spiral and an S-curve. Rendering it touches every path this change
        // touched, so it is checked as a whole rather than line by line.
        string path = Path.Combine(AppContext.BaseDirectory, "test_gcode.nc");
        File.Exists(path).Should().BeTrue("the debug fixture is copied next to the test assembly");

        var viewModel = CreateViewModel();
        viewModel.RenderCommand.Execute(File.ReadAllLines(path));

        viewModel.HasToolpath.Should().BeTrue();
        viewModel.RapidCount.Should().BeGreaterThan(10);
        viewModel.CutCount.Should().BeGreaterThan(50);
        ((double)viewModel.Bounds.Min[0]).Should().BeApproximately(-5d, 1e-3);
        ((double)viewModel.Bounds.Max[0]).Should().BeApproximately(55d, 1e-3);
        ((double)viewModel.Bounds.Min[2]).Should().BeApproximately(-3d, 1e-3);
        ((double)viewModel.Bounds.Max[2]).Should().BeApproximately(10d, 1e-3);
    }

    /// <summary>Wait for a background load to finish (the viewer builds off the UI thread).</summary>
    private static void WaitFor(Func<bool> condition, int timeoutMs = 5000)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        while (!condition() && stopwatch.ElapsedMilliseconds < timeoutMs)
            System.Threading.Thread.Sleep(10);

        condition().Should().BeTrue("the toolpath must be built within {0}ms", timeoutMs);
    }

    [Fact]
    public void Render_PlacesTheProgramWhereTheMachineWillCutIt()
    {
        // The offsets the controller reports shift the whole toolpath: this is what makes the
        // viewer agree with the machine instead of drawing everything around the origin.
        WorkOffsetSource offsets = _provider.GetRequiredService<WorkOffsetSource>();
        offsets.SetOffset(1, new Point3D(100d, 50d, -10d));   // G54

        var viewModel = CreateViewModel();
        Load(viewModel, "G0 X0 Y0 Z0", "G1 X10 Y0 Z0");

        ((double)viewModel.Bounds.Max[0]).Should().BeApproximately(110d, 1e-3);
        ((double)viewModel.Bounds.Max[1]).Should().BeApproximately(50d, 1e-3);
        ((double)viewModel.Bounds.Min[2]).Should().BeApproximately(-10d, 1e-3);
    }

    [Fact]
    public void MachineEnvelope_IsUnknownUntilTheControllerReportsTravel()
    {
        var viewModel = CreateViewModel();

        viewModel.HasMachineEnvelope.Should().BeFalse();
        viewModel.MachineEnvelope.Should().BeNull();
    }

    [Fact]
    public void MachineEnvelope_IsTheReachableBoxUnderGrblsOrigin()
    {
        // Grbl homes to the front-left corner on top of the travel: X/Y reach forward, Z reaches
        // down, so the box runs from (0, 0, -travelZ) to (travelX, travelY, 0).
        IMachineState machine = _provider.GetRequiredService<IMachineState>();
        machine.SetMaxTravel(new Point6D { X = 300d, Y = 200d, Z = 80d });

        var viewModel = CreateViewModel();

        viewModel.HasMachineEnvelope.Should().BeTrue();

        GcodeBoundingBox envelope = viewModel.MachineEnvelope!;
        ((double)envelope.Min[0]).Should().Be(0d);
        ((double)envelope.Max[0]).Should().Be(300d);
        ((double)envelope.Min[1]).Should().Be(0d);
        ((double)envelope.Max[1]).Should().Be(200d);
        ((double)envelope.Min[2]).Should().Be(-80d);
        ((double)envelope.Max[2]).Should().Be(0d);
    }

    [Fact]
    public void MachineEnvelope_FollowsTheTravelLimitsWhenTheyChange()
    {
        IMachineState machine = _provider.GetRequiredService<IMachineState>();
        machine.SetMaxTravel(new Point6D { X = 100d });
        var viewModel = CreateViewModel();

        ((double)viewModel.MachineEnvelope!.Max[0]).Should().Be(100d);

        machine.SetMaxTravel(new Point6D { X = 400d });

        ((double)viewModel.MachineEnvelope!.Max[0]).Should().Be(400d);
    }

    [Fact]
    public void TravelOverruns_AreEmptyUntilTheControllerReportsTravel()
    {
        var viewModel = CreateViewModel();
        Load(viewModel, "G0 X0 Y0 Z0", "G1 X10 Y0 Z0", "G1 X500 Y0 Z0");

        viewModel.TravelOverruns.Should().BeEmpty(
            "a machine nobody has asked how far it goes has no travel to leave");

        IMachineState machine = _provider.GetRequiredService<IMachineState>();
        machine.SetMaxTravel(new Point6D { X = 300d, Y = 200d, Z = 80d });

        viewModel.TravelOverruns.Should().ContainSingle(
            "the travel was reported after the program was loaded, and the walk keeps up with it");
    }

    [Fact]
    public void TravelOverruns_NameTheMoveThatLeavesTheTravel()
    {
        IMachineState machine = _provider.GetRequiredService<IMachineState>();
        machine.SetMaxTravel(new Point6D { X = 100d, Y = 100d, Z = 100d });

        var viewModel = CreateViewModel();
        Load(viewModel, "G0 X0 Y0 Z0", "G1 X10 Y0 Z0", "G1 X200 Y0 Z0");

        IReadOnlyList<TravelOverrun> overruns = viewModel.TravelOverruns;

        overruns.Should().ContainSingle("the last cut runs past the 100 mm the machine reaches on X");
        overruns[0].LineNumber.Should().Be(3u, "the program line the offending move is on");
        overruns[0].Position.X.Should().Be(10d, "the move is named where it starts");
    }

    [Fact]
    public void TravelOverruns_AreDroppedWithTheProgramTheyWereFoundIn()
    {
        IMachineState machine = _provider.GetRequiredService<IMachineState>();
        machine.SetMaxTravel(new Point6D { X = 100d, Y = 100d, Z = 100d });

        var viewModel = CreateViewModel();
        Load(viewModel, "G0 X0 Y0 Z0", "G1 X200 Y0 Z0");
        viewModel.TravelOverruns.Should().ContainSingle();

        Load(viewModel, "G0 X0 Y0 Z0", "G1 X10 Y0 Z0");

        viewModel.TravelOverruns.Should().BeEmpty("what was outside the travel was the last program's");
    }
}
