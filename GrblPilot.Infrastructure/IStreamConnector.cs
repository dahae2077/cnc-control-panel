/*
 * IStreamConnector.cs - part of ioSender Infrastructure library
 *
 * One connector per transport kind. Adding a transport is adding a connector and registering it;
 * CommunicationService never changes.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Communication;

namespace GrblPilot.Infrastructure;

/// <summary>The stream a connector opened, and why it failed when it did.</summary>
/// <param name="Stream">The stream, open unless <paramref name="Error"/> says otherwise.</param>
/// <param name="Error">A message when the transport could not open; null on success.</param>
public sealed record StreamConnection(ICommunicationStream Stream, string? Error);

/// <summary>
/// Opens one kind of transport. The connector owns everything specific to it — how a connection
/// string is split, whether the socket needs an explicit connect, when the protocol gets the
/// stream — so <see cref="CommunicationService"/> only has to pick one by <see cref="Type"/>.
/// </summary>
public interface IStreamConnector
{
    /// <summary>The transport kind this connector opens.</summary>
    StreamType Type { get; }

    /// <summary>
    /// Create and connect the stream.
    /// </summary>
    /// <param name="connectionString">What the operator typed (a port name, "host:port", a ws URL).</param>
    /// <param name="subscribe">
    /// Handed the stream at the moment it must be subscribed: before the transport starts listening,
    /// so a welcome message that arrives the instant the link opens is not missed.
    /// </param>
    /// <param name="ct">Cancels the connect.</param>
    Task<StreamConnection> ConnectAsync(string connectionString,
                                        Action<ICommunicationStream> subscribe,
                                        CancellationToken ct);
}
