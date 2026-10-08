/*
 * SimulatorFixture.cs - part of GrblPilot UI tests
 *
 * Runs the Grbl/GrblHAL simulator inside the test process on an ephemeral port.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Net;
using System.Net.Sockets;
using GrblSimulator;

namespace GrblPilot.UITests.Support;

/// <summary>
/// Runs the Grbl/GrblHAL simulator inside the test process on an ephemeral port.
/// <para>
/// Scenarios therefore exercise the production communication stack (<c>TelnetCommunicationStream</c>
/// over a real socket) against a real controller protocol implementation — no external setup, no port
/// clashes between runs. This is what makes the real-path scenarios real
/// (docs/wpf-migration-design.md §6.2).
/// </para>
/// </summary>
public sealed class SimulatorFixture : IDisposable
{
    private readonly TcpGrblServer _server;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _acceptLoop;

    /// <summary>Port the simulator accepted on (ephemeral, chosen per run).</summary>
    public int Port { get; }

    /// <summary>Connection string the app understands: <c>host:port</c>.</summary>
    public string ConnectionString => $"127.0.0.1:{Port}";

    /// <param name="log">Where the simulator's own log goes, so it lands in the scenario bundle.</param>
    /// <param name="configure">
    /// Adjusts the machine before it starts listening — the travel limits, and where a probe trips on each
    /// axis (<see cref="SimulatorConfig.ProbeSurfaceZ"/>). Left out, a probe trips at the end of its
    /// travel, which is the bench fixture a test wants before it cares about surfaces.
    /// </param>
    public SimulatorFixture(UiLogCapture log, Action<SimulatorConfig>? configure = null)
    {
        Port = FindFreePort();

        var config = new SimulatorConfig { Port = Port };
        configure?.Invoke(config);
        Port = config.Port;

        _server = new TcpGrblServer(config, new SimulatorLogSink(log));
        _acceptLoop = Task.Run(() => _server.StartAsync(_cts.Token));
        WaitUntilListening();
    }

    /// <summary>
    /// Pulls the cable: drops every connection so the app has to notice by itself that the controller
    /// went quiet (the link-loss contract, docs/project-status.md §3.9).
    /// </summary>
    public void DropConnection() => _server.DropConnections();

    /// <inheritdoc />
    public void Dispose()
    {
        _cts.Cancel();
        _server.Dispose();

        try
        {
            _acceptLoop.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // The accept loop ends by cancellation; nothing to report.
        }

        _cts.Dispose();
    }

    /// <summary>Blocks until the listener accepts connections (or fails).</summary>
    private void WaitUntilListening()
    {
        DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                using var probe = new TcpClient();
                probe.Connect(IPAddress.Loopback, Port);
                return;
            }
            catch (SocketException)
            {
                Thread.Sleep(20);
            }
        }

        throw new InvalidOperationException($"The simulator did not start listening on port {Port}.");
    }

    /// <summary>Asks the OS for a free port so concurrent runs cannot collide.</summary>
    private static int FindFreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    /// <summary>The simulator's own logger interface, fed into the scenario bundle's log.</summary>
    private sealed class SimulatorLogSink(UiLogCapture log) : GrblSimulator.ILogger
    {
        /// <inheritdoc />
        public void Log(string message) => log.Write($"simulator: {message}");
    }
}
