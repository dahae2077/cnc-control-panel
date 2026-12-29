/*
 * IGrblHalDiscoveryService.cs - part of GrblPilot Core library
 *
 * Service contract for discovering GrblHAL controllers on the local LAN via UDP broadcast.
 * Specification: agent/specs/udp_discovery_spec.md
 */

namespace GrblPilot.Core.Communication;

/// <summary>
/// Discovers GrblHAL Ethernet controllers on the local network using UDP broadcast.
/// </summary>
public interface IGrblHalDiscoveryService
{
    /// <summary>
    /// Broadcasts <c>GRBLHAL?</c> to the limited broadcast address and local IPv4 subnet broadcast
    /// addresses, returning deduplicated controllers sorted by IP.
    /// </summary>
    Task<IReadOnlyList<DiscoveredController>> DiscoverAsync(
        TimeSpan? timeout = null,
        int port = GrblHalDiscoveryProtocol.DefaultPort,
        CancellationToken ct = default);
}
