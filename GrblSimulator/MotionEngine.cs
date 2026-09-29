namespace GrblSimulator;

/// <summary>
/// Calculates motion time and simulates moves with delays.
/// </summary>
public class MotionEngine
{
    private readonly VirtualMachine _machine;
    private readonly SimulatorConfig _config;
    private CancellationTokenSource? _motionCts;

    public MotionEngine(VirtualMachine machine, SimulatorConfig config)
    {
        _machine = machine;
        _config = config;
    }

    /// <summary>Cancel any running motion (e-stop / reset).</summary>
    public void CancelMotion()
    {
        _motionCts?.Cancel();
    }

    /// <summary>
    /// Execute a linear move. Calculates distance and time, then delays.
    /// Returns the actual delay in milliseconds.
    /// </summary>
    public async Task<double> MoveLinearAsync(double targetX, double targetY, double targetZ,
        double feedRate, bool isRapid, CancellationToken ct = default)
    {
        double dx = targetX - _machine.X;
        double dy = targetY - _machine.Y;
        double dz = targetZ - _machine.Z;
        double distance = Math.Sqrt(dx * dx + dy * dy + dz * dz);

        if (distance < 0.0001)
            return 0;

        double effectiveRate;
        if (isRapid)
        {
            effectiveRate = _config.RapidFeedRate * (_machine.RapidOverride / 100.0);
        }
        else
        {
            effectiveRate = feedRate * (_machine.FeedOverride / 100.0);
        }

        if (effectiveRate <= 0)
            effectiveRate = 1; // prevent infinite delay

        // Time in seconds: distance(mm) / rate(mm/min) * 60
        double timeSeconds = distance / effectiveRate * 60.0;
        double delayMs = timeSeconds * 1000.0;

        // Clamp to reasonable range for simulation
        delayMs = Math.Clamp(delayMs, 0, 30000); // max 30 seconds

        if (delayMs > 0)
        {
            _motionCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            try
            {
                await Task.Delay((int)Math.Ceiling(delayMs), _motionCts.Token);
            }
            catch (OperationCanceledException)
            {
                // Motion was cancelled mid-way; update position proportionally
            }
        }

        _machine.MoveTo(targetX, targetY, targetZ);
        return delayMs;
    }

    /// <summary>Execute a dwell (G4).</summary>
    public async Task DwellAsync(double seconds, CancellationToken ct = default)
    {
        int ms = (int)(seconds * 1000);
        if (ms > 0)
            await Task.Delay(Math.Min(ms, 30000), ct);
    }
}
