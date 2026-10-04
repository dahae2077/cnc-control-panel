using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GrblPilot.Avalonia.App.Features.Console;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.IntegrationTests.Mocks;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.UI.Features.Console;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// The console follows its newest line — but reading back through the log has to be possible
/// without every incoming line yanking the view down again, and going back to the bottom has to
/// resume the following.
/// <para>
/// The operator's scrolling is reproduced through the scroll viewer's own offset rather than by
/// injecting mouse input; that is what the view reacts to.
/// </para>
/// </summary>
public class ConsoleAutoScrollTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly MockCommunicationStream _stream;
    private readonly ConsoleViewModel _console;

    public ConsoleAutoScrollTests()
    {
        _stream = new MockCommunicationStream();

        _services = new ServiceCollection()
            .AddSingleton<ICommunicationStream>(_stream)
            .AddSingleton<IGrblProtocol, GrblProtocol>()
            .AddSingleton<ConsoleViewModel>()
            .BuildServiceProvider();

        _console = _services.GetRequiredService<ConsoleViewModel>();
    }

    [AvaloniaFact]
    public void Console_StartsFollowingTheNewestLine()
    {
        var (_, scroll) = ShowConsole();

        WriteLines(80);

        scroll.Extent.Height.Should().BeGreaterThan(scroll.Viewport.Height, "the log has to overflow");
        AtBottom(scroll).Should().BeTrue("an opened console shows the newest line");
    }

    [AvaloniaFact]
    public void Console_StopsFollowing_WhenTheLogIsScrolledBack()
    {
        var (_, scroll) = ShowConsole();
        WriteLines(80);

        ScrollToTop(scroll);
        WriteLines(1);

        scroll.Offset.Y.Should().Be(0,
            "a line arriving must not drag the view away from what the operator is reading");
    }

    [AvaloniaFact]
    public void Console_FollowsAgain_WhenTheBottomIsReached()
    {
        var (_, scroll) = ShowConsole();
        WriteLines(80);

        ScrollToTop(scroll);
        WriteLines(1);
        scroll.Offset.Y.Should().Be(0);

        scroll.ScrollToEnd();
        Pump();
        WriteLines(1);

        AtBottom(scroll).Should().BeTrue("coming back to the bottom means following again");
    }

    [AvaloniaFact]
    public void Console_FollowsAgain_AfterBeingCleared()
    {
        var (_, scroll) = ShowConsole();
        WriteLines(80);
        ScrollToTop(scroll);
        WriteLines(1);

        _console.ClearCommand.Execute(null);
        Pump();
        WriteLines(60);

        AtBottom(scroll).Should().BeTrue("a cleared log is a fresh start and follows its own tail");
    }

    // -- Helpers ----------------------------------------

    private (ConsoleView View, ScrollViewer Scroll) ShowConsole()
    {
        var view = new ConsoleView { DataContext = _console };
        var host = new Window { Content = view, Width = 400, Height = 160 };
        host.Show();
        Pump();

        return (view, view.GetVisualDescendants().OfType<ScrollViewer>().First());
    }

    private void WriteLines(int count)
    {
        for (int i = 0; i < count; i++)
            _stream.SimulateResponse($"ok {i}");

        Pump();
    }

    /// <summary>A scroll the view has to read as "the operator moved the view".</summary>
    private static void ScrollToTop(ScrollViewer scroll)
    {
        scroll.Offset = new Vector(0, 0);
        Pump();
    }

    private static bool AtBottom(ScrollViewer scroll) =>
        scroll.Offset.Y >= scroll.Extent.Height - scroll.Viewport.Height - 1;

    /// <summary>Runs the layout pass and the posted scroll (the view scrolls on the dispatcher).</summary>
    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    public void Dispose() => _services.Dispose();
}
