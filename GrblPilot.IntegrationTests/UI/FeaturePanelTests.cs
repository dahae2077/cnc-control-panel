using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using GrblPilot.Avalonia.App.Extensions;
using GrblPilot.Avalonia.App.Features.MachineStatus;
using GrblPilot.Avalonia.App.Shell;
using Microsoft.Extensions.Hosting;

using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Shell;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// Pins the feature-panel decomposition: the coolant, spindle and feed panels are their own views
/// wired to the machine-status feature, not markup inlined into the Grbl tab
/// (docs/feature-modules-redesign.md §2.4).
/// </summary>
public class FeaturePanelTests : IDisposable
{
    private readonly IHost _host;

    public FeaturePanelTests()
    {
        // Same composition root as production, so the panels get their real DataContext.
        _host = Host.CreateDefaultBuilder([])
            .ConfigureServices((_, services) => services.AddGrblPilotAvaloniaApp())
            .Build();
    }

    [AvaloniaFact]
    public void TheStatusPanels_AreTheirOwnViews_SharingTheMachineStatusFeature()
    {
        (Window window, MainViewModel main) = ShowMainWindow();
        StatusViewModel status = main.Status;

        Panel<CoolantPanelView>(window).DataContext
            .Should().BeSameAs(status, "the coolant panel binds the machine-status feature");
        Panel<SpindlePanelView>(window).DataContext
            .Should().BeSameAs(status, "the spindle panel binds the machine-status feature");
        Panel<FeedOverrideView>(window).DataContext
            .Should().BeSameAs(status, "the feed panel binds the machine-status feature");
    }

    [AvaloniaFact]
    public void TheStatusPanels_KeepTheirCommandsWiredToTheFeature()
    {
        (Window window, MainViewModel main) = ShowMainWindow();
        StatusViewModel status = main.Status;

        ToggleButton flood = Panel<CoolantPanelView>(window)
            .GetLogicalDescendants().OfType<ToggleButton>()
            .First(toggle => ReferenceEquals(toggle.Command, status.CoolantFloodToggleCommand));
        flood.IsChecked.Should().Be(status.IsFlood, "the flood toggle reflects and drives the feature");

        Panel<SpindlePanelView>(window)
            .GetLogicalDescendants().OfType<Button>()
            .Any(button => ReferenceEquals(button.Command, status.SpindleCWCommand))
            .Should().BeTrue("the spindle panel's CW button calls the machine-status feature");

        Panel<FeedOverrideView>(window)
            .GetLogicalDescendants().OfType<Button>()
            .Any(button => ReferenceEquals(button.Command, status.FeedOverrideResetCommand))
            .Should().BeTrue("the feed override reset calls the machine-status feature");
    }

    /// <summary>
    /// The one view of <typeparamref name="T"/> on the window. <c>Distinct</c> because Avalonia walks
    /// the selected tab's content through both the <c>TabItem</c> and the tab strip's content host,
    /// so the same instance is reachable by two paths — a real second instance still fails here.
    /// </summary>
    private static T Panel<T>(Window window) where T : Control =>
        window.GetLogicalDescendants().OfType<T>().Distinct().Single();

    private (Window Window, MainViewModel Main) ShowMainWindow()
    {
        var window = _host.Services.GetRequiredService<MainWindow>();
        var main = _host.Services.GetRequiredService<MainViewModel>();
        window.DataContext = main;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, main);
    }

    public void Dispose() => _host.Dispose();
}
