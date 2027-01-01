using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Diagnostics;

namespace GrblPilot.App.Services;

/// <summary>
/// Windows implementation of <see cref="ISleepPreventionService"/> using <c>SetThreadExecutionState</c>.
/// </summary>
/// <remarks>
/// <c>SetThreadExecutionState</c> is scoped to the calling thread. All invocations therefore run on
/// a single dedicated background thread so the execution state stays asserted for the whole
/// connection/job lifetime and is reliably cleared on disconnect or shutdown.
/// </remarks>
public sealed class WindowsSleepPreventionService : ISleepPreventionService
{
    [Flags]
    public enum ExecutionState : uint
    {
        None = 0,
        SystemRequired = 0x00000001,
        DisplayRequired = 0x00000002,
        Continuous = 0x80000000,
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern ExecutionState SetThreadExecutionState(ExecutionState esFlags);

    private readonly Func<ExecutionState, ExecutionState> _setter;
    private readonly IDiagnosticsService? _diagnostics;
    private readonly BlockingCollection<bool> _requests = new();
    private readonly Thread _worker;
    private volatile bool _isActive;
    private int _disposed;

    public WindowsSleepPreventionService(
        IDiagnosticsService? diagnostics = null,
        Func<ExecutionState, ExecutionState>? setter = null)
    {
        _diagnostics = diagnostics;
        _setter = setter ?? DefaultSetExecutionState;

        _worker = new Thread(RunLoop)
        {
            IsBackground = true,
            Name = "GrblPilot.SleepPrevention",
        };
        _worker.Start();
    }

    /// <inheritdoc />
    public bool IsActive => _isActive;

    /// <inheritdoc />
    public void SetPreventSleep(bool prevent)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;

        if (_isActive == prevent)
            return;

        try
        {
            _requests.Add(prevent);
        }
        catch (InvalidOperationException)
        {
            // Disposed concurrently.
        }
    }

    private void RunLoop()
    {
        bool current = false;

        try
        {
            foreach (bool requested in _requests.GetConsumingEnumerable())
            {
                if (requested == current)
                    continue;

                ExecutionState flags = requested
                    ? ExecutionState.Continuous | ExecutionState.SystemRequired
                    : ExecutionState.Continuous;

                ExecutionState result = _setter(flags);
                if (result != ExecutionState.None)
                {
                    current = requested;
                    _isActive = requested;
                    _diagnostics?.LogTrace(
                        requested
                            ? $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [Sleep] PC sleep prevention enabled (ES_CONTINUOUS | ES_SYSTEM_REQUIRED)."
                            : $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [Sleep] PC sleep prevention released (ES_CONTINUOUS).");
                }
                else
                {
                    _diagnostics?.LogWarning(
                        $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [Sleep] SetThreadExecutionState({flags}) returned 0.");
                }
            }
        }
        finally
        {
            if (current)
            {
                _setter(ExecutionState.Continuous);
                _isActive = false;
                _diagnostics?.LogTrace(
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [Sleep] PC sleep prevention released on exit.");
            }
        }
    }

    private static ExecutionState DefaultSetExecutionState(ExecutionState flags) =>
        OperatingSystem.IsWindows() ? SetThreadExecutionState(flags) : flags;

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _requests.CompleteAdding();
        if (!_worker.Join(TimeSpan.FromSeconds(1)))
            _diagnostics?.LogWarning("[Sleep] Sleep prevention worker thread did not exit within 1 s.");
        _requests.Dispose();
    }
}
