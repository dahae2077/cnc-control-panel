/*
 * DiscoveredController.cs - part of GrblPilot Core library
 *
 * Represents a GrblHAL controller discovered over UDP broadcast.
 * Specification: agent/specs/udp_discovery_spec.md
 */

using System.Net;

namespace GrblPilot.Core.Communication;

/// <summary>
/// Network controller discovered via the GrblHAL UDP broadcast protocol
/// (<c>agent/specs/udp_discovery_spec.md</c>).
/// </summary>
public sealed record DiscoveredController(
    string Type,
    string Ip,
    string Mask,
    string Gateway,
    string Mac,
    string Host,
    bool IsDhcp,
    int TelnetPort,
    int HttpPort,
    int WebSocketPort,
    int FtpPort)
{
    /// <summary>
    /// Deduplication key per spec section 5.3: lowercase <see cref="Mac"/> when non-empty,
    /// otherwise <see cref="Ip"/>.
    /// </summary>
    public string UniqueKey =>
        !string.IsNullOrWhiteSpace(Mac) ? Mac.Trim().ToLowerInvariant() : Ip.Trim();

    /// <summary>
    /// True when the supported network transport (Raw TCP) is active on the controller.
    /// </summary>
    public bool HasConnectablePort => TelnetPort > 0;

    /// <summary>
    /// Selects the preferred connection endpoint: Raw TCP when <see cref="TelnetPort"/> &gt; 0.
    /// </summary>
    public bool TryGetPreferredEndpoint(out StreamType streamType, out string connectionString, out int port)
    {
        if (TelnetPort > 0)
        {
            streamType = StreamType.Tcp;
            connectionString = $"{Ip}:{TelnetPort}";
            port = TelnetPort;
            return true;
        }

        streamType = default;
        connectionString = string.Empty;
        port = 0;
        return false;
    }

    /// <summary>
    /// Human-readable label for display in connection lists.
    /// </summary>
    public string DisplayName
    {
        get
        {
            string label = string.IsNullOrWhiteSpace(Host) ? Ip : $"{Host} ({Ip})";
            if (TryGetPreferredEndpoint(out StreamType type, out _, out int port))
                return $"{label} - {type}:{port}";
            return label;
        }
    }

    /// <summary>
    /// Parses the controller IPv4 address as a comparable numeric tuple for sorting.
    /// </summary>
    internal (bool IsIpv4, uint Address, string Raw) SortKey()
    {
        if (IPAddress.TryParse(Ip, out IPAddress? addr) &&
            addr.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
        {
            byte[] bytes = addr.GetAddressBytes();
            uint value = ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
            return (true, value, Ip);
        }

        return (false, uint.MaxValue, Ip);
    }
}
