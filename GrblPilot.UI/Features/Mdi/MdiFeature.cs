/*
 * MdiFeature.cs - part of ioSender UI library
 *
 * Feature module: manual data input line.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Mdi;

/// <summary>MDI panel: type a single GCode line and send it to the controller.</summary>
public sealed class MdiFeature : IFeatureModule
{
    public string Name => "Mdi";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<MDIViewModel>();
    }
}
