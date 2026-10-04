/*
 * OutlineFeature.cs - part of ioSender UI library
 *
 * Feature module: trace the program outline.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Outline;

/// <summary>Outline panel: trace the loaded program's bounding box without cutting.</summary>
public sealed class OutlineFeature : IFeatureModule
{
    public string Name => "Outline";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<OutlineViewModel>();
    }
}
