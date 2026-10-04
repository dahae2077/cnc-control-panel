/*
 * ViewerFeature.cs - part of ioSender UI library
 *
 * Feature module: the 3D toolpath viewer.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>Viewer panel: the 3D toolpath view and its display configuration.</summary>
public sealed class ViewerFeature : IFeatureModule
{
    public string Name => "Viewer";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<GCodeViewerViewModel>();
        services.AddSingleton<GCodeViewerConfigViewModel>();
    }
}
