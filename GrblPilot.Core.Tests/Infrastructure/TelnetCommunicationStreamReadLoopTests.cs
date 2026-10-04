/*
 * TelnetCommunicationStreamReadLoopTests.cs - part of ioSender test library
 *
 * v0.01 / 2026-10-04
 */

using System.Net;
using System.Net.Sockets;
using System.Text;
using GrblPilot.Infrastructure;

namespace GrblPilot.Core.Tests.Infrastructure;

/// <summary>
/// What the read loop does when a subscriber misbehaves. Everything the app knows about the
/// controller (status reports, acknowledgements, command responses) is raised from this one loop,
/// so a subscriber that throws must not be able to end it: when the loop dies the UI stops
/// updating and a running job never sees its acknowledgements again.
/// </summary>
public class TelnetCommunicationStreamReadLoopTests
{
    [Fact]
    public async Task ASubscriberThatThrows_DoesNotStopTheNextLineFromArriving()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var port = ((IPEndPoint)server.LocalEndpoint).Port;

        using var stream = new TelnetCommunicationStream("127.0.0.1", port);
        var received = new List<string>();

        stream.DataReceived += (_, line) =>
        {
            if (line == "boom")
                throw new InvalidOperationException("the subscriber failed");

            lock (received)
                received.Add(line);
        };

        await stream.ConnectAsync();
        using TcpClient client = await server.AcceptTcpClientAsync();
        NetworkStream writer = client.GetStream();

        await writer.WriteAsync(Encoding.ASCII.GetBytes("boom\r\n"));
        await writer.WriteAsync(Encoding.ASCII.GetBytes("still here\r\n"));
        await writer.FlushAsync();

        WaitFor(() =>
        {
            lock (received)
                return received.Contains("still here");
        }).Should().BeTrue(
            "a failing subscriber must not end the read loop — the link went deaf instead");
    }

    [Fact]
    public async Task LinesThatArriveTogether_AreRaisedAsSeparateLines()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var port = ((IPEndPoint)server.LocalEndpoint).Port;

        using var stream = new TelnetCommunicationStream("127.0.0.1", port);
        var received = new List<string>();
        stream.DataReceived += (_, line) =>
        {
            lock (received)
                received.Add(line);
        };

        await stream.ConnectAsync();
        using TcpClient client = await server.AcceptTcpClientAsync();
        NetworkStream writer = client.GetStream();

        await writer.WriteAsync(Encoding.ASCII.GetBytes("ok\r\n<Idle|MPos:0.000,0.000,0.000>\r\n"));
        await writer.FlushAsync();

        WaitFor(() =>
        {
            lock (received)
                return received.Count >= 2;
        }).Should().BeTrue("both lines must arrive");

        lock (received)
            received.Should().Equal("ok", "<Idle|MPos:0.000,0.000,0.000>");
    }

    private static bool WaitFor(Func<bool> condition, int timeoutMs = 5000)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();

        while (!condition() && watch.ElapsedMilliseconds < timeoutMs)
            Thread.Sleep(20);

        return condition();
    }
}
