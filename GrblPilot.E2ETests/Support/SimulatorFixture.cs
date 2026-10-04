using System.Net;
using System.Net.Sockets;
using GrblSimulator;

namespace GrblPilot.E2ETests.Support;

/// <summary>
/// Runs the Grbl/GrblHAL simulator inside the test process on an ephemeral port.
/// <para>
/// The end-to-end scenarios therefore exercise the production communication stack
/// (<c>TelnetCommunicationStream</c> over a real socket) against a real controller
/// protocol implementation — no external setup, no port clashes between tests.
/// </para>
/// </summary>
public sealed class SimulatorFixture : IDisposable
{
    private readonly TcpGrblServer _server;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _acceptLoop;

    /// <summary>Port the simulator accepted on (ephemeral, chosen per test).</summary>
    public int Port { get; }

    /// <summary>Connection string the app understands: <c>host:port</c>.</summary>
    public string ConnectionString => $"127.0.0.1:{Port}";

    public SimulatorFixture(LogCapture log)
    {
        Port = FindFreePort();
        _server = new TcpGrblServer(new SimulatorConfig { Port = Port }, log);
        _acceptLoop = Task.Run(() => _server.StartAsync(_cts.Token));
        WaitUntilListening();
    }

    /// <summary>Blocks until the listener accepts connections (or fails).</summary>
    private void WaitUntilListening()
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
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

    /// <summary>Asks the OS for a free port so parallel test runs cannot collide.</summary>
    private static int FindFreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    /// <summary>
    /// Pulls the cable: drops every connection so the app has to notice by itself that the
    /// controller went quiet (see the link-loss end-to-end scenario).
    /// </summary>
    public void DropConnection() => _server.DropConnections();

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
}
