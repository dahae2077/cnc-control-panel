/*
 * LatheFeature.cs - part of ioSender UI library
 *
 * Feature module: the lathe wizard.
 *
 * v0.02 / 2026-10-17 / Io Engineering (Terje Io)
 */

using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// The lathe console — a small CAM behind buttons: move the tool, face an end, turn an outside
/// diameter (or a taper), leave a shoulder, cut a groove or part off, open a bore, cut a thread, and
/// stack those steps into a sequence that saves as Korean text.
/// </summary>
/// <remarks>
/// The feature owns no CAM of its own: the transpiler it turns its steps into a program with is Core's
/// (<c>ILatheTranspiler</c>), built on the same generator the wizard uses, and the program it produces
/// is handed to Core's job runner. The feature's own ViewModels are the console's parts — the numbers,
/// the palette, the machine view, the script and the run presses — and the console itself, which holds
/// them together; the file dialogs they save and open through are the head's
/// (<c>IFileDialogService</c>).
/// </remarks>
public sealed class LatheFeature : IFeatureModule
{
    public string Name => "Lathe";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<LatheSequenceViewModel>();
        services.AddSingleton<LatheConversationViewModel>();
        services.AddSingleton<LatheParametersViewModel>();
        services.AddSingleton<LathePaletteViewModel>();
        services.AddSingleton<LatheMachineViewModel>();
        services.AddSingleton<LatheScriptViewModel>();
        services.AddSingleton<LatheRunViewModel>();
        services.AddSingleton<LatheViewModel>();
    }
}
