/*
 * ConnectionFeature.cs - part of ioSender UI library
 *
 * Feature module: choosing and opening a link to the controller.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Connection;

/// <summary>Connection panel: serial / telnet / websocket link to the controller.</summary>
public sealed class ConnectionFeature : IFeatureModule
{
    public string Name => "Connection";

    public void Register(IServiceCollection services)
    {
        services.AddSingleton<ConnectionViewModel>();
    }
}
