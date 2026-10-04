/*
 * GotoFeature.cs - part of ioSender UI library
 *
 * Feature module: go-to predefined position / coordinate system.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Goto;

/// <summary>Goto panel: move to G28 / G30 / a work coordinate system.</summary>
public sealed class GotoFeature : IFeatureModule
{
    public string Name => "Goto";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<GotoViewModel>();
    }
}
