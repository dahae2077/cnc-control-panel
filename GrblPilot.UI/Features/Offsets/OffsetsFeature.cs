/*
 * OffsetsFeature.cs - part of ioSender UI library
 *
 * Feature module: viewing and setting the coordinate system offsets.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Offsets;

/// <summary>Offsets panel: G54–G59 / G28 / G30 / G92 offset values.</summary>
public sealed class OffsetsFeature : IFeatureModule
{
    public string Name => "Offsets";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<OffsetViewModel>();
    }
}
