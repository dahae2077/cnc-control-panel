using Avalonia.Headless.XUnit;
using GrblPilot.Avalonia.App.Services;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Grbl;
using GrblPilot.UI.Services;
using GrblPilot.UI.Features.ToolWindows;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// The window service must never throw for an unmapped ViewModel — a missing view
/// registration has to degrade into a logged no-op (see docs/avalonia-app-review.md F-06).
/// </summary>
public class WindowServiceTests
{
    [AvaloniaFact]
    public async Task ShowDialogAsync_MappedViewModel_WiresCloseCallback()
    {
        var service = new WindowService(Substitute.For<IDiagnosticsService>());
        var about = new AboutViewModel();

        await service.ShowDialogAsync(about);

        about.Should().BeAssignableTo<IClosableDialog>();
        about.OnClose.Should().NotBeNull("the host must wire IClosableDialog.OnClose");
        about.OnClose!.Invoke();
    }

    /// <summary>
    /// The calibration wizard is opened from the tuning menu, so its ViewModel must have a view
    /// registered — otherwise the menu entry would silently do nothing.
    /// </summary>
    [AvaloniaFact]
    public void Show_StepperCalibrationViewModel_OpensItsView()
    {
        var diagnostics = Substitute.For<IDiagnosticsService>();
        var service = new WindowService(diagnostics);

        service.Show(new StepperCalibrationViewModel(Substitute.For<IGrblProtocol>()));

        diagnostics.DidNotReceive().LogWarning(Arg.Any<string>());
    }

    [AvaloniaFact]
    public async Task ShowDialogAsync_UnmappedViewModel_IsLogged_And_DoesNotThrow()
    {
        var diagnostics = Substitute.For<IDiagnosticsService>();
        var service = new WindowService(diagnostics);

        var result = service.ShowDialogAsync(new UnmappedViewModel());

        await result;
        diagnostics.Received(1).LogWarning(Arg.Is<string>(m => m.Contains("no view is registered")));
    }

    [AvaloniaFact]
    public void Show_UnmappedViewModel_IsLogged_And_DoesNotThrow()
    {
        var diagnostics = Substitute.For<IDiagnosticsService>();
        var service = new WindowService(diagnostics);

        service.Show(new UnmappedViewModel());

        diagnostics.Received(1).LogWarning(Arg.Any<string>());
    }

    /// <summary>Stands in for a dialog ViewModel that has no view yet.</summary>
    private sealed class UnmappedViewModel;
}
