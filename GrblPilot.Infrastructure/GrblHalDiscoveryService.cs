/*
 * GrblHalDiscoveryService.cs - part of GrblPilot Infrastructure library
 *
 * UDP broadcast discovery implementation for GrblHAL Ethernet controllers.
 * Specification: agent/specs/udp_discovery_spec.md
 */

using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using GrblPilot.Core.Communication;
using Microsoft.Extensions.Logging;

namespace GrblPilot.Infrastructure;

/// <summary>
/// Discovers GrblHAL Ethernet controllers on the local IPv4 LAN.
/// <para>
/// Primary path: per-NIC UDP broadcast per <c>agent/specs/udp_discovery_spec.md</c>.
/// Fallback path: outbound TCP probe on the local LAN subnet (Raw TCP port 8887) when UDP yields
/// no responses — outbound TCP is unaffected by Windows inbound firewall rules, so discovery works
/// reliably without manual firewall configuration or installer privileges.
/// </para>
/// </summary>
public sealed class GrblHalDiscoveryService : IGrblHalDiscoveryService
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ReceiveTimeout = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan TcpConnectTimeout = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan TcpReadTimeout = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan TcpFallbackTotalTimeout = TimeSpan.FromMilliseconds(4000);
    private static readonly byte[] StatusQueryByte = [(byte)'?'];
    private const int MaxBroadcastAttempts = 3;
    private const int DefaultRawTcpPort = 8887;
    private const int MaxConcurrentTcpProbes = 128;
    private const int DefaultMaxHostsPerSubnet = 254;

    private static readonly string[] ExcludedAdapterKeywords =
        ["tailscale", "wireguard", "zerotier", "openvpn", "wintun", "tap-", "vpn", "bluetooth"];

    private readonly IReadOnlyList<IPAddress>? _overrideTargets;
    private readonly ILogger<GrblHalDiscoveryService>? _logger;

    /// <summary>Creates a discovery service targeting local IPv4 LAN interfaces only.</summary>
    public GrblHalDiscoveryService(ILogger<GrblHalDiscoveryService>? logger = null)
    {
        _logger = logger;
    }

    /// <summary>
    /// Creates a discovery service with explicit UDP broadcast/unicast targets (useful for unit tests
    /// and isolated NICs). Disables the automatic LAN TCP fallback scan.
    /// </summary>
    public GrblHalDiscoveryService(IEnumerable<IPAddress> targets)
    {
        _overrideTargets = targets?.ToList() ?? throw new ArgumentNullException(nameof(targets));
    }

    public async Task<IReadOnlyList<DiscoveredController>> DiscoverAsync(
        TimeSpan? timeout = null,
        int port = GrblHalDiscoveryProtocol.DefaultPort,
        CancellationToken ct = default)
    {
        TimeSpan totalTimeout = timeout is { } t && t > TimeSpan.Zero ? t : DefaultTimeout;

        IReadOnlyList<DiscoveredController> udpFound;
        if (_overrideTargets is not null)
        {
            udpFound = await DiscoverViaUdpOnSocketAsync(IPAddress.Any, _overrideTargets, totalTimeout, port, ct)
                .ConfigureAwait(false);
            return GrblHalDiscoveryProtocol.DeduplicateAndSort(udpFound);
        }

        IReadOnlyList<LocalLanInterface> lanInterfaces = GetLocalLanInterfaces();
        _logger?.LogInformation("[DISC] LAN interfaces: {Count} ({List})",
            lanInterfaces.Count,
            string.Join(", ", lanInterfaces.Select(n => $"{n.Address}/{n.Mask}")));

        if (lanInterfaces.Count == 0)
        {
            udpFound = await DiscoverViaUdpOnSocketAsync(
                IPAddress.Any, [IPAddress.Broadcast], totalTimeout, port, ct).ConfigureAwait(false);
            return GrblHalDiscoveryProtocol.DeduplicateAndSort(udpFound);
        }

        // Probe every local LAN NIC concurrently so multi-homed hosts (e.g. Ethernet + Wi-Fi + VPN)
        // never lose broadcasts to the OS default route.
        IEnumerable<Task<List<DiscoveredController>>> nicTasks = lanInterfaces.Select(nic =>
            DiscoverViaUdpOnSocketAsync(
                nic.Address,
                [IPAddress.Broadcast, nic.Broadcast],
                totalTimeout,
                port,
                ct));

        List<DiscoveredController>[] nicResults = await Task.WhenAll(nicTasks).ConfigureAwait(false);
        var combined = new List<DiscoveredController>();
        foreach (List<DiscoveredController> list in nicResults)
            combined.AddRange(list);

        IReadOnlyList<DiscoveredController> deduplicated = GrblHalDiscoveryProtocol.DeduplicateAndSort(combined);
        _logger?.LogInformation("[DISC] UDP found {Count} controller(s).", deduplicated.Count);
        if (deduplicated.Count > 0)
            return deduplicated;

        // UDP broadcast replies are frequently dropped by Windows Firewall when the app lacks an
        // inbound allow rule (reply source IP differs from broadcast destination IP). Fall back to
        // outbound TCP probing on the local LAN subnet, which works without firewall exceptions.
        IReadOnlyList<DiscoveredController> tcpFound = await DiscoverViaTcpFallbackAsync(lanInterfaces, ct)
            .ConfigureAwait(false);
        _logger?.LogInformation("[DISC] TCP fallback (port {Port}) found {Count} controller(s).", DefaultRawTcpPort, tcpFound.Count);
        return GrblHalDiscoveryProtocol.DeduplicateAndSort(tcpFound);
    }

    private static async Task<List<DiscoveredController>> DiscoverViaUdpOnSocketAsync(
        IPAddress bindAddress,
        IReadOnlyList<IPAddress> targets,
        TimeSpan totalTimeout,
        int port,
        CancellationToken ct)
    {
        var responses = new List<DiscoveredController>();

        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.EnableBroadcast = true;
        socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);

        try
        {
            socket.Bind(new IPEndPoint(bindAddress, 0));
        }
        catch (SocketException)
        {
            return responses;
        }

        var deadline = Stopwatch.StartNew();
        var nextSendAt = TimeSpan.Zero;
        int sent = 0;
        var buffer = new byte[1024];

        while (deadline.Elapsed < totalTimeout)
        {
            ct.ThrowIfCancellationRequested();

            if (sent < MaxBroadcastAttempts && deadline.Elapsed >= nextSendAt)
            {
                SendProbe(socket, targets, port);
                sent++;
                nextSendAt = deadline.Elapsed + RetryInterval;
            }

            TimeSpan remaining = totalTimeout - deadline.Elapsed;
            if (remaining <= TimeSpan.Zero)
                break;

            TimeSpan wait = remaining < ReceiveTimeout ? remaining : ReceiveTimeout;
            using var receiveCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            receiveCts.CancelAfter(wait);

            try
            {
                SocketReceiveFromResult result = await socket
                    .ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0), receiveCts.Token)
                    .ConfigureAwait(false);

                string? senderIp = (result.RemoteEndPoint as IPEndPoint)?.Address.ToString();
                DiscoveredController? controller = GrblHalDiscoveryProtocol.ParseResponse(
                    buffer.AsSpan(0, result.ReceivedBytes),
                    senderIp);

                if (controller is not null)
                    responses.Add(controller);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // Per-iteration receive timeout elapsed; loop continues to retry or exit at deadline.
            }
            catch (SocketException)
            {
                // Transient UDP errors are ignored so remaining targets/retries can still succeed.
            }
        }

        return responses;
    }

    private static async Task<IReadOnlyList<DiscoveredController>> DiscoverViaTcpFallbackAsync(
        IReadOnlyList<LocalLanInterface> lanInterfaces,
        CancellationToken ct)
    {
        // Build per-NIC host lists and interleave them round-robin so a dead/link-local subnet
        // (e.g. 169.254.x.x or virtual adapter) can never starve the active Ethernet LAN subnet.
        var perNic = new List<List<(IPAddress Ip, string Mask)>>();
        foreach (LocalLanInterface nic in lanInterfaces)
        {
            string maskText = nic.Mask.ToString();
            var hosts = EnumerateSubnetHosts(nic.Address, nic.Mask, DefaultMaxHostsPerSubnet)
                .Select(ip => (ip, maskText))
                .ToList();
            if (hosts.Count > 0)
                perNic.Add(hosts);
        }

        var targets = new List<(IPAddress Ip, string Mask)>();
        var seen = new HashSet<IPAddress>();
        int maxCount = perNic.Count > 0 ? perNic.Max(l => l.Count) : 0;
        for (int i = 0; i < maxCount; i++)
        {
            foreach (var list in perNic)
            {
                if (i < list.Count && seen.Add(list[i].Ip))
                    targets.Add(list[i]);
            }
        }

        if (targets.Count == 0)
            return [];

        using var scanCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        scanCts.CancelAfter(TcpFallbackTotalTimeout);

        using var throttle = new SemaphoreSlim(MaxConcurrentTcpProbes);
        var found = new List<DiscoveredController>();
        object sync = new();

        Task[] tasks = targets.Select(async target =>
        {
            bool acquired = false;
            try
            {
                await throttle.WaitAsync(scanCts.Token).ConfigureAwait(false);
                acquired = true;

                DiscoveredController? controller = await ProbeTcpEndpointAsync(
                    target.Ip,
                    DefaultRawTcpPort,
                    target.Mask,
                    TcpConnectTimeout,
                    TcpReadTimeout,
                    scanCts.Token).ConfigureAwait(false);

                if (controller is not null)
                {
                    lock (sync)
                        found.Add(controller);
                }
            }
            catch (OperationCanceledException)
            {
                // Overall fallback scan timeout or caller cancellation.
            }
            finally
            {
                if (acquired)
                    throttle.Release();
            }
        }).ToArray();

        await Task.WhenAll(tasks).ConfigureAwait(false);
        return found;
    }

    /// <summary>
    /// Attempts an outbound TCP connection to <paramref name="address"/>:<paramref name="port"/>
    /// and verifies whether the peer responds as a Grbl/GrblHAL controller.
    /// </summary>
    public static async Task<DiscoveredController?> ProbeTcpEndpointAsync(
        IPAddress address,
        int port,
        string subnetMask,
        TimeSpan connectTimeout,
        TimeSpan readTimeout,
        CancellationToken ct = default)
    {
        using var client = new TcpClient(AddressFamily.InterNetwork);
        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        connectCts.CancelAfter(connectTimeout);

        try
        {
            await client.ConnectAsync(address, port, connectCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
        catch (SocketException)
        {
            return null;
        }

        try
        {
            using NetworkStream stream = client.GetStream();
            var buffer = new byte[512];
            var received = new StringBuilder();

            // Wait briefly for an unsolicited welcome banner first.
            int initialBytes = await ReadSomeAsync(stream, buffer, TimeSpan.FromMilliseconds(150), ct)
                .ConfigureAwait(false);
            if (initialBytes > 0)
            {
                received.Append(Encoding.ASCII.GetString(buffer, 0, initialBytes));
                if (IsGrblResponse(received.ToString()))
                    return CreateTcpDiscoveredController(address, port, subnetMask);
            }

            // Some Ethernet firmwares stay silent on Raw TCP connect until queried.
            await stream.WriteAsync(StatusQueryByte, ct).ConfigureAwait(false);
            await stream.FlushAsync(ct).ConfigureAwait(false);

            int queryBytes = await ReadSomeAsync(stream, buffer, readTimeout, ct)
                .ConfigureAwait(false);
            if (queryBytes > 0)
            {
                received.Append(Encoding.ASCII.GetString(buffer, 0, queryBytes));
                if (IsGrblResponse(received.ToString()))
                    return CreateTcpDiscoveredController(address, port, subnetMask);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (SocketException)
        {
            return null;
        }

        return null;
    }

    private static async Task<int> ReadSomeAsync(
        NetworkStream stream,
        byte[] buffer,
        TimeSpan timeout,
        CancellationToken ct)
    {
        using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        readCts.CancelAfter(timeout);

        try
        {
            return await stream.ReadAsync(buffer, readCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return 0;
        }
    }

    private static DiscoveredController CreateTcpDiscoveredController(
        IPAddress address,
        int port,
        string subnetMask) =>
        new(
            Type: GrblHalDiscoveryProtocol.ExpectedType,
            Ip: address.ToString(),
            Mask: subnetMask,
            Gateway: string.Empty,
            Mac: string.Empty,
            Host: GrblHalDiscoveryProtocol.ExpectedType,
            IsDhcp: false,
            TelnetPort: port,
            HttpPort: 0,
            WebSocketPort: 0,
            FtpPort: 0);

    private static void SendProbe(Socket socket, IReadOnlyList<IPAddress> targets, int port)
    {
        foreach (IPAddress target in targets)
        {
            try
            {
                socket.SendTo(GrblHalDiscoveryProtocol.RequestBytes, new IPEndPoint(target, port));
            }
            catch (SocketException)
            {
                // Some virtual adapters reject broadcast sends; keep trying the rest.
            }
        }
    }

    /// <summary>
    /// Collects <c>255.255.255.255</c> and the subnet broadcast address for every operational
    /// local IPv4 LAN interface (excluding loopback, VPN/tunnel adapters, and /31-/32 masks).
    /// </summary>
    public static IReadOnlyList<IPAddress> GetBroadcastTargets()
    {
        var targets = new HashSet<IPAddress> { IPAddress.Broadcast };

        foreach (LocalLanInterface nic in GetLocalLanInterfaces())
            targets.Add(nic.Broadcast);

        return targets.ToList();
    }

    /// <summary>
    /// Returns operational local IPv4 LAN interfaces suitable for discovery (private RFC 1918 or
    /// link-local addresses with a broadcastable subnet mask of prefix length &lt;= 30).
    /// </summary>
    private static IReadOnlyList<LocalLanInterface> GetLocalLanInterfaces()
    {
        var result = new List<LocalLanInterface>();

        try
        {
            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel ||
                    IsExcludedAdapter(nic))
                {
                    continue;
                }

                IPInterfaceProperties props = nic.GetIPProperties();
                foreach (UnicastIPAddressInformation unicast in props.UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily != AddressFamily.InterNetwork ||
                        unicast.IPv4Mask is null ||
                        !IsLocalLanIpv4(unicast.Address) ||
                        !IsBroadcastableSubnetMask(unicast.IPv4Mask))
                    {
                        continue;
                    }

                    IPAddress broadcast = ComputeSubnetBroadcast(unicast.Address, unicast.IPv4Mask);
                    result.Add(new LocalLanInterface(unicast.Address, unicast.IPv4Mask, broadcast));
                }
            }
        }
        catch (NetworkInformationException)
        {
            // Return whatever we gathered so far.
        }

        return result;
    }

    private static bool IsExcludedAdapter(NetworkInterface nic)
    {
        string text = $"{nic.Name} {nic.Description}".ToLowerInvariant();
        return ExcludedAdapterKeywords.Any(text.Contains);
    }

    /// <summary>
    /// True for RFC 1918 private LAN IPv4 addresses (<c>10/8</c>, <c>172.16/12</c>, <c>192.168/16</c>)
    /// and link-local IPv4 addresses (<c>169.254/16</c>).
    /// </summary>
    public static bool IsLocalLanIpv4(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
            return false;

        byte[] b = address.GetAddressBytes();
        return b[0] == 10 ||
               (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
               (b[0] == 192 && b[1] == 168) ||
               (b[0] == 169 && b[1] == 254);
    }

    /// <summary>
    /// True when <paramref name="subnetMask"/> defines a subnet with broadcast and host addresses
    /// (prefix length &lt;= 30, rejecting <c>0.0.0.0</c>, <c>/31</c>, and <c>/32</c>).
    /// </summary>
    public static bool IsBroadcastableSubnetMask(IPAddress subnetMask)
    {
        if (subnetMask.AddressFamily != AddressFamily.InterNetwork)
            return false;

        uint mask = ToUInt32(subnetMask);
        if (mask == 0)
            return false;

        // Valid contiguous mask has inverted bits of the form 2^k - 1.
        uint inverted = ~mask;
        if ((inverted & (inverted + 1)) != 0)
            return false;

        // Require at least 4 addresses (/30 or larger) so network + broadcast + hosts exist.
        return inverted >= 3;
    }

    /// <summary>
    /// Enumerates host IPv4 addresses within the local subnet, excluding the network address,
    /// broadcast address, and <paramref name="localAddress"/>. Subnets larger than <c>/24</c> are
    /// clamped to the <c>/24</c> containing <paramref name="localAddress"/> so fallback scans stay fast.
    /// </summary>
    public static IReadOnlyList<IPAddress> EnumerateSubnetHosts(
        IPAddress localAddress,
        IPAddress subnetMask,
        int maxHosts = DefaultMaxHostsPerSubnet)
    {
        if (localAddress.AddressFamily != AddressFamily.InterNetwork ||
            !IsBroadcastableSubnetMask(subnetMask) ||
            maxHosts <= 0)
        {
            return [];
        }

        uint ip = ToUInt32(localAddress);
        uint mask = ToUInt32(subnetMask);

        // Clamp subnets larger than /24 (e.g. 169.254.0.0/16 or 10.0.0.0/8) to the local /24.
        const uint classCMask = 0xFFFFFF00u;
        if (mask < classCMask)
            mask = classCMask;

        uint network = ip & mask;
        uint broadcast = network | ~mask;

        var hosts = new List<IPAddress>();
        for (uint candidate = network + 1; candidate < broadcast && hosts.Count < maxHosts; candidate++)
        {
            if (candidate == ip)
                continue;

            hosts.Add(FromUInt32(candidate));
        }

        return hosts;
    }

    /// <summary>
    /// Returns true when a Raw TCP banner or query reply matches Grbl/GrblHAL output signatures.
    /// </summary>
    public static bool IsGrblResponse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        return text.Contains("grbl", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("[VER:", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("<Idle", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("<Alarm", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("<Run", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("<Hold", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("<Home", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("<Check", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Computes the IPv4 directed broadcast address (<c>ip | ~mask</c>).</summary>
    public static IPAddress ComputeSubnetBroadcast(IPAddress address, IPAddress subnetMask)
    {
        byte[] ipBytes = address.GetAddressBytes();
        byte[] maskBytes = subnetMask.GetAddressBytes();
        var broadcast = new byte[4];

        for (int i = 0; i < 4; i++)
            broadcast[i] = (byte)(ipBytes[i] | ~maskBytes[i]);

        return new IPAddress(broadcast);
    }

    private static uint ToUInt32(IPAddress address)
    {
        byte[] bytes = address.GetAddressBytes();
        return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
    }

    private static IPAddress FromUInt32(uint value) =>
        new([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);

    private sealed record LocalLanInterface(IPAddress Address, IPAddress Mask, IPAddress Broadcast);
}
