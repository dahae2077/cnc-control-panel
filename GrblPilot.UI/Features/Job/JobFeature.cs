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

        // The job's run-time read-out: what the loaded program should take and how much of it is left. It
        // needs the estimator Core registers, so the app resolves it here instead of the job view model
        // building one — and a host that registers none gets a read-out that stays quiet.
        services.AddTransient<JobEtaViewModel>();

        // The manual tool change dialog (WindowService maps it to its view). Transient like the view
        // model that raises it: the shell resolves one job view model, so there is one prompt.
        services.AddTransient<ToolChangePromptViewModel>();
    }
}
