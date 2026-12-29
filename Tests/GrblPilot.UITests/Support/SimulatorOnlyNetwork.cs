/*
 * SimulatorOnlyNetwork.cs - part of GrblPilot UI tests
 *
 * Keeps a scenario on this computer: no LAN discovery, and no link to anything but loopback.
 *
 * v0.01 / 2026-12-29
 */

using System.Net;
using GrblPilot.Core.Communication;
using GrblPilot.Infrastructure;

namespace GrblPilot.UITests.Support;

/// <summary>
/// Restricts a session's transports to the in-process simulator.
/// </summary>
/// <remarks>
/// The connection dialog scans the LAN as soon as it opens and connects by itself when it finds exactly
/// one controller, so a scenario run beside a real board could end up commanding that board instead of
/// the simulator. Discovery answers "nothing found" here, and every connector refuses an endpoint that
/// is not loopback — a serial port included — unless the operator opted in to the real machine.
/// </remarks>
internal static class SimulatorOnlyNetwork
{
    public static void Apply(IServiceCollection services)
    {
        services.AddSingleton<IGrblHalDiscoveryService, NoDiscovery>();

        if (RealMachineFactAttribute.IsOptedIn)
            return;

        for (int i = 0; i < services.Count; i++)
        {
            if (services[i].ServiceType != typeof(IStreamConnector))
                continue;

            Func<IServiceProvider, object> create = services[i].ImplementationFactory
                ?? throw new InvalidOperationException(
                    "A stream connector is registered without a factory, so it cannot be held to loopback.");

            services[i] = ServiceDescriptor.Singleton<IStreamConnector>(
                provider => new LoopbackConnector((IStreamConnector)create(provider)));
        }
    }

    /// <summary>True for "127.0.0.1:port", "localhost:port" and a WebSocket URL to either.</summary>
    internal static bool IsLoopback(string endpoint)
    {
        string url = endpoint.Contains("://", StringComparison.Ordinal) ? endpoint : $"tcp://{endpoint}";

        return Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
               && (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                   || (IPAddress.TryParse(uri.Host, out IPAddress? address) && IPAddress.IsLoopback(address)));
    }

    private sealed class NoDiscovery : IGrblHalDiscoveryService
    {
        public Task<IReadOnlyList<DiscoveredController>> DiscoverAsync(
            TimeSpan? timeout = null, int port = GrblHalDiscoveryProtocol.DefaultPort,
            CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<DiscoveredController>>([]);
    }

    private sealed class LoopbackConnector(IStreamConnector inner) : IStreamConnector
    {
        public StreamType Type => inner.Type;

        public Task<StreamConnection> ConnectAsync(string connectionString,
                                                   Action<ICommunicationStream> subscribe,
                                                   CancellationToken ct) =>
            IsLoopback(connectionString)
                ? inner.ConnectAsync(connectionString, subscribe, ct)
                : throw new InvalidOperationException(
                    $"UI tests connect to the simulator only; '{connectionString}' is not loopback.");
    }
}
