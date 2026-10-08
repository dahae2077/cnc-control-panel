/*
 * WebSocketStreamConnector.cs - part of ioSender Infrastructure library
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Communication;

namespace GrblPilot.Infrastructure;

/// <summary>Opens a WebSocket to a controller (a bridge, or a network-attached controller).</summary>
public sealed class WebSocketStreamConnector : IStreamConnector
{
    private readonly IStreamFactory _factory;

    public WebSocketStreamConnector(IStreamFactory factory) =>
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));

    /// <inheritdoc />
    public StreamType Type => StreamType.WebSocket;

    /// <inheritdoc />
    public async Task<StreamConnection> ConnectAsync(string connectionString,
                                                     Action<ICommunicationStream> subscribe,
                                                     CancellationToken ct)
    {
        var stream = (WebSocketCommunicationStream)_factory.CreateWebSocket(ToWebSocketUrl(connectionString));

        // Subscribe before connecting, to catch a welcome that arrives as the socket opens.
        subscribe(stream);

        await stream.ConnectAsync(ct).ConfigureAwait(false);

        return new StreamConnection(stream, stream.LastError);
    }

    /// <summary>
    /// Normalises what the operator typed into a URL: a bare <c>"host:port"</c> becomes
    /// <c>"ws://host:port"</c>, while a full <c>ws://</c> / <c>wss://</c> URL is passed through.
    /// </summary>
    private static string ToWebSocketUrl(string connectionString)
    {
        if (connectionString.StartsWith("ws://", StringComparison.OrdinalIgnoreCase)
            || connectionString.StartsWith("wss://", StringComparison.OrdinalIgnoreCase))
            return connectionString;

        return $"ws://{connectionString}";
    }
}
