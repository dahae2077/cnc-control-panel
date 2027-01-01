/*
 * SerialStreamConnector.cs - part of ioSender Infrastructure library
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Communication;

namespace GrblPilot.Infrastructure;

/// <summary>Opens a serial port. The port is open as soon as the stream is built.</summary>
public sealed class SerialStreamConnector : IStreamConnector
{
    private readonly IStreamFactory _factory;

    public SerialStreamConnector(IStreamFactory factory) =>
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));

    /// <inheritdoc />
    public StreamType Type => StreamType.Serial;

    /// <inheritdoc />
    public Task<StreamConnection> ConnectAsync(string connectionString,
                                               Action<ICommunicationStream> subscribe,
                                               CancellationToken ct)
    {
        string portName = connectionString;
        int baudRate = 115200;

        int colon = connectionString.LastIndexOf(':');
        if (colon > 0 && int.TryParse(connectionString[(colon + 1)..], out int parsedBaud) && parsedBaud > 0)
        {
            portName = connectionString[..colon];
            baudRate = parsedBaud;
        }

        var stream = (SerialCommunicationStream)_factory.CreateSerial(portName, baudRate);

        // The port is already open and reading: subscribe before anything else can arrive.
        subscribe(stream);

        return Task.FromResult(new StreamConnection(stream, stream.LastError));
    }
}
