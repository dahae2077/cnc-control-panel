/*
 * MacroFeature.cs - part of ioSender UI library
 *
 * Feature module: running and editing stored macros.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Macros;

/// <summary>Macro panel: execute and edit the stored GCode macros.</summary>
public sealed class MacroFeature : IFeatureModule
{
    public string Name => "Macro";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<MacroExecuteViewModel>();
        services.AddTransient<MacroEditorViewModel>();
    }
}
