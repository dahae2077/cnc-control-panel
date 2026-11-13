/*
 * RealMachineEndpoint.cs - part of ioSender Core library
 *
 * The one physical grblHAL controller this repository is tested against. The address is fixed
 * by the operator, not discovered: real-hardware tests must never be pointed at an arbitrary
 * host by a stray setting or environment variable.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Communication;

namespace GrblPilot.Core.Protocol;

/// <summary>
/// Address of the real grblHAL machine used for hardware tests, pinned here as the single source
/// of truth. <c>appsettings.json</c> carries the same values for the deployed app and
/// <c>RealMachineEndpointTests</c> fails if the two ever drift apart.
/// </summary>
public static class RealMachineEndpoint
{
    /// <summary>Fixed IPv4 address of the machine.</summary>
    public const string Host = "192.168.0.17";

    /// <summary>Fixed TCP port the controller listens on (a grblHAL Ethernet/telnet bridge).</summary>
    public const int Port = 8887;

    /// <summary><c>host:port</c>, the form <c>ICommunicationService.ConnectAsync</c> takes.</summary>
    public const string ConnectionString = Host + ":8887";

    /// <summary>The machine answers on a raw TCP socket (no telnet negotiation in use).</summary>
    public const StreamType StreamType = Communication.StreamType.Tcp;
}
