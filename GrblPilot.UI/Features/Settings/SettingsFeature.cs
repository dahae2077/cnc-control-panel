/*
 * SettingsFeature.cs - part of ioSender UI library
 *
 * Feature module: the controller's Grbl settings.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Settings;

/// <summary>Grbl settings panel: read, edit and write the controller's <c>$$</c> settings.</summary>
public sealed class SettingsFeature : IFeatureModule
{
    public string Name => "Settings";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<StepperCalibrationViewModel>();
        services.AddSingleton<SettingsViewModel>();
    }
}
