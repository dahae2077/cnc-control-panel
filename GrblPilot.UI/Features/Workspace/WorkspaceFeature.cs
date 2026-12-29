using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GrblPilot.UI.Features.Workspace;

/// <summary>
/// Registers the framework-agnostic docking workspace model, widget registry, built-in presets,
/// and layout service.
/// </summary>
public sealed class WorkspaceFeature : IFeatureModule
{
    public string Name => "Workspace";

    public void Register(IServiceCollection services)
    {
        services.TryAddSingleton<ILayoutStore, NullLayoutStore>();
        services.AddSingleton<IWidgetContributor, BuiltInWidgetContributor>();
        services.AddSingleton<IWidgetRegistry, WidgetRegistry>();
        services.AddSingleton<IWorkspaceLayoutService>(sp =>
            new WorkspaceLayoutService(
                sp.GetRequiredService<IWidgetRegistry>(),
                sp.GetRequiredService<ILayoutStore>(),
                BuiltInWorkspace.CreateBuiltInPresets()));
        services.AddSingleton<WorkspaceHostViewModel>();
    }
}
