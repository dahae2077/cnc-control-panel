using Avalonia.Headless.XUnit;
using GrblPilot.Avalonia.App.Controls;
using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.UI.Features.Viewer;
using GrblPilot.UI.Services;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// Pins the canvas's redraw budget. A full redraw of a large toolpath costs tens of milliseconds and
/// the tool marker ticks 20 times a second while a job runs, so the path has to be drawn with a
/// stride whenever anything is animating — otherwise the UI thread never gets a chance to answer
/// (the app looked frozen, and a jog could not be released).
/// </summary>
public class ToolpathCanvasTests
{
    private static GCodeViewerViewModel CreateViewModel(out IJobRunner jobs, out IGrblProtocol grbl)
    {
        jobs = Substitute.For<IJobRunner>();
        grbl = Substitute.For<IGrblProtocol>();

        var loader = new ViewerProgramLoader(
            () => new GCodeParser(new NGCExpr(new MachineStateView(new MachineState(), new WorkOffsetSource()))),
            new GCodeGeometryBuilder(() => new GCodeEmulator(), new WorkOffsetSource(),
                new MachineState()));

        return new GCodeViewerViewModel(loader, jobs, grbl, Substitute.For<IMachineState>(),
            new ImmediateUiDispatcher(), new GCodeViewerConfig());
    }

    [AvaloniaFact]
    public void WhileTheToolMarkerAnimates_ThePathIsDrawnWithAStride()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out IJobRunner jobs, out IGrblProtocol grbl);
        var canvas = new ToolpathCanvas { DataContext = viewModel };

        canvas.IsPathStrided.Should().BeFalse("nothing is moving");

        // Two moves: the second is long, so its animation is still running when we assert.
        viewModel.RenderCommand.Execute(["G21", "G90", "G1 X100 F600", "G1 X600 F600"]);

        var report = new GrblStateReport { MachinePosition = new Point6D { X = 100d } };
        grbl.StatusReportReceived += Raise.Event<EventHandler<GrblStateReport>>(grbl, report);

        canvas.IsPathStrided.Should().BeFalse("the marker has not moved yet");

        jobs.LineCompleted += Raise.Event<EventHandler<int>>(jobs, 3);

        canvas.IsPathStrided.Should().BeTrue(
            "the marker is animating, so the whole path must not be redrawn every tick");

        // Stop the animation the test started; it would otherwise run for the length of the move.
        viewModel.ClearCommand.Execute(null);
        canvas.IsPathStrided.Should().BeFalse("with nothing animating the complete path is drawn again");
    }
}
