/*
 * MillingFeature.cs - part of ioSender UI library
 *
 * Feature module: the milling wizard and the console at the machine.
 *
 * v0.02 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Milling;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The milling wizard — a small CAM behind its own rail tab: face an area, clear a pocket, bore a hole —
/// and the console that talks an operator through a setup without a line of GCode.
/// </summary>
/// <remarks>
/// The wizard owns no CAM of its own: the generator and the preview are Core's
/// (<c>IMillingProgramGenerator</c>, <c>IMillingPreviewBuilder</c>), the recommendation reads Core's
/// tables, and every program is handed to Core's job runner. That is what keeps the feature compilable
/// and testable on its own — no other feature is in the path.
/// </remarks>
public sealed class MillingFeature : IFeatureModule
{
    public string Name => "Milling";

    public void Register(IServiceCollection services)
    {
        // The tables a recommendation is worked out from — the shipped provisional rows until a settings
        // screen can replace them (Milling:Feeds).
        services.AddSingleton<IMillingLibrary, MillingLibrary>();

        // The recommendation and the words the console says: both pure, both testable without a screen.
        services.AddSingleton<MillingAdvisor>();
        services.AddSingleton<IMillingNarrator, MillingNarrator>();

        // The one-operation wizard page, and the eight-step console that builds a job.
        services.AddSingleton<MillingViewModel>();
        services.AddSingleton<MillingConsoleViewModel>();
    }
}
