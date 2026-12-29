/*
 * RealMachineAirRunFactAttribute.cs - part of GrblPilot real-hardware tests
 *
 * An air run moves the real machine through a whole program, not ±5 mm of jog. It needs a second
 * opt-in on top of GRBLPILOT_REAL_MACHINE, so running the connection or motion tests never streams
 * a program by accident.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

namespace GrblPilot.RealMachineTests;

/// <summary>
/// A fact that runs a whole program in the air against the real machine. Skipped unless both
/// <c>GRBLPILOT_REAL_MACHINE=1</c> and <c>GRBLPILOT_REAL_AIRRUN=1</c> are set.
/// </summary>
public sealed class RealMachineAirRunFactAttribute : FactAttribute
{
    /// <summary>Second opt-in for a run that covers a whole program.</summary>
    public const string EnvironmentVariable = "GRBLPILOT_REAL_AIRRUN";

    public RealMachineAirRunFactAttribute()
    {
        if (!RealMachineFactAttribute.IsOptedIn)
        {
            Skip = $"Real-hardware test: set {RealMachineFactAttribute.EnvironmentVariable}=1 " +
                   $"and {EnvironmentVariable}=1 to run it against 192.168.0.30:8887.";
            return;
        }

        if (!string.Equals(Environment.GetEnvironmentVariable(EnvironmentVariable), "1",
                           StringComparison.Ordinal))
        {
            Skip = $"Air-run test: set {EnvironmentVariable}=1 to stream a whole program " +
                   "through the machine (no material, spindle off).";
        }
    }
}
