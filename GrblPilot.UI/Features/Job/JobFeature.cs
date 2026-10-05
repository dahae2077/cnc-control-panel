/*
 * JobFeature.cs - part of ioSender UI library
 *
 * Feature module: program listing, execution and job parameters.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Job;

/// <summary>Job execution: the program listing, the runner controls and job parameters.</summary>
public sealed class JobFeature : IFeatureModule
{
    public string Name => "Job";

    public void Register(IServiceCollection services)
    {
        services.AddTransient<JobViewModel>();
        services.AddTransient<GCodeListViewModel>();
        services.AddTransient<JobParametersViewModel>();

        // The manual tool change dialog (WindowService maps it to its view). Transient like the view
        // model that raises it: the shell resolves one job view model, so there is one prompt.
        services.AddTransient<ToolChangePromptViewModel>();
    }
}
