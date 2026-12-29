using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;
using GrblPilot.Infrastructure.Updates;

namespace GrblPilot.FirmwareIntegrationTests.Support;

/// <summary>
/// Shared harness that launches the compiled C firmware simulator (<c>grblHAL_sim.exe</c>) on an
/// isolated TCP port and temporary EEPROM file, and connects with <see cref="CommunicationService"/>.
/// </summary>
public sealed class FirmwareSimulatorFixture : IDisposable
{
    private readonly Process? _process;

    public string TempDirectory { get; }
    public string? SimulatorPath { get; }
    public bool IsAvailable => SimulatorPath is not null;
    public int Port { get; }

    private FirmwareSimulatorFixture(string tempDir, string? simPath, int port, Process? process)
    {
        TempDirectory = tempDir;
        SimulatorPath = simPath;
        Port = port;
        _process = process;
    }

    /// <summary>Creates a fixture; returns one with <see cref="IsAvailable"/> = false when the binary is absent.</summary>
    public static FirmwareSimulatorFixture TryStart()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "GrblPilot_FwInt_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        string? simExe = FindFirmwareSimulator();
        if (simExe is null)
            return new FirmwareSimulatorFixture(tempDir, null, 0, null);

        int port = FindFreePort();
        var psi = new ProcessStartInfo
        {
            FileName = simExe,
            WorkingDirectory = tempDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.ArgumentList.Add("-p");
        psi.ArgumentList.Add(port.ToString());
        psi.ArgumentList.Add("-e");
        psi.ArgumentList.Add(Path.Combine(tempDir, $"EEPROM_{port}.DAT"));
        psi.ArgumentList.Add("-t");
        psi.ArgumentList.Add("0");
        psi.ArgumentList.Add("-n");

        // Ensure MinGW runtime DLLs are discoverable when launching grblHAL_sim.exe.
        string mingwBin = @"C:\Tools\mingw64\bin";
        if (Directory.Exists(mingwBin))
        {
            string currentPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            psi.Environment["PATH"] = mingwBin + Path.PathSeparator + currentPath;
        }

        var process = Process.Start(psi) ?? throw new InvalidOperationException($"Failed to start {simExe}");
        Thread.Sleep(250);
        if (process.HasExited)
            throw new InvalidOperationException($"grblHAL_sim exited early with code {process.ExitCode}");

        return new FirmwareSimulatorFixture(tempDir, simExe, port, process);
    }

    /// <summary>Opens a real TCP <see cref="CommunicationService"/> connection to the running simulator.</summary>
    public async Task<(CommunicationService Comms, StreamOtaFirmwareTransport Transport)> ConnectAsync()
    {
        var factory = new StreamFactory();
        var connectors = new IStreamConnector[]
        {
            new TelnetStreamConnector(factory, StreamType.Tcp, Port)
        };
        var protocol = Substitute.For<IControllerProtocol>();
        var comms = new CommunicationService(connectors, protocol);

        var deadline = DateTimeOffset.UtcNow.AddSeconds(5);
        while (true)
        {
            await comms.ConnectAsync(StreamType.Tcp, $"127.0.0.1:{Port}");
            if (comms.ActiveStream?.IsOpen == true)
                break;

            if (DateTimeOffset.UtcNow >= deadline)
                comms.ActiveStream.Should().NotBeNull($"failed to connect to grblHAL_sim on port {Port}: {comms.LastError}");

            await Task.Delay(100);
        }

        await Task.Delay(250);
        return (comms, new StreamOtaFirmwareTransport(comms, new CommandArbiter()));
    }

    public static string? FindFirmwareSimulator()
    {
        string? env = Environment.GetEnvironmentVariable("GRBLPILOT_FW_SIM_PATH");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env))
            return env;

        string sibling = Path.GetFullPath(Path.Combine(
            FindRepoRoot(), "..", "GrblHAL Board Project", "simulator", "build", "grblHAL_sim.exe"));
        return File.Exists(sibling) ? sibling : null;
    }

    public static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "GrblPilot.slnx")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return Directory.GetCurrentDirectory();
    }

    private static int FindFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    public void Dispose()
    {
        if (_process is not null)
        {
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                    _process.WaitForExit(2000);
                }
            }
            catch { }
            _process.Dispose();
        }

        try
        {
            if (Directory.Exists(TempDirectory))
                Directory.Delete(TempDirectory, recursive: true);
        }
        catch { }
    }
}
