/*
 * ToolWindowsFeature.cs - part of ioSender UI library
 *
 * Feature module: the auxiliary windows opened from the menu.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.ToolWindows;

/// <summary>Auxiliary windows: about, errors, language, and the tuning / diagnostics dialogs.</summary>
public sealed class ToolWindowsFeature : IFeatureModule
{
    public string Name => "ToolWindows";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<ToolWindowsViewModel>();
        services.AddSingleton<AboutViewModel>();
        services.AddSingleton<ErrorsAndAlarmsViewModel>();
        services.AddSingleton<PIDLogViewModel>();
        services.AddSingleton<StepperCalibrationViewModel>();
        services.AddSingleton<TrinamicViewModel>();
        services.AddTransient<PortDialogViewModel>();
    }
}
