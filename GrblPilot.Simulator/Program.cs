using System.Reflection;

namespace GrblPilot.Simulator;

/// <summary>
/// GrblHAL Simulator — TCP 기반 가상 3축 CNC 머신.
/// </summary>
public class Program
{
    private static readonly string Version =
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";

    public static async Task Main(string[] args)
    {
        // --- 도움말·버전은 서버를 띄우지 않고 끝난다 ---
        foreach (string arg in args)
        {
            if (arg is "--help" or "-h")
            {
                PrintHelp();
                return;
            }

            if (arg is "--version" or "-v")
            {
                Console.WriteLine($"GrblPilot.Simulator v{Version}");
                return;
            }
        }

        // --- 설정 로드 + CLI 반영 ---
        var config = SimulatorConfig.Load();

        if (SimulatorArgs.Apply(args, config) is { } error)
        {
            Console.Error.WriteLine(error);
            Console.Error.WriteLine("Try --help for usage.");
            return;
        }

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
$@"GrblPilot.Simulator v{Version} — TCP-based virtual 3-axis CNC machine

Usage:
  dotnet run [options]
  GrblPilot.Simulator [options]

Options:
  -h, --help           Show this help and exit
  -v, --version        Show version and exit
  -p, --port N         TCP listen port (default: 2323)
  -b, --plan-buffer N  Planner blocks accepted ahead of the motion (default: 15,
                       like a real controller). 1 makes every line wait for the
                       previous move, so a sender's progress follows the axes
                       line by line — use it when watching the GCode viewer.

Description:
  Listens for incoming TCP connections and presents itself as a grblHAL
  CNC controller. GrblPilot can connect via Telnet → localhost:<port>.

  Supports real-time commands, system commands ($I, $$, $G, $X, $H, ...),
  GCode streaming (G0/G1/G2/G3/G4, M3/M5/M7/M8/M9, G90/G91, G54-G59, ...),
  and motion simulation: each move takes its nominal time (distance ÷ feed),
  and `ok` goes out when the planner accepts the line — up to --plan-buffer
  blocks ahead of the motion, like a real controller (agent/specs/grblhal-protocol.md §6.2).

  Configuration is read from simulator.json (copied to output directory).

Examples:
  dotnet run                          # start on default port 2323
  dotnet run -- -p 2324               # start on port 2324
  dotnet run -- --port 9999           # start on port 9999
  dotnet run -- --plan-buffer 1       # line-by-line acks (watch the viewer)
  GrblPilot.Simulator -h                    # show this help

Project:  GrblPilot.Simulator (standalone, part of ioSender verification suite)
Source:   C:/SynologyDrive/Work/ioSenderMod/GrblPilot.Simulator
Docs:     agent/specs/grblhal-protocol.md   — GrblHAL protocol reference
          README.md                   — full usage guide
Tests:    dotnet test                 — unit + TCP integration
License:  BSD 3-clause");
    }
}
