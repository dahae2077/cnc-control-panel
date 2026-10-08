using System.Net;
using System.Net.Sockets;

namespace GrblPilot.Simulator;

/// <summary>
/// Simple logger interface — avoids dependency on Microsoft.Extensions.Logging.
/// </summary>
public interface ILogger
{
    void Log(string message);
}

public class ConsoleLogger : ILogger
{
    public void Log(string message)
    {
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {message}");
    }
}
