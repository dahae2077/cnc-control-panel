/*
 * GrblHalDiscoveryProtocol.cs - part of GrblPilot Core library
 *
 * Packet encoding, parsing, deduplication and sorting for GrblHAL UDP discovery.
 * Specification: agent/specs/udp_discovery_spec.md
 */

using System.Text;
using System.Text.Json;

namespace GrblPilot.Core.Communication;

/// <summary>
/// Pure protocol helpers for the GrblHAL UDP broadcast discovery protocol
/// (<c>agent/specs/udp_discovery_spec.md</c>).
/// </summary>
public static class GrblHalDiscoveryProtocol
{
    /// <summary>Default UDP discovery port (<c>NETWORK_DISCOVERY_PORT</c>).</summary>
    public const int DefaultPort = 50000;

    /// <summary>Exact 8-byte ASCII request payload.</summary>
    public const string RequestPayload = "GRBLHAL?";

    /// <summary>Required <c>type</c> value in JSON discovery responses.</summary>
    public const string ExpectedType = "grblHAL";

    /// <summary>UTF-8 encoded bytes for <see cref="RequestPayload"/>.</summary>
    public static readonly byte[] RequestBytes = Encoding.ASCII.GetBytes(RequestPayload);

    /// <summary>
    /// Parses a UDP discovery response payload. Returns <c>null</c> if the payload is invalid JSON,
    /// not a JSON object, has a <c>type</c> other than <c>"grblHAL"</c>, or resolves to an empty IP.
    /// Unknown extra JSON fields are ignored for forward compatibility.
    /// </summary>
    public static DiscoveredController? ParseResponse(ReadOnlySpan<byte> payload, string? senderIp = null)
    {
        if (payload.IsEmpty)
            return null;

        try
        {
            using JsonDocument doc = JsonDocument.Parse(payload.ToArray());
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return null;

            string? type = ReadString(root, "type");
            if (!string.Equals(type, ExpectedType, StringComparison.Ordinal))
                return null;

            string ip = ReadString(root, "ip")?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(ip))
                ip = senderIp?.Trim() ?? string.Empty;

            if (string.IsNullOrEmpty(ip))
                return null;

            return new DiscoveredController(
                Type: type!,
                Ip: ip,
                Mask: ReadString(root, "mask") ?? string.Empty,
                Gateway: ReadString(root, "gw") ?? string.Empty,
                Mac: ReadString(root, "mac")?.Trim().ToLowerInvariant() ?? string.Empty,
                Host: ReadString(root, "host") ?? string.Empty,
                IsDhcp: ReadInt(root, "dhcp") == 1,
                TelnetPort: NormalizePort(ReadInt(root, "telnet")),
                HttpPort: NormalizePort(ReadInt(root, "http")),
                WebSocketPort: NormalizePort(ReadInt(root, "ws")),
                FtpPort: NormalizePort(ReadInt(root, "ftp")));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Deduplicates controllers by <see cref="DiscoveredController.UniqueKey"/> (keeping the latest
    /// entry per key) and sorts them by IPv4 numeric address.
    /// </summary>
    public static IReadOnlyList<DiscoveredController> DeduplicateAndSort(
        IEnumerable<DiscoveredController> responses)
    {
        ArgumentNullException.ThrowIfNull(responses);

        var map = new Dictionary<string, DiscoveredController>(StringComparer.OrdinalIgnoreCase);
        foreach (DiscoveredController controller in responses)
        {
            map[controller.UniqueKey] = controller;
        }

        return map.Values
            .OrderBy(c =>
            {
                var key = c.SortKey();
                return key.IsIpv4 ? 0 : 1;
            })
            .ThenBy(c => c.SortKey().Address)
            .ThenBy(c => c.SortKey().Raw, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string? ReadString(JsonElement obj, string propertyName) =>
        obj.TryGetProperty(propertyName, out JsonElement el) && el.ValueKind == JsonValueKind.String
            ? el.GetString()
            : null;

    private static int ReadInt(JsonElement obj, string propertyName) =>
        obj.TryGetProperty(propertyName, out JsonElement el) &&
        el.ValueKind == JsonValueKind.Number &&
        el.TryGetInt32(out int value)
            ? value
            : 0;

    private static int NormalizePort(int port) => port > 0 ? port : 0;
}
