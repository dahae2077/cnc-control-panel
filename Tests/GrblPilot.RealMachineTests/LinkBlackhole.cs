/*
 * LinkBlackhole.cs - part of GrblPilot real-hardware tests
 *
 * A TCP relay in front of the real controller, so a test can pull the "cable" without asking the
 * operator to reach behind the machine. The sender connects to the relay's loopback port; the relay
 * opens the one real link to RealMachineEndpoint and pumps both ways. Cutting closes the controller
 * leg and stops the pumps while the sender's socket stays open and receives nothing — which is what
 * a pulled cable looks like. Closing the sender's socket instead would be a clean disconnect, and
 * that is a different failure mode (the transport says so, the watchdog never has to).
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Net;
using System.Net.Sockets;

namespace GrblPilot.RealMachineTests;

/// <summary>
/// One TCP link to the real controller whose upstream leg can be blackholed while the downstream
/// socket stays open. Test-only: the app has no such path.
/// </summary>
internal sealed class LinkBlackhole : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource _linked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private TcpClient? _sender;
    private TcpClient? _controller;
    private Task? _toSender;
    private Task? _toController;
    private int _cut;

    private LinkBlackhole(TcpListener listener, string controllerHost, int controllerPort)
    {
        _listener = listener;
        ControllerHost = controllerHost;
        ControllerPort = controllerPort;
        _ = AcceptAsync();
    }

    /// <summary>Host the relay forwards to — the real machine, never a second source of truth.</summary>
    public string ControllerHost { get; }

    public int ControllerPort { get; }

    /// <summary>Loopback port the sender connects to.</summary>
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>What the sender is told to connect to. Loopback only; the upstream is fixed below.</summary>
    public string ConnectionString => $"127.0.0.1:{Port}";

    public static LinkBlackhole Start(string controllerHost, int controllerPort)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start(1);

        return new LinkBlackhole(listener, controllerHost, controllerPort);
    }

    /// <summary>Wait until the sender is accepted and the real controller's leg is open.</summary>
    public Task WaitForLinkAsync() => _linked.Task;

    private async Task AcceptAsync()
    {
        try
        {
            TcpClient sender = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
            sender.NoDelay = true;

            var controller = new TcpClient { NoDelay = true };
            await controller.ConnectAsync(ControllerHost, ControllerPort, _stop.Token).ConfigureAwait(false);

            _sender = sender;
            _controller = controller;

            NetworkStream senderStream = sender.GetStream();
            NetworkStream controllerStream = controller.GetStream();

            _toController = PumpAsync(senderStream, controllerStream, _stop.Token);
            _toSender = PumpAsync(controllerStream, senderStream, _stop.Token);

            _linked.TrySetResult();
        }
        catch (Exception ex)
        {
            _linked.TrySetException(ex);
        }
    }

    /// <summary>
    /// Pull the cable: stop pumping and close the controller's leg. The sender's socket is left
    /// open on purpose — the contract under test is silence, not a close.
    /// </summary>
    public void Cut()
    {
        if (Interlocked.Exchange(ref _cut, 1) == 1)
            return;

        _stop.Cancel();

        try { _controller?.Close(); } catch { }

        // Let the pumps leave their read/write before the test starts measuring: a byte already read
        // would otherwise reach the sender after the cut.
        if (_toSender is { } toSender && _toController is { } toController)
        {
            try { Task.WaitAll([toSender, toController], TimeSpan.FromSeconds(2)); } catch { }
        }
    }

    private static async Task PumpAsync(NetworkStream from, NetworkStream to, CancellationToken ct)
    {
        byte[] buffer = new byte[1024];

        try
        {
            while (!ct.IsCancellationRequested)
            {
                int read = await from.ReadAsync(buffer, ct).ConfigureAwait(false);
                if (read == 0)
                    return;

                await to.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            }
        }
        catch
        {
            // The leg was cut or the peer closed: nothing to forward, nothing to report.
        }
    }

    public void Dispose()
    {
        try { _stop.Cancel(); } catch { }
        try { _sender?.Close(); } catch { }
        try { _controller?.Close(); } catch { }
        try { _listener.Stop(); } catch { }
        _stop.Dispose();
    }
}
