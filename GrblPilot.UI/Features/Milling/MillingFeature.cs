/*
 * MillingFeature.cs - part of ioSender UI library
 *
 * Feature module: the milling CAM screen.
 *
 * v0.03 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Milling;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// Milling — a small CAM behind its own rail tab: face an area, clear a pocket, bore a hole, on one page,
/// with the recommendation, the safety gate and the air run beside the numbers.
/// </summary>
/// <remarks>
/// The feature owns no CAM of its own: the generator and the preview are Core's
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
        services.AddSingleton<IMillingLibrary>(_ => new MillingLibrary(MillingLibrary.Shipped));

        // The recommendation and the words a refusal is said with: both pure, both testable without a
        // screen.
        services.AddSingleton<MillingAdvisor>();
        services.AddSingleton<IMillingNarrator, MillingNarrator>();

        // The one page: the operation being edited, the job it joins, and the air run above the stock.
        services.AddSingleton<MillingViewModel>();
    }
}
