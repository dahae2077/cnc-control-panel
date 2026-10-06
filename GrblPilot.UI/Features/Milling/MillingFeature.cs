/*
 * MillingFeature.cs - part of ioSender UI library
 *
 * Feature module: the milling wizard.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The milling wizard — a small CAM behind its own rail tab: face an area, clear a pocket, bore a hole.
/// </summary>
/// <remarks>
/// The wizard owns no service of its own: the generator it builds programs with is Core's
/// (<c>IMillingProgramGenerator</c>), and the program it produces is handed to Core's job runner. That
/// is what keeps the feature compilable and testable on its own — no other feature is in the path.
/// </remarks>
public sealed class MillingFeature : IFeatureModule
{
    public string Name => "Milling";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<MillingViewModel>();
    }
}
