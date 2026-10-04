/*
 * WorkParametersFeature.cs - part of ioSender UI library
 *
 * Feature module: work coordinate system and offsets setup.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.WorkParameters;

/// <summary>Work parameters panel: pick a coordinate system and edit its WCS offset.</summary>
public sealed class WorkParametersFeature : IFeatureModule
{
    public string Name => "WorkParameters";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<WorkParametersViewModel>();
    }
}
