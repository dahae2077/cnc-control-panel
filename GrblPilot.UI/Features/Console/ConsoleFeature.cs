/*
 * ConsoleFeature.cs - part of ioSender UI library
 *
 * Feature module: the command / response console.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Console;

/// <summary>Console panel: the log of commands sent and responses received.</summary>
public sealed class ConsoleFeature : IFeatureModule
{
    public string Name => "Console";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<ConsoleViewModel>();
    }
}
