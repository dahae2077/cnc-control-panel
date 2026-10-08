/*
 * ToolsFeature.cs - part of ioSender UI library
 *
 * Feature module: the tool table.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Viewer;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Tools;

/// <summary>Tools panel: the tool table and its persistence.</summary>
public sealed class ToolsFeature : IFeatureModule
{
    public string Name => "Tools";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<ToolViewModel>();

        // The table the viewer reads to place a program's G43 H…: the controller reports its work
        // offsets, not the lengths of the tools. Registered after Core's default, this is the one
        // the composition resolves.
        services.AddSingleton<IToolLengthSource>(provider =>
            provider.GetRequiredService<ToolViewModel>());
    }
}
