using System.Reflection;

namespace GrblSimulator;

/// <summary>
/// GrblHAL Simulator — TCP 기반 가상 3축 CNC 머신.
/// </summary>
public class Program
{
    private static readonly string Version =
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";

    public static async Task Main(string[] args)
    {
        // --- CLI 인자 파싱 ---
        string? portOverride = null;
        bool showHelp = false;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--help":
                case "-h":
                    showHelp = true;
                    break;
                case "--version":
                case "-v":
                    Console.WriteLine($"GrblSimulator v{Version}");
                    return;
                case "--port":
                case "-p":
                    if (i + 1 < args.Length) portOverride = args[++i];
                    break;
                default:
                    Console.Error.WriteLine($"Unknown option: {args[i]}");
                    Console.Error.WriteLine("Try --help for usage.");
                    return;
            }
        }

        if (showHelp)
        {
            PrintHelp();
            return;
        }

        // --- 설정 로드 ---
        var config = SimulatorConfig.Load();

        if (portOverride != null && int.TryParse(portOverride, out int port))
            config.Port = port;

        // --- 서버 시작 ---
        var logger = new ConsoleLogger();
        var server = new TcpGrblServer(config, logger);

        var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            logger.Log("Shutting down...");
            cts.Cancel();
        };

        try
        {
            await server.StartAsync(cts.Token);
        }
        catch (Exception ex)
        {
            logger.Log($"Fatal error: {ex.Message}");
        }
        finally
        {
            server.Dispose();
            logger.Log("Server stopped.");
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine(
$@"GrblSimulator v{Version} — TCP-based virtual 3-axis CNC machine

Usage:
  dotnet run [options]
  GrblSimulator [options]

Options:
  -h, --help       Show this help and exit
  -v, --version    Show version and exit
  -p, --port N     TCP listen port (default: 2323)

Description:
  Listens for incoming TCP connections and presents itself as a grblHAL
  CNC controller. GrblPilot can connect via Telnet → localhost:<port>.

  Supports real-time commands, system commands ($I, $$, $G, $X, $H, ...),
  GCode streaming (G0/G1/G2/G3/G4, M3/M5/M7/M8/M9, G90/G91, G54-G59, ...),
  and motion simulation with time-proportional delays.

  Configuration is read from appsettings.json (copied to output directory).

Examples:
  dotnet run                          # start on default port 2323
  dotnet run -- -p 2324               # start on port 2324
  dotnet run -- --port 9999           # start on port 9999
  GrblSimulator -h                    # show this help

Project:  GrblSimulator (standalone, part of ioSender verification suite)
Source:   C:/SynologyDrive/Work/ioSenderMod/GrblSimulator
Docs:     docs/grblhal-protocol.md   — GrblHAL protocol reference
          README.md                   — full usage guide
Tests:    dotnet test                 — 87 tests (unit + TCP integration)
License:  BSD 3-clause");
    }
}
