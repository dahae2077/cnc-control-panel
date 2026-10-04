/*
 * ToolsFeature.cs - part of ioSender UI library
 *
 * Feature module: the tool table.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Tools;

/// <summary>Tools panel: the tool table and its persistence.</summary>
public sealed class ToolsFeature : IFeatureModule
{
    public string Name => "Tools";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<ToolViewModel>();
    }
}
