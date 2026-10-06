/*
 * ProbingFeature.cs - part of ioSender UI library
 *
 * Feature module: the probing widget.
 *
 * v0.01 / 2026-10-06 / Io Engineering (Terje Io)
 */

using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Probing;

/// <summary>Probing widget: the probe direction (and, later, the wizard that runs it).</summary>
public sealed class ProbingFeature : IFeatureModule
{
    public string Name => "Probing";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<ProbingViewModel>();
    }
}
