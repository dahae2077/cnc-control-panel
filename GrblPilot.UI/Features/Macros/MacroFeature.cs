/*
 * MacroFeature.cs - part of ioSender UI library
 *
 * Feature module: the panel that runs stored macros, and the editor that defines them.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Macros;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GrblPilot.UI.Features.Macros;

/// <summary>Macro panel: the stored GCode macros, and the editor that writes them.</summary>
public sealed class MacroFeature : IFeatureModule
{
    public string Name => "Macro";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<MacroExecuteViewModel>();
        services.AddSingleton<MacroEditorViewModel>();

        // Where the macros are kept, when the head has not said (the panel and the editor share one
        // store). A head with a disk registers the file-backed one ahead of this — it is here so a
        // composition without one still has a working panel instead of a ViewModel that cannot be
        // built.
        services.TryAddSingleton<IMacroStore, InMemoryMacroStore>();
    }
}
