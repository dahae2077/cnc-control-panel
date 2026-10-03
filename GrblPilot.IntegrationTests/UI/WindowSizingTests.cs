using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using GrblPilot.Avalonia.App.Controls;
using GrblPilot.Avalonia.App.Extensions;
using GrblPilot.Avalonia.App.Views;
using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// The main window asks for a Full HD desktop, which is the right default for a machine
/// controller, but it must not open larger than the screen it lands on — a window is not clipped
/// to the work area, so its right edge and its status bar would be unreachable.
/// </summary>
public class WindowSizingTests : IDisposable
{
    private readonly IHost _host;

    public WindowSizingTests()
    {
        _host = Host.CreateDefaultBuilder([])
            .ConfigureServices((_, services) => services.AddGrblPilotAvaloniaApp())
            .ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.None))
            .Build();
        _host.Start();
    }

    [AvaloniaFact]
    public void MainWindow_AsksForAFullHdDesktop()
    {
        var window = CreateWindow();

        // There is no headless screen to cap against, so the request survives as asked; the
        // capping itself is covered by the Fitting tests below.
        window.Width.Should().Be(1920);
        window.Height.Should().Be(1080);
        WindowFitting.GetFitToWorkArea(window).Should().BeTrue(
            "the request has to be capped to the screen it opens on");
    }

    [AvaloniaFact]
    public void Fitting_CapsTheWindowToASmallerWorkArea()
    {
        WindowFitting.Fitting(new Size(1920, 1080), new Size(1366, 728))
            .Should().Be(new Size(1366, 728), "a laptop screen must be able to show the whole window");
    }

    [AvaloniaFact]
    public void Fitting_CapsOnlyTheAxisThatDoesNotFit()
    {
        WindowFitting.Fitting(new Size(1920, 1080), new Size(2560, 1000))
            .Should().Be(new Size(1920, 1000));
    }

    [AvaloniaFact]
    public void Fitting_NeverEnlargesAWindow()
    {
        WindowFitting.Fitting(new Size(1920, 1080), new Size(2560, 1440))
            .Should().Be(new Size(1920, 1080), "a big screen does not make the app open bigger than asked");
    }

    private MainWindow CreateWindow()
    {
        var window = _host.Services.GetRequiredService<MainWindow>();
        window.DataContext = _host.Services.GetRequiredService<MainViewModel>();
        window.Show();
        return window;
    }

    public void Dispose()
    {
        _host.StopAsync().GetAwaiter().GetResult();
        _host.Dispose();
    }
}
