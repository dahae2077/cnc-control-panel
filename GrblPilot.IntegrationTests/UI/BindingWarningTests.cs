using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Headless.XUnit;
using Avalonia.Logging;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using GrblPilot.Avalonia.App.Extensions;
using GrblPilot.Avalonia.App.Views;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.IntegrationTests.Mocks;
using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// Pins "no runtime binding warnings" with a test instead of a one-off manual probe
/// (docs/avalonia-app-review.md, finding C-1). Compiled bindings catch typos in a view's
/// own paths, but bindings inside <c>DataTemplate</c>s resolve against the item type at
/// runtime only.
/// </summary>
public class BindingWarningTests : IDisposable
{
    private readonly IHost _host;

    public BindingWarningTests()
    {
        // Same composition root as production, so every view gets its real DataContext.
        _host = Host.CreateDefaultBuilder([])
            .ConfigureServices((_, services) => services.AddGrblPilotAvaloniaApp())
            .ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.None))
            .Build();

        _host.Start();
    }

    [AvaloniaFact]
    public void EveryMainTab_Renders_WithoutBindingWarnings()
    {
        var mainWindow = _host.Services.GetRequiredService<MainWindow>();
        mainWindow.DataContext = _host.Services.GetRequiredService<MainViewModel>();

        var sink = new CollectingLogSink();
        var previousSink = Logger.Sink;
        Logger.Sink = sink;
        try
        {
            mainWindow.Show();

            var tabs = mainWindow.GetLogicalDescendants()
                .OfType<TabControl>()
                .First(t => t.ItemCount == 7);

            for (int index = 0; index < tabs.ItemCount; index++)
            {
                tabs.SelectedIndex = index;
                Dispatcher.UIThread.RunJobs();
            }
        }
        finally
        {
            Logger.Sink = previousSink;
        }

        sink.BindingMessages.Should().BeEmpty(
            "every binding in the rendered tree must resolve at runtime");
    }

    /// <summary>
    /// The same, once a controller is talking and a program is loaded. A view only binds what it has
    /// something to bind to, so a broken path can sit unnoticed until the data arrives — and a
    /// command parameter that does not fit its command shows up here too (it left the viewer's
    /// 3D/XY/XZ/YZ buttons dead while their bindings looked fine at rest).
    /// </summary>
    [AvaloniaFact]
    public void EveryMainTab_Renders_WithoutBindingWarnings_WhenTheControllerTalks()
    {
        var mainWindow = _host.Services.GetRequiredService<MainWindow>();
        mainWindow.DataContext = _host.Services.GetRequiredService<MainViewModel>();

        var sink = new CollectingLogSink();
        var previousSink = Logger.Sink;
        Logger.Sink = sink;

        try
        {
            mainWindow.Show();
            Dispatcher.UIThread.RunJobs();

            var stream = new MockCommunicationStream();
            _host.Services.GetRequiredService<IGrblProtocol>().SetStream(stream);

            stream.SimulateStatusReport("<Idle|MPos:1.000,2.000,3.000|Bf:15,128|FS:0,0>");
            Dispatcher.UIThread.RunJobs();

            string path = Path.Combine(Path.GetTempPath(), $"bindings-{Guid.NewGuid():N}.nc");
            File.WriteAllLines(path, ["G21", "G0 X0 Y0", "G1 X10 F300", "M2"]);

            try
            {
                _host.Services.GetRequiredService<IJobRunner>()
                    .LoadFileAsync(path).GetAwaiter().GetResult();
                Dispatcher.UIThread.RunJobs();
            }
            finally
            {
                File.Delete(path);
            }
        }
        finally
        {
            Logger.Sink = previousSink;
        }

        sink.BindingMessages.Should().BeEmpty(
            "every binding must resolve once it has data:\n" + string.Join("\n", sink.BindingMessages));
    }

    /// <summary>
    /// Guards the guard: proves the sink really observes a broken binding, so the test
    /// above cannot pass vacuously after an Avalonia logging change.
    /// </summary>
    [AvaloniaFact]
    public void TheSink_Observes_A_BrokenBinding()
    {
        var sink = new CollectingLogSink();
        var previousSink = Logger.Sink;
        Logger.Sink = sink;
        try
        {
            var textBlock = new TextBlock();
            textBlock.Bind(TextBlock.TextProperty, new Binding("ThisPropertyDoesNotExist"));

            var window = new Window { Content = textBlock, DataContext = new object() };
            window.Show();
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            Logger.Sink = previousSink;
        }

        sink.BindingMessages.Should().NotBeEmpty(
            "the harness must be able to observe binding failures");
    }

    public void Dispose()
    {
        _host.StopAsync().GetAwaiter().GetResult();
        _host.Dispose();
    }
}
