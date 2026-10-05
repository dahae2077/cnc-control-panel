/*
 * MachineStatusFeature.cs - part of ioSender UI library
 *
 * Feature module: live machine readouts (DRO, signals, machine position, THC).
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.MachineStatus;

/// <summary>Machine status readouts: state, DRO, signals, machine position and the THC monitor.</summary>
public sealed class MachineStatusFeature : IFeatureModule
{
    public string Name => "MachineStatus";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<OverrideViewModel>();
        services.AddSingleton<StatusViewModel>();
        services.AddSingleton<MachinePositionViewModel>();
        services.AddSingleton<THCMonitorViewModel>();
    }
}
