/*
 * ServiceCollectionExtensions.cs - part of ioSender App (Avalonia)
 *
 * Single registration path for the Avalonia application host.
 *
 * v0.01 / 2026-10-02 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using GrblPilot.Avalonia.App.Services;
using GrblPilot.Avalonia.App.Shell;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Extensions;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Extensions;
using GrblPilot.UI.Services;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Macros;

namespace GrblPilot.Avalonia.App.Extensions;

/// <summary>
/// The one and only composition root for the Avalonia host.
/// <para>
/// The production application (<c>App</c>) and the headless end-to-end tests both call
/// this method, so the container they exercise is identical. Registering services in
/// more than one place previously let the tests run against a container that differed
/// from production (for example without <see cref="IWindowService"/>).
/// </para>
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Core, Infrastructure and UI layers plus every Avalonia-specific
    /// service and view.
    /// </summary>
    public static IServiceCollection AddGrblPilotAvaloniaApp(this IServiceCollection services)
        => services
            .AddGrblPilotCore()
            .AddGrblPilotInfrastructure()
            .AddGrblPilotUI()
            .AddGrblPilotAvaloniaHost();

    /// <summary>
    /// Registers everything Avalonia-specific — the app-layer services, the shell view and the
    /// background services — but <b>no feature</b>.
    /// <para>
    /// Paired with the feature-list overload of <c>AddGrblPilotUI</c>, this is what lets a test
    /// stand a single feature up on the real host instead of only the whole application.
    /// </para>
    /// </summary>
    public static IServiceCollection AddGrblPilotAvaloniaHost(this IServiceCollection services)
    {
        // App-layer services (Avalonia implementations of the shared contracts).
        services.AddSingleton<IAppConfigService, AppConfigService>();
        services.AddSingleton<IMessageBoxService, MessageBoxService>();
        services.AddSingleton<IMacroEditorService, global::GrblPilot.Avalonia.App.Services.MacroEditorService>();
        services.AddSingleton<IWindowService, WindowService>();
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<IUrlService, UrlService>();
        services.AddSingleton<IUiDispatcher, AvaloniaUiDispatcher>();
        services.AddSingleton<ILocalizationService, LocalizationService>();

        // Views hosted directly by the shell.
        services.AddSingleton<MainWindow>();

        // Background work: keeps the DRO / signals / buffer readouts live (docs §14).
        services.AddHostedService<StatusPollingService>();

        // Start-up work: builds the machine model mirror so it follows the controller from the
        // first status report on (it subscribes in its constructor).
        services.AddHostedService<MachineModelService>();

        return services;
    }
}
