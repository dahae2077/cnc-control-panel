using System.Net;
using System.Net.Sockets;

namespace GrblPilot.Simulator;

/// <summary>
/// TCP server that listens for incoming connections and spawns GrblSession per client.
/// </summary>
public class TcpGrblServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly SimulatorConfig _config;
    private readonly ILogger _logger;
    private readonly CancellationTokenSource _cts = new();
    private readonly List<GrblSession> _sessions = new();
    private bool _disposed;

    public TcpGrblServer(SimulatorConfig config, ILogger logger)
    {
        _config = config;
        _logger = logger;
        _listener = new TcpListener(IPAddress.Any, config.Port);
    }

    /// <summary>Start accepting connections.</summary>
    public async Task StartAsync(CancellationToken ct = default)
    {
        _listener.Start();
        _logger.Log($"Grbl Simulator listening on port {_config.Port}");
        _logger.Log($"Virtual machine: {_config.Axes} axes, " +
                     $"{_config.MaxTravelX}x{_config.MaxTravelY}x{_config.MaxTravelZ}mm");
        _logger.Log($"Firmware: {_config.Identity} {_config.FirmwareBuild}");
        _logger.Log("Press Ctrl+C to stop.");

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts.Token);

        try
        {
            while (!linkedCts.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(linkedCts.Token);
                client.NoDelay = true;

                var session = new GrblSession(client, _config, _logger);
                lock (_sessions)
                {
                    _sessions.Add(session);
                }
                session.Start();
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            _listener.Stop();
        }
    }

    /// <summary>
    /// Drop every connected client, as if the cable came out. The app has to notice the silence by
    /// itself — that is what the end-to-end link-loss scenario checks (see ILinkWatchdog).
    /// </summary>
    public void DropConnections()
    {
        lock (_sessions)
        {
            foreach (var session in _sessions)
                session.Dispose();
            _sessions.Clear();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _cts.Cancel();
        _listener.Stop();

        lock (_sessions)
        {
            foreach (var session in _sessions)
                session.Dispose();
            _sessions.Clear();
        }
    }
}
