/*
 * HarnessApp.axaml.cs - part of the GrblPilot viewer harness
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using GrblPilot.Avalonia.App;
using GrblPilot.Avalonia.App.Services;
using GrblPilot.Core.Extensions;
using GrblPilot.Core.Job;
using GrblPilot.UI.Features.Viewer;
using GrblPilot.UI.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.ViewerHarness;

/// <summary>
/// The viewer harness: the production GCode viewer in a window of its own, with the job runner
/// replaced by a scripted one so a program can be streamed without a controller.
/// </summary>
public partial class HarnessApp : Application
{
    /// <inheritdoc />
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        AppThemes.Install(this);
        LocalizationService.Install(this, "ko-KR");

        ServiceProvider provider = BuildServices();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = provider.GetRequiredService<ViewerHarnessViewModel>()
            };
            desktop.Exit += (_, _) => provider.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Core services plus the harness overrides. Registering the scripted runner after
    /// <see cref="ServiceCollectionExtensions.AddGrblPilotCore"/> is what makes it win: the last
    /// registration answers a single resolve, so nothing else in the viewer has to change.
    /// </summary>
    private static ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();

        services.AddGrblPilotCore();

        // One scripted runner, shared: the viewer streams through it and the harness panel drives
        // it, so both have to see the same instance.
        services.AddSingleton<ScriptedJobRunner>();
        services.AddSingleton<IJobRunner>(provider => provider.GetRequiredService<ScriptedJobRunner>());

        services.AddSingleton<IUiDispatcher, AvaloniaUiDispatcher>();
        services.AddSingleton<GCodeViewerViewModel>();
        services.AddSingleton<ViewerHarnessViewModel>();

        return services.BuildServiceProvider();
    }
}
