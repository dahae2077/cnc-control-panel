/*
 * WizardFeature.cs - part of ioSender UI library
 *
 * Feature module: machine-specific wizards (lathe, drag knife, camera).
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Wizards;

/// <summary>Wizard dialogs: lathe wizards, the drag knife setup and the camera panel.</summary>
public sealed class WizardFeature : IFeatureModule
{
    public string Name => "Wizards";

    public void Register(IServiceCollection services)
    {
        services.AddTransient<LatheWizardsViewModel>();
        services.AddTransient<DragKnifeViewModel>();
        services.AddTransient<CameraViewModel>();
    }
}
