namespace GrblPilot.Core.Communication;

/// <summary>
/// Prevents the operating system from entering sleep while the application is maintaining an
/// active machine connection or running a job.
/// </summary>
public interface ISleepPreventionService : IDisposable
{
    /// <summary>True when sleep prevention is currently asserted.</summary>
    bool IsActive { get; }

    /// <summary>
    /// Enables or disables system sleep prevention. Implementations must safely restore the
    /// normal execution state when disabled or disposed.
    /// </summary>
    void SetPreventSleep(bool prevent);
}
