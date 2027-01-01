/*
 * SerialPortService.cs - part of GrblPilot Infrastructure library
 *
 * Enumerates available OS serial ports and probes GrblHAL $300 controller names.
 */

using System.Diagnostics;
using System.IO.Ports;
using System.Text;
using GrblPilot.Core.Communication;

namespace GrblPilot.Infrastructure;

/// <summary>
/// <see cref="ISerialPortService"/> implementation backed by <see cref="SerialPort"/>.
/// </summary>
public sealed class SerialPortService : ISerialPortService
{
    private const int IoTimeoutMs = 150;
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromMilliseconds(500);

    public IReadOnlyList<string> GetAvailablePortNames()
    {
        try
        {
            return SerialPortHelpers.NormalizeAndSortPortNames(SerialPort.GetPortNames());
        }
        catch
        {
            return [];
        }
    }

    public Task<string?> TryReadControllerNameAsync(
        string portName,
        int baudRate,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(portName) || baudRate <= 0)
            return Task.FromResult<string?>(null);

        return Task.Run(() => TryReadControllerNameCore(portName.Trim(), baudRate, ct), ct);
    }

    private static string? TryReadControllerNameCore(string portName, int baudRate, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
            return null;

        try
        {
            using var port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One)
            {
                ReadTimeout = IoTimeoutMs,
                WriteTimeout = IoTimeoutMs,
                DtrEnable = false,
                RtsEnable = false,
                Encoding = Encoding.ASCII,
                NewLine = "\n",
            };

            port.Open();
            if (!port.IsOpen || ct.IsCancellationRequested)
                return null;

            port.DiscardInBuffer();
            port.Write("$300\n");

            var deadline = Stopwatch.StartNew();
            while (deadline.Elapsed < ProbeTimeout && !ct.IsCancellationRequested)
            {
                try
                {
                    string line = port.ReadLine().Trim();
                    string? name = SerialPortHelpers.ParseControllerName(line);
                    if (name is not null)
                        return name;

                    if (line.Equals("$300=", StringComparison.Ordinal) ||
                        line.Equals("ok", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("error:", StringComparison.OrdinalIgnoreCase))
                    {
                        return null;
                    }
                }
                catch (TimeoutException)
                {
                    // Keep waiting until the overall probe timeout elapses.
                }
            }
        }
        catch
        {
            // Port busy, unplugged, permission denied, or non-responsive device.
        }

        return null;
    }
}
