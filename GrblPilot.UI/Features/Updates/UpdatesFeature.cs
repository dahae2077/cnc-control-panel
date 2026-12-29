/*
 * UpdatesFeature.cs - part of GrblPilot UI library
 *
 * Registers the portable GitHub updater and rollback ViewModel.
 */

using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Updates;

/// <summary>DI registration module for the updates & rollback feature.</summary>
public sealed class UpdatesFeature : IFeatureModule
{
    public string Name => "Updates";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<UpdatesViewModel>();
        services.AddSingleton<FirmwareUpdatesViewModel>();
    }
}
