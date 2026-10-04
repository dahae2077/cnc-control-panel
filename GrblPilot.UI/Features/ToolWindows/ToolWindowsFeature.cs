/*
 * ToolWindowsFeature.cs - part of ioSender UI library
 *
 * Feature module: the auxiliary windows opened from the menu.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.ToolWindows;

/// <summary>
/// The auxiliary-window dialogs: about, the Grbl error/alarm reference, and the tuning /
/// diagnostics dialogs.
/// <para>
/// The menu that opens them is the shell's (<c>GrblPilot.UI.Shell.ToolWindowsViewModel</c>), because
/// it also opens dialogs owned by other features — that is what keeps this feature free of any
/// other feature's ViewModel.
/// </para>
/// </summary>
public sealed class ToolWindowsFeature : IFeatureModule
{
    public string Name => "ToolWindows";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<AboutViewModel>();
        services.AddSingleton<ErrorsAndAlarmsViewModel>();
        services.AddSingleton<PIDLogViewModel>();
        services.AddSingleton<StepperCalibrationViewModel>();
        services.AddSingleton<TrinamicViewModel>();
        services.AddTransient<PortDialogViewModel>();
    }
}
