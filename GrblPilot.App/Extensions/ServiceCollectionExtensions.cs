/*
 * ServiceCollectionExtensions.cs - part of ioSender App (WPF)
 *
 * The one and only composition root for the WPF host.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Extensions;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Extensions;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Features.Workspace;
using GrblPilot.UI.Services;
using GrblPilot.App.Controls.Docking;
using GrblPilot.App.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.App.Extensions;

/// <summary>
/// The one and only composition root for the WPF host.
/// <para>
/// The production application (<see cref="App"/>) and the in-process UI tests both call this
/// method, so the container they exercise is identical.
/// </para>
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Core, Infrastructure and UI layers plus every WPF-specific service and view.
    /// </summary>
    public static IServiceCollection AddGrblPilotApp(this IServiceCollection services) =>
        services
            .AddGrblPilotCore()
            .AddGrblPilotInfrastructure()
            .AddGrblPilotUI()
            .AddGrblPilotHost();

    /// <summary>
    /// Registers everything WPF-specific — the app-layer service implementations and the shell
    /// view — but <b>no feature</b>.
    /// <para>
    /// Paired with the feature-list overload of <c>AddGrblPilotUI</c>, this is what lets a test
    /// stand a single feature up on the real host instead of only the whole application.
    /// </para>
    /// </summary>
    public static IServiceCollection AddGrblPilotHost(this IServiceCollection services)
    {
        // The recommendation's speed table: the shipped rows with the settings file's own overrides
        // (Milling:Feeds). Registered here, in the head that owns appsettings, so the feature module's
        // shipped table stays the default for a host without a settings file.
        services.AddSingleton<Core.Milling.IMillingLibrary>(provider =>
            new Core.Milling.MillingLibrary(
                provider.GetService<Microsoft.Extensions.Configuration.IConfiguration>() is { } configuration
                    ? MillingFeeds.Read(configuration)
                    : Core.Milling.MillingLibrary.Shipped));

        // App-layer implementations of the shared contracts.
        services.AddSingleton(provider =>
        {
            var options = new Core.Updates.UpdaterOptions();
            var configuration = provider.GetService<Microsoft.Extensions.Configuration.IConfiguration>();
            if (configuration is not null)
                Microsoft.Extensions.Configuration.ConfigurationBinder.Bind(configuration.GetSection("Updates"), options);
            return options;
        });
        services.AddSingleton(provider =>
        {
            var options = new Core.Updates.FirmwareUpdaterOptions();
            var configuration = provider.GetService<Microsoft.Extensions.Configuration.IConfiguration>();
            if (configuration is not null)
                Microsoft.Extensions.Configuration.ConfigurationBinder.Bind(configuration.GetSection("FirmwareUpdates"), options);
            return options;
        });
        services.AddSingleton<IAppConfigService, AppConfigService>();
        services.AddSingleton<ILastConnectionStore, PortableLastConnectionStore>();
        services.AddSingleton<IFirmwareSimulatorRunner, BundledFirmwareSimulatorRunner>();
        services.AddSingleton<ILayoutStore, PortableLayoutStore>();
        services.AddSingleton<IWidgetViewFactory, MainWidgetViewFactory>();
        services.AddSingleton<IMessageBoxService, MessageBoxService>();
        services.AddSingleton<IThemeService, WpfThemeService>();
        services.AddSingleton<IUrlService, UrlService>();
        services.AddSingleton<IUiDispatcher, WpfUiDispatcher>();
        services.AddSingleton<ILocalizationService, LocalizationService>();

        // Dialogs: maps a ViewModel to its View and hosts it in a window (About, error reference,
        // connection settings, language, stepper calibration).
        services.AddSingleton<IWindowService, WindowService>();

        // File dialogs: the platform's own open/save dialogs, for a ViewModel that keeps its own file
        // format (the lathe console's Korean script). The UI layer's TryAdd default answers "nothing
        // chosen"; this is the head that really asks the operator.
        services.AddSingleton<IFileDialogService, FileDialogService>();

        // The clipboard: the viewer's measurements can be copied out of the pane, and the desktop's
        // clipboard belongs to this head.
        services.AddSingleton<IClipboardService, ClipboardService>();

        // The shell view. WindowService (dialogs) arrives with the dialog views; until then
        // AddGrblPilotUI's NullWindowService fallback keeps dialog commands harmless.
        services.AddSingleton<Shell.MainWindow>();

        // Background work: keeps the DRO / signals / buffer readouts live while a controller is
        // connected (it polls nothing when there is no open stream).
        services.AddSingleton(provider =>
        {
            var options = new ConnectionHealthOptions();
            var configuration = provider.GetService<Microsoft.Extensions.Configuration.IConfiguration>();
            if (configuration is not null)
                Microsoft.Extensions.Configuration.ConfigurationBinder.Bind(configuration.GetSection("ConnectionHealth"), options);
            return options;
        });
        services.AddSingleton<Core.Communication.ISleepPreventionService, WindowsSleepPreventionService>();
        services.AddSingleton<Core.Communication.INicPowerManagementService, WindowsNicPowerManagementService>();
        services.AddSingleton<ConnectionHealthService>();
        services.AddSingleton<Core.Communication.IConnectionHealthMonitor>(provider =>
            provider.GetRequiredService<ConnectionHealthService>());

        services.AddHostedService<StatusPollingService>();
        services.AddHostedService(provider => provider.GetRequiredService<ConnectionHealthService>());

        // Start-up work: builds the machine model mirror so it follows the controller from the first
        // status report on (it subscribes in its constructor).
        services.AddHostedService<MachineModelService>();

        return services;
    }
}
