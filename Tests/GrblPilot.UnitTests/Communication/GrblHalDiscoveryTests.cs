/*
 * GrblHalDiscoveryTests.cs - part of GrblPilot unit tests
 *
 * Verifies GrblHAL UDP discovery protocol parsing, deduplication, sorting,
 * subnet broadcast calculation and end-to-end loopback UDP discovery.
 * Specification: agent/specs/udp_discovery_spec.md
 */

using System.Net;
using System.Net.Sockets;
using System.Text;
using GrblPilot.Core.Communication;
using GrblPilot.Infrastructure;

namespace GrblPilot.UnitTests.Communication;

public class GrblHalDiscoveryTests
{
    private const string SampleDhcpJson =
        """{"type":"grblHAL","ip":"192.168.0.50","mask":"255.255.255.0","gw":"192.168.0.1","mac":"00:08:DC:12:34:56","host":"grblHAL","dhcp":1,"telnet":23,"http":0,"ws":0,"ftp":0}""";

    [Fact]
    public void ParseResponse_ValidDhcpPayload_ExtractsAllFields()
    {
        var controller = GrblHalDiscoveryProtocol.ParseResponse(Encoding.UTF8.GetBytes(SampleDhcpJson));

        controller.Should().NotBeNull();
        controller!.Type.Should().Be("grblHAL");
        controller.Ip.Should().Be("192.168.0.50");
        controller.Mask.Should().Be("255.255.255.0");
        controller.Gateway.Should().Be("192.168.0.1");
        controller.Mac.Should().Be("00:08:dc:12:34:56");
        controller.Host.Should().Be("grblHAL");
        controller.IsDhcp.Should().BeTrue();
        controller.TelnetPort.Should().Be(23);
        controller.HttpPort.Should().Be(0);
        controller.WebSocketPort.Should().Be(0);
        controller.FtpPort.Should().Be(0);
    }

    [Fact]
    public void ParseResponse_StaticIpWithExtraFields_ParsesWithoutError()
    {
        const string json =
            """{"type":"grblHAL","ip":"192.168.5.10","mask":"255.255.255.0","gw":"192.168.5.1","mac":"","host":"lathe-1","dhcp":0,"telnet":0,"http":80,"ws":81,"ftp":21,"futureFlag":true,"nested":{"a":1}}""";

        var controller = GrblHalDiscoveryProtocol.ParseResponse(Encoding.UTF8.GetBytes(json));

        controller.Should().NotBeNull();
        controller!.IsDhcp.Should().BeFalse();
        controller.Mac.Should().BeEmpty();
        controller.TelnetPort.Should().Be(0);
        controller.HttpPort.Should().Be(80);
        controller.WebSocketPort.Should().Be(81);
        controller.FtpPort.Should().Be(21);
    }

