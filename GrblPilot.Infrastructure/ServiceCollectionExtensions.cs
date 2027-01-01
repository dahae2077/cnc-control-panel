/*
 * ServiceCollectionExtensions.cs - part of ioSender Infrastructure library
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2018-2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Macros;
using GrblPilot.Core.Updates;
using GrblPilot.Infrastructure.Macros;
using GrblPilot.Infrastructure.Updates;

namespace GrblPilot.Infrastructure;

/// <summary>DI registration extension methods for the Infrastructure layer.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the stream factory, the transport connectors and <see cref="ICommunicationService"/>.
    /// </summary>
    /// <remarks>
    /// A new transport is one more <see cref="IStreamConnector"/> here; <see cref="CommunicationService"/>
    /// picks it up by <see cref="StreamType"/> without being edited.
    /// </remarks>
    public static IServiceCollection AddGrblPilotInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<IStreamFactory, StreamFactory>();

        services.AddSingleton<IStreamConnector>(provider => new SerialStreamConnector(
            provider.GetRequiredService<IStreamFactory>()));
        services.AddSingleton<IStreamConnector>(provider => new TelnetStreamConnector(
            provider.GetRequiredService<IStreamFactory>(), StreamType.Telnet, 23));
        services.AddSingleton<IStreamConnector>(provider => new TelnetStreamConnector(
            provider.GetRequiredService<IStreamFactory>(), StreamType.Tcp, 8887));
        services.AddSingleton<IStreamConnector>(provider => new WebSocketStreamConnector(
            provider.GetRequiredService<IStreamFactory>()));

        services.AddSingleton<ICommunicationService, CommunicationService>();
        services.AddSingleton<ISerialPortService, SerialPortService>();
        services.AddSingleton<IGrblHalDiscoveryService>(provider =>
            new GrblHalDiscoveryService(provider.GetService<ILogger<GrblHalDiscoveryService>>()));

        // The operator's macros live in their own file, written where the app keeps its settings. The
        // UI layer's default keeps them in memory, so a headless composition still has a working
        // panel; this is the registration that makes them outlive the session.
        services.AddSingleton<IMacroStore, JsonMacroStore>();

        // Portable GitHub updater with mandatory local backup (keeps 1 previous version by default).
        services.AddSingleton<IUpdateVersionProvider, AssemblyUpdateVersionProvider>();
        services.AddSingleton<IUpdateBackupStore>(_ => new UpdateBackupStore());
        services.AddSingleton(_ => new UpdaterOptions());
        services.AddSingleton<IUpdateService>(provider => new GitHubUpdateService(
            provider.GetRequiredService<UpdaterOptions>(),
            provider.GetRequiredService<IUpdateBackupStore>(),
            provider.GetRequiredService<IUpdateGuard>(),
            provider.GetRequiredService<IUpdateVersionProvider>()));

        // Fail-safe STM32H743 firmware OTA updater (dual NVS backup, TRIAL_BOOT gate, rollback).
        services.AddSingleton(_ => new FirmwareUpdaterOptions());
        services.AddSingleton<IFirmwareNvsBackupStore>(_ => new FirmwareNvsBackupStore());
        services.AddSingleton<IFirmwareOtaTransport, StreamOtaFirmwareTransport>();
        services.AddSingleton<FirmwareUpdateGuard>();
        services.AddSingleton<IFirmwareUpdateService>(provider => new GitHubFirmwareUpdateService(
            provider.GetRequiredService<FirmwareUpdaterOptions>(),
            provider.GetRequiredService<IFirmwareNvsBackupStore>(),
            provider.GetRequiredService<IFirmwareOtaTransport>(),
            provider.GetRequiredService<FirmwareUpdateGuard>(),
            provider.GetRequiredService<IUpdateVersionProvider>()));

        return services;
    }
}
