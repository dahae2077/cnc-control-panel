/*
 * JogFeature.cs - part of ioSender UI library
 *
 * Feature module: manual axis jogging.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Jog;

/// <summary>Jog panel: step / continuous manual axis motion.</summary>
public sealed class JogFeature : IFeatureModule
{
    public string Name => "Jog";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<JogViewModel>();
    }
}