    [Fact]
    public void ParseResponse_EmptyIp_FallsBackToSenderIp()
    {
        const string json = """{"type":"grblHAL","ip":"","telnet":23}""";

        var controller = GrblHalDiscoveryProtocol.ParseResponse(Encoding.UTF8.GetBytes(json), "10.0.0.42");

        controller.Should().NotBeNull();
        controller!.Ip.Should().Be("10.0.0.42");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"type":"other","ip":"192.168.0.10","telnet":23}""")]
    [InlineData("""{"ip":"192.168.0.10","telnet":23}""")]
    [InlineData("""{"type":"grblHAL","ip":"","telnet":23}""")]
    public void ParseResponse_InvalidOrUnsupportedPayload_ReturnsNull(string payload)
    {
        var controller = GrblHalDiscoveryProtocol.ParseResponse(Encoding.UTF8.GetBytes(payload));

        controller.Should().BeNull();
    }

    [Fact]
    public void TryGetPreferredEndpoint_SupportsTcpOnly()
    {
        var both = new DiscoveredController("grblHAL", "192.168.0.10", "", "", "aa:bb:cc:dd:ee:01", "a", true, 23, 80, 81, 0);
        both.TryGetPreferredEndpoint(out var t1, out var s1, out var p1).Should().BeTrue();
        t1.Should().Be(StreamType.Tcp);
        s1.Should().Be("192.168.0.10:23");
        p1.Should().Be(23);
        both.HasConnectablePort.Should().BeTrue();

        var wsOnly = both with { TelnetPort = 0 };
        wsOnly.TryGetPreferredEndpoint(out _, out _, out _).Should().BeFalse();
        wsOnly.HasConnectablePort.Should().BeFalse();

        var httpOnly = both with { TelnetPort = 0, WebSocketPort = 0 };
        httpOnly.TryGetPreferredEndpoint(out _, out _, out _).Should().BeFalse();
        httpOnly.HasConnectablePort.Should().BeFalse();
    }

    [Theory]
    [InlineData("", "192.168.0.32", 23, "grblHAL - 192.168.0.32:23")]
    [InlineData("   ", "192.168.0.32", 23, "grblHAL - 192.168.0.32:23")]
    [InlineData("lathe-1", "192.168.0.32", 23, "lathe-1 - 192.168.0.32:23")]
    [InlineData(" lathe-1 ", "192.168.0.32", 23, "lathe-1 - 192.168.0.32:23")]
    [InlineData("", "192.168.0.32", 0, "grblHAL - 192.168.0.32")]
    [InlineData("lathe-1", "192.168.0.32", 0, "lathe-1 - 192.168.0.32")]
    public void DisplayName_UsesHostOrFallbackAndFormatsIpPort(
        string host,
        string ip,
        int telnetPort,
        string expected)
    {
        var controller = new DiscoveredController(
            "grblHAL", ip, "", "", "aa:bb:cc:dd:ee:01", host, true, telnetPort, 0, 0, 0);

        controller.DisplayName.Should().Be(expected);
    }

    [Fact]
    public void DeduplicateAndSort_DeduplicatesByMacOrIpAndSortsNumerically()
    {
        var a1 = new DiscoveredController("grblHAL", "192.168.0.10", "", "", "00:08:dc:00:00:01", "b1", true, 23, 0, 0, 0);
        var a2Dup = a1 with { Mac = "00:08:DC:00:00:01", Host = "b1-updated" };
        var b = new DiscoveredController("grblHAL", "192.168.0.2", "", "", "00:08:dc:00:00:02", "b2", false, 23, 0, 0, 0);
        var noMac1 = new DiscoveredController("grblHAL", "192.168.0.5", "", "", "", "b3", false, 23, 0, 0, 0);
        var noMac2 = noMac1 with { Host = "b3-updated" };

        var result = GrblHalDiscoveryProtocol.DeduplicateAndSort([a1, b, a2Dup, noMac1, noMac2]);

        result.Should().HaveCount(3);
        result.Select(c => c.Ip).Should().Equal("192.168.0.2", "192.168.0.5", "192.168.0.10");
        result[1].Host.Should().Be("b3-updated");
        result[2].Host.Should().Be("b1-updated");
    }

    [Fact]
    public void ComputeSubnetBroadcast_ReturnsExpectedDirectedBroadcast()
    {
        var broadcast = GrblHalDiscoveryService.ComputeSubnetBroadcast(
            IPAddress.Parse("192.168.0.50"),
            IPAddress.Parse("255.255.255.0"));

        broadcast.Should().Be(IPAddress.Parse("192.168.0.255"));
    }

    [Fact]
    public async Task DiscoverAsync_LoopbackResponder_ReturnsDeduplicatedController()
    {
        using var responder = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int port = ((IPEndPoint)responder.Client.LocalEndPoint!).Port;
        using var stopCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        Task responderTask = Task.Run(async () =>
        {
            byte[] responseBytes = Encoding.UTF8.GetBytes(SampleDhcpJson);
            while (!stopCts.IsCancellationRequested)
            {
                try
                {
                    UdpReceiveResult req = await responder.ReceiveAsync(stopCts.Token);
                    if (req.Buffer.Length >= GrblHalDiscoveryProtocol.RequestBytes.Length &&
                        req.Buffer.AsSpan(0, 8).SequenceEqual(GrblHalDiscoveryProtocol.RequestBytes))
                    {
                        await responder.SendAsync(responseBytes, req.RemoteEndPoint, stopCts.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        });

        var service = new GrblHalDiscoveryService([IPAddress.Loopback]);
        var found = await service.DiscoverAsync(TimeSpan.FromMilliseconds(600), port, stopCts.Token);
        stopCts.Cancel();
        await responderTask;

        found.Should().ContainSingle();
        found[0].Ip.Should().Be("192.168.0.50");
        found[0].Mac.Should().Be("00:08:dc:12:34:56");
        found[0].TelnetPort.Should().Be(23);
    }

    [Theory]
    [InlineData("192.168.0.14", true)]
    [InlineData("10.3.0.1", true)]
    [InlineData("172.16.5.2", true)]
    [InlineData("172.31.255.10", true)]
    [InlineData("169.254.10.20", true)]
    [InlineData("100.82.136.9", false)] // Tailscale CGNAT
    [InlineData("8.8.8.8", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("172.32.0.1", false)]
    public void IsLocalLanIpv4_FiltersNonLanAddresses(string ip, bool expected)
    {
        GrblHalDiscoveryService.IsLocalLanIpv4(IPAddress.Parse(ip)).Should().Be(expected);
    }

    [Theory]
    [InlineData("255.255.255.0", true)]
    [InlineData("255.255.0.0", true)]
    [InlineData("255.255.255.252", true)]
    [InlineData("255.255.255.254", false)] // /31 point-to-point
    [InlineData("255.255.255.255", false)] // /32 VPN single host
    [InlineData("0.0.0.0", false)]
    public void IsBroadcastableSubnetMask_RejectsPointToPointAndHostMasks(string mask, bool expected)
    {
        GrblHalDiscoveryService.IsBroadcastableSubnetMask(IPAddress.Parse(mask)).Should().Be(expected);
    }

    [Fact]
    public void EnumerateSubnetHosts_ClassC_ExcludesNetworkBroadcastAndSelf()
    {
        var hosts = GrblHalDiscoveryService.EnumerateSubnetHosts(
            IPAddress.Parse("192.168.0.14"),
            IPAddress.Parse("255.255.255.0"));

        hosts.Should().HaveCount(253);
        hosts.Should().NotContain(IPAddress.Parse("192.168.0.0"));
        hosts.Should().NotContain(IPAddress.Parse("192.168.0.255"));
        hosts.Should().NotContain(IPAddress.Parse("192.168.0.14"));
        hosts.Should().Contain(IPAddress.Parse("192.168.0.30"));
    }

    [Fact]
    public void EnumerateSubnetHosts_LargerThan24_ClampsToLocal24AndExcludesSelf()
    {
        var hosts = GrblHalDiscoveryService.EnumerateSubnetHosts(
            IPAddress.Parse("169.254.123.5"),
            IPAddress.Parse("255.255.0.0"));

        hosts.Should().HaveCount(253);
        hosts.Should().NotContain(IPAddress.Parse("169.254.123.5"));
        hosts.Should().Contain(IPAddress.Parse("169.254.123.1"));
        hosts.Should().Contain(IPAddress.Parse("169.254.123.254"));
    }

    [Theory]
    [InlineData("GrblHAL 1.1f ['$' or '$HELP' for help]\r\n", true)]
    [InlineData("Grbl 1.1h ['$' for help]\r\n", true)]
    [InlineData("<Idle|MPos:0.000,0.000,0.000|FS:0,0>\r\n", true)]
    [InlineData("<Alarm|MPos:0.000,0.000,0.000>\r\n", true)]
    [InlineData("[VER:1.1f.20250101:]\r\n", true)]
    [InlineData("OpenWrt login:", false)]
    [InlineData("", false)]
    public void IsGrblResponse_IdentifiesOnlyGrblControllers(string text, bool expected)
    {
        GrblHalDiscoveryService.IsGrblResponse(text).Should().Be(expected);
    }

    [Fact]
    public async Task ProbeTcpEndpointAsync_IdentifiesGrblResponderOnLoopback()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        Task server = Task.Run(async () =>
        {
            using TcpClient client = await listener.AcceptTcpClientAsync(cts.Token);
            using NetworkStream stream = client.GetStream();
            byte[] banner = Encoding.ASCII.GetBytes("\r\nGrblHAL 1.1f ['$' for help]\r\n");
            await stream.WriteAsync(banner, cts.Token);
            await stream.FlushAsync(cts.Token);
        });

        DiscoveredController? found = await GrblHalDiscoveryService.ProbeTcpEndpointAsync(
            IPAddress.Loopback,
            port,
            "255.255.255.0",
            TimeSpan.FromMilliseconds(500),
            TimeSpan.FromMilliseconds(500),
            cts.Token);

        await server;

        found.Should().NotBeNull();
        found!.Ip.Should().Be("127.0.0.1");
        found.TelnetPort.Should().Be(port);
        found.Type.Should().Be("grblHAL");
    }

    [Fact]
    public async Task ProbeTcpEndpointAsync_NonGrblServer_ReturnsNull()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        Task server = Task.Run(async () =>
        {
            using TcpClient client = await listener.AcceptTcpClientAsync(cts.Token);
            using NetworkStream stream = client.GetStream();
            byte[] banner = Encoding.ASCII.GetBytes("login: ");
            await stream.WriteAsync(banner, cts.Token);
            await stream.FlushAsync(cts.Token);
        });

        DiscoveredController? found = await GrblHalDiscoveryService.ProbeTcpEndpointAsync(
            IPAddress.Loopback,
            port,
            "255.255.255.0",
            TimeSpan.FromMilliseconds(500),
            TimeSpan.FromMilliseconds(500),
            cts.Token);

        await server;

        found.Should().BeNull();
    }
}
