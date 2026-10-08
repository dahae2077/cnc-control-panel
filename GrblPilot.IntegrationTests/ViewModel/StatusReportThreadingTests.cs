using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Features.Offsets;
using GrblPilot.UI.Services;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Status reports arrive on the link's receive thread, and every ViewModel that mirrors them has to
/// go through <see cref="IUiDispatcher"/> before it touches bound state. Writing to bound state from
/// the receive thread corrupts the UI — and during a job the reports arrive many times a second,
/// which is exactly when it hurts (docs/project-status.md §3.7).
/// </summary>
public class StatusReportThreadingTests
{
    private static ControllerState Report(double x = 1d) => new()
    {
        State = ControllerStatus.Run,
        MachinePosition = new Point6D { X = x, Y = 2d },
        WorkPosition = new Point6D { X = x, Y = 2d },
    };

    private static void Publish(IControllerProtocol controller, ControllerState report) =>
        controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(controller, report);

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
        IControllerProtocol controller = Substitute.For<IControllerProtocol>();
        IUiDispatcher dispatcher = DeferredDispatcher(out Func<Action?> take);
        var viewModel = new StatusViewModel(
            controller, Substitute.For<Core.Machine.IMachineState>(),
            new OverrideViewModel(controller),
            Substitute.For<Infrastructure.ICommunicationService>(), dispatcher);

        Publish(controller, Report());

        viewModel.GrblState.Should().Be(ControllerStatus.Unknown,
            "bound state must not change before the UI thread runs the update");

        Action? update = take();
        update.Should().NotBeNull("the report has to be handed to the UI thread, not applied here");

        update!();

        viewModel.GrblState.Should().Be(ControllerStatus.Run);
        viewModel.MposX.Should().Be(1d);
    }

    [Fact]
    public void AStatusReport_ReachesTheOffsetPanelThroughTheUiDispatcher()
    {
        IControllerProtocol controller = Substitute.For<IControllerProtocol>();
        IUiDispatcher dispatcher = DeferredDispatcher(out Func<Action?> take);
        var viewModel = new OffsetViewModel(controller, new WorkOffsetSource(), Substitute.For<IMachineState>(),
            dispatcher);

        Publish(controller, Report(3d));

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
        IControllerProtocol controller = Substitute.For<IControllerProtocol>();
        var viewModel = new StatusViewModel(controller, Substitute.For<Core.Machine.IMachineState>(),
            new OverrideViewModel(controller),
            Substitute.For<Infrastructure.ICommunicationService>());

        Publish(controller, Report(7d));

        viewModel.GrblState.Should().Be(ControllerStatus.Run);
        viewModel.MposX.Should().Be(7d);
    }
}
