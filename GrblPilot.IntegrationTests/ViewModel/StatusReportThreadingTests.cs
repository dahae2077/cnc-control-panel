using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Features.Offsets;
using GrblPilot.UI.Services;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Status reports arrive on the link's receive thread, and every ViewModel that mirrors them has to
/// go through <see cref="IUiDispatcher"/> before it touches bound state. Writing to bound state from
/// the receive thread corrupts the UI — and during a job the reports arrive many times a second,
/// which is exactly when it hurts (docs/project-status.md §3.7).
/// </summary>
public class StatusReportThreadingTests
{
    private static GrblStateReport Report(double x = 1d) => new()
    {
        State = GrblStates.Run,
        MachinePosition = new Point6D { X = x, Y = 2d },
        WorkPosition = new Point6D { X = x, Y = 2d },
    };

    private static void Publish(IGrblProtocol grbl, GrblStateReport report) =>
        grbl.StatusReportReceived += Raise.Event<EventHandler<GrblStateReport>>(grbl, report);

    /// <summary>A dispatcher that holds the posted update so the test can run it when it likes.</summary>
    private static IUiDispatcher DeferredDispatcher(out Func<Action?> take)
    {
        IUiDispatcher dispatcher = Substitute.For<IUiDispatcher>();
        Action? posted = null;

        dispatcher.Post(Arg.Do<Action>(update => posted = update));

        take = () => posted;
        return dispatcher;
    }

    [Fact]
    public void AStatusReport_ReachesTheDroThroughTheUiDispatcher()
    {
        IGrblProtocol grbl = Substitute.For<IGrblProtocol>();
        IUiDispatcher dispatcher = DeferredDispatcher(out Func<Action?> take);
        var viewModel = new StatusViewModel(
            grbl, Substitute.For<Core.Machine.IMachineState>(),
            new OverrideViewModel(grbl),
            Substitute.For<Infrastructure.ICommunicationService>(), dispatcher);

        Publish(grbl, Report());

        viewModel.GrblState.Should().Be(GrblStates.Unknown,
            "bound state must not change before the UI thread runs the update");

        Action? update = take();
        update.Should().NotBeNull("the report has to be handed to the UI thread, not applied here");

        update!();

        viewModel.GrblState.Should().Be(GrblStates.Run);
        viewModel.MposX.Should().Be(1d);
    }

    [Fact]
    public void AStatusReport_ReachesTheMachinePositionThroughTheUiDispatcher()
    {
        IGrblProtocol grbl = Substitute.For<IGrblProtocol>();
        IUiDispatcher dispatcher = DeferredDispatcher(out Func<Action?> take);
        var viewModel = new MachinePositionViewModel(grbl, dispatcher);

        Publish(grbl, Report(4d));

        viewModel.X.Should().Be(0d,
            "bound state must not change before the UI thread runs the update");

        Action? update = take();
        update.Should().NotBeNull("the report has to be handed to the UI thread, not applied here");

        update!();

        viewModel.X.Should().Be(4d);
        viewModel.Y.Should().Be(2d);
    }

    [Fact]
    public void AStatusReport_ReachesTheOffsetPanelThroughTheUiDispatcher()
    {
        IGrblProtocol grbl = Substitute.For<IGrblProtocol>();
        IUiDispatcher dispatcher = DeferredDispatcher(out Func<Action?> take);
        var viewModel = new OffsetViewModel(grbl, new WorkOffsetSource(), Substitute.For<IMachineState>(),
            dispatcher);

        Publish(grbl, Report(3d));

        viewModel.CurrentX.Should().Be(0d,
            "bound state must not change before the UI thread runs the update");

        Action? update = take();
        update.Should().NotBeNull("the report has to be handed to the UI thread, not applied here");

        update!();

        viewModel.CurrentX.Should().Be(3d);
    }

    /// <summary>
    /// Without a registered dispatcher (unit tests, headless services) the report is applied on the
    /// spot, so nothing has to pump a UI thread that does not exist.
    /// </summary>
    [Fact]
    public void WithoutARegisteredDispatcher_TheReportIsAppliedStraightAway()
    {
        IGrblProtocol grbl = Substitute.For<IGrblProtocol>();
        var viewModel = new StatusViewModel(grbl, Substitute.For<Core.Machine.IMachineState>(),
            new OverrideViewModel(grbl),
            Substitute.For<Infrastructure.ICommunicationService>());

        Publish(grbl, Report(7d));

        viewModel.GrblState.Should().Be(GrblStates.Run);
        viewModel.MposX.Should().Be(7d);
    }
}
