/*
 * RealMachineFactAttribute.cs - part of GrblPilot real-hardware tests
 *
 * Real-hardware tests move a physical machine. They run only when the operator says so, by
 * setting one environment variable; otherwise xUnit reports them as skipped with the reason.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

namespace GrblPilot.RealMachineTests;

/// <summary>A fact that only runs against the real machine when <c>GRBLPILOT_REAL_MACHINE=1</c>.</summary>
public sealed class RealMachineFactAttribute : FactAttribute
{
    /// <summary>Environment variable that opts in to real-hardware execution.</summary>
    public const string EnvironmentVariable = "GRBLPILOT_REAL_MACHINE";

    public RealMachineFactAttribute()
    {
        if (!IsOptedIn)
            Skip = $"Real-hardware test: set {EnvironmentVariable}=1 to run it against 192.168.0.30:8887.";
    }

    /// <summary>True when the operator explicitly enabled real-hardware tests.</summary>
    public static bool IsOptedIn =>
        string.Equals(Environment.GetEnvironmentVariable(EnvironmentVariable), "1", StringComparison.Ordinal);
}
