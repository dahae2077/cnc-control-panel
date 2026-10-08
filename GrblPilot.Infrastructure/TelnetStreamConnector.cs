/*
 * TelnetStreamConnector.cs - part of ioSender Infrastructure library
 *
 * Opens a raw TCP socket, which serves both the "Telnet" and "TCP" connection kinds (a Grbl
 * Ethernet/Telnet bridge and a plain TCP port differ only in the default port number).
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Communication;

namespace GrblPilot.Infrastructure;

/// <summary>Opens a TCP (or Telnet) socket to a controller.</summary>
public sealed class TelnetStreamConnector : IStreamConnector
{
    private readonly IStreamFactory _factory;
    private readonly int _defaultPort;

    /// <param name="factory">Creates the underlying stream.</param>
    /// <param name="type">Which connection kind this connector answers for.</param>
    /// <param name="defaultPort">Port to use when the connection string omits one.</param>
    public TelnetStreamConnector(IStreamFactory factory, StreamType type, int defaultPort)
    {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        Type = type;
        _defaultPort = defaultPort;
    }

    /// <inheritdoc />
    public StreamType Type { get; }

    /// <inheritdoc />
    public async Task<StreamConnection> ConnectAsync(string connectionString,
                                                     Action<ICommunicationStream> subscribe,
                                                     CancellationToken ct)
    {
        var (host, port) = SplitHostPort(connectionString, _defaultPort);

        var stream = (TelnetCommunicationStream)(Type == StreamType.Tcp
            ? _factory.CreateTcp(host, port)
            : _factory.CreateTelnet(host, port));

        // Subscribe before connecting: the controller's banner can arrive the moment the socket
        // opens, and it is the only notice of an external reset.
        subscribe(stream);

        await stream.ConnectAsync(ct).ConfigureAwait(false);

        return new StreamConnection(stream, stream.LastError);
    }

    /// <summary>
    /// Splits <c>"host:port"</c> (what the connection screen builds) into its parts, falling back to
    /// <paramref name="defaultPort"/> when the port is missing or not a number.
    /// </summary>
    private static (string Host, int Port) SplitHostPort(string connectionString, int defaultPort)
    {
        int colon = connectionString.LastIndexOf(':');

        if (colon < 0)
            return (connectionString, defaultPort);

        return (connectionString[..colon],
                int.TryParse(connectionString[(colon + 1)..], out int port) ? port : defaultPort);
    }
}
