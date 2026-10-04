/*
 * AppConfigFeature.cs - part of ioSender UI library
 *
 * Feature module: application configuration and language.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.AppConfig;

/// <summary>App settings panel: theme, language and the other application preferences.</summary>
public sealed class AppConfigFeature : IFeatureModule
{
    public string Name => "AppConfig";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<AppConfigViewModel>();
        services.AddSingleton<LanguageViewModel>();
    }
}
