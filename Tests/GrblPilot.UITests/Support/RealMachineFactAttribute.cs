/*
 * RealMachineFactAttribute.cs - part of GrblPilot UI tests
 *
 * A UI scenario that moves the physical machine runs only when the operator says so, by setting one
 * environment variable; otherwise xUnit reports it as skipped with the reason.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UITests.Support;

/// <summary>A fact that only runs against the real machine when <c>GRBLPILOT_REAL_MACHINE=1</c>.</summary>
/// <remarks>
/// The same gate the protocol-level suite uses (<c>GrblPilot.RealMachineTests</c>): a scenario that
/// drives the app against <c>RealMachineEndpoint</c> moves axes, so it must never run by default —
/// not in CI, not in a plain <c>dotnet test</c>.
/// </remarks>
public sealed class RealMachineFactAttribute : FactAttribute
{
    /// <summary>Environment variable that opts in to real-hardware execution.</summary>
    public const string EnvironmentVariable = "GRBLPILOT_REAL_MACHINE";

    public RealMachineFactAttribute()
    {
        if (!IsOptedIn)
        {
            Skip = $"Real-hardware UI scenario: set {EnvironmentVariable}=1 to run it against " +
                   "192.168.0.30:8887 (operator at the emergency stop, no stock or tool fitted).";
        }
    }

    /// <summary>True when the operator explicitly enabled real-hardware tests.</summary>
    public static bool IsOptedIn =>
        string.Equals(Environment.GetEnvironmentVariable(EnvironmentVariable), "1", StringComparison.Ordinal);
}
