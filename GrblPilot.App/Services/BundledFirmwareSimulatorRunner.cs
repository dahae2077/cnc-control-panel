using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Features.Connection;

namespace GrblPilot.App.Services;

/// <summary>
/// Pure-portable launcher for the bundled <c>grblHAL_sim.exe</c> firmware simulator under
/// <c>&lt;AppContext.BaseDirectory&gt;/simulator/</c>. Stores its EEPROM file under
/// <c>&lt;AppContext.BaseDirectory&gt;/config/simulator/</c> without touching the registry or <c>%APPDATA%</c>.
/// </summary>
public sealed class BundledFirmwareSimulatorRunner : IFirmwareSimulatorRunner
{
    private readonly string _simulatorExePath;
    private readonly string _dataDirectory;
    private readonly IDiagnosticsService? _diagnostics;
    private readonly object _gate = new();
    private Process? _process;
    private int _port;

    public BundledFirmwareSimulatorRunner(
        IDiagnosticsService? diagnostics = null,
        string? simulatorExePath = null,
        string? dataDirectory = null)
    {
        _diagnostics = diagnostics;
        _simulatorExePath = simulatorExePath
            ?? Path.Combine(AppContext.BaseDirectory, "simulator", "grblHAL_sim.exe");
        _dataDirectory = dataDirectory
            ?? Path.Combine(AppContext.BaseDirectory, "config", "simulator");
    }

    /// <inheritdoc />
    public bool IsAvailable => File.Exists(_simulatorExePath);

    /// <inheritdoc />
    public bool IsRunning
    {
        get
        {
            lock (_gate)
                return _process is { HasExited: false };
        }
    }

    /// <inheritdoc />
    public int Port
    {
        get
        {
            lock (_gate)
                return _port;
        }
    }

    /// <inheritdoc />
    public async Task<string> StartAsync(CancellationToken ct = default)
    {
        if (!IsAvailable)
            throw new FileNotFoundException($"내장 펌웨어 시뮬레이터를 찾을 수 없습니다: {_simulatorExePath}", _simulatorExePath);

        lock (_gate)
        {
            if (_process is { HasExited: false } && _port > 0)
                return $"127.0.0.1:{_port}";
        }

        Stop();

        if (!Directory.Exists(_dataDirectory))
            Directory.CreateDirectory(_dataDirectory);

        int port = FindFreePort();
        string eepromPath = Path.Combine(_dataDirectory, "EEPROM.DAT");

        var psi = new ProcessStartInfo
        {
            FileName = _simulatorExePath,
            WorkingDirectory = _dataDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.ArgumentList.Add("-p");
        psi.ArgumentList.Add(port.ToString());
        psi.ArgumentList.Add("-e");
        psi.ArgumentList.Add(eepromPath);
        // Use real-time clock (-t 1) so continuous jogging ($J=G91 ...) and jog cancel (0x85)
        // behave like physical hardware instead of completing/halting immediately.
        psi.ArgumentList.Add("-t");
        psi.ArgumentList.Add("1");
        psi.ArgumentList.Add("-n");

        // Ensure bundled DLLs next to grblHAL_sim.exe (e.g. libwinpthread-1.dll) are found first.
        string? simDir = Path.GetDirectoryName(_simulatorExePath);
        if (!string.IsNullOrEmpty(simDir))
        {
            string currentPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            psi.Environment["PATH"] = simDir + Path.PathSeparator + currentPath;
        }

        Process process = Process.Start(psi)
            ?? throw new InvalidOperationException("내장 펌웨어 시뮬레이터 프로세스를 시작하지 못했습니다.");

        // Drain redirected stdout/stderr continuously so the OS pipe buffer can never fill and deadlock.
        process.OutputDataReceived += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
                _diagnostics?.LogTrace($"[Simulator/out] {e.Data}");
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
                _diagnostics?.LogWarning($"[Simulator/err] {e.Data}");
        };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        lock (_gate)
        {
            _process = process;
            _port = port;
        }

        _diagnostics?.LogTrace($"[Simulator] Started bundled grblHAL_sim.exe (PID {process.Id}) on 127.0.0.1:{port}");

        try
        {
            await WaitForPortAsync(port, process, TimeSpan.FromSeconds(4), ct);
        }
        catch
        {
            Stop();
            throw;
        }

        return $"127.0.0.1:{port}";
    }

    /// <inheritdoc />
    public void Stop()
    {
        Process? toStop;
        lock (_gate)
        {
            toStop = _process;
            _process = null;
            _port = 0;
        }

        if (toStop is null)
            return;

        try
        {
            if (!toStop.HasExited)
            {
                toStop.Kill(entireProcessTree: true);
                toStop.WaitForExit(2000);
            }
            _diagnostics?.LogTrace("[Simulator] Stopped bundled grblHAL_sim.exe.");
        }
        catch (Exception ex)
        {
            _diagnostics?.LogWarning($"[Simulator] Error stopping grblHAL_sim.exe: {ex.Message}");
        }
        finally
        {
            toStop.Dispose();
        }
    }

    /// <inheritdoc />
    public void Dispose() => Stop();

    private static async Task WaitForPortAsync(int port, Process process, TimeSpan timeout, CancellationToken ct)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();

            if (process.HasExited)
                throw new InvalidOperationException($"내장 펌웨어 시뮬레이터가 시작 중 종료되었습니다 (코드 {process.ExitCode}).");

            // Poll active TCP listeners passively instead of connecting a sacrificial TcpClient:
            // grblHAL_sim.exe treats an immediate probe disconnect as Fatal socket error 10054 (exit -5).
            bool isListening = IPGlobalProperties.GetIPGlobalProperties()
                .GetActiveTcpListeners()
                .Any(ep => ep.Port == port);

            if (isListening)
                return;

            await Task.Delay(50, ct);
        }

        throw new TimeoutException($"내장 펌웨어 시뮬레이터(포트 {port}) 응답 시간이 초과되었습니다.");
    }

    private static int FindFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
