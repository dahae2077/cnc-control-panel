/*
 * LatheFeature.cs - part of ioSender UI library
 *
 * Feature module: the lathe wizard.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// The lathe wizard — a small CAM behind its own rail tab: face an end, turn an outside diameter (or
/// a taper), leave a shoulder, cut a groove or part off, open a bore, and cut a thread.
/// </summary>
/// <remarks>
/// The wizard owns no service of its own: the generator it builds programs with is Core's
/// (<c>ILatheProgramGenerator</c>), and the program it produces is handed to Core's job runner. That
/// is what keeps the feature compilable and testable on its own — no other feature is in the path.
/// </remarks>
public sealed class LatheFeature : IFeatureModule
{
    public string Name => "Lathe";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<LatheViewModel>();
    }
}
