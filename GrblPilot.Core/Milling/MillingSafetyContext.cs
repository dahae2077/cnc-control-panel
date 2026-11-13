/*
 * MillingSafetyContext.cs - part of ioSender Core library
 *
 * What the machine and the setup look like at the moment the checks run.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// The job plus what the machine is doing now — everything <see cref="MillingSafety"/> reads.
/// </summary>
/// <remarks>
/// A record rather than a set of arguments so a caller cannot forget one of them and so a test can write
/// down a whole situation in one place. <see cref="WorkZero"/> is in machine coordinates (where the work
/// zero sits on the machine); <see cref="Current"/> is in work coordinates (where the tool is relative to
/// that zero). Mixing the two is the mistake the two names are there to prevent.
/// </remarks>
public sealed record MillingSafetyContext
{
    /// <summary>The job about to be run.</summary>
    public required MillingJob Job { get; init; }

    /// <summary>The machine's travel.</summary>
    public required MillingTravel Travel { get; init; }

    /// <summary>Which axes of the work zero are set.</summary>
    public required MillingOriginState Origin { get; init; }

    /// <summary>Where the work zero sits in machine coordinates.</summary>
    public required MillingPosition WorkZero { get; init; }

    /// <summary>Where the tool is now, in work coordinates.</summary>
    public required MillingPosition Current { get; init; }

    /// <summary>Whether this job has already been run above the stock.</summary>
    public bool AirRunDone { get; init; }

    /// <summary>Whether the operator says the spindle is running.</summary>
    public bool SpindleOn { get; init; }

    /// <summary>The cutter the operator says is mounted, if they have confirmed one.</summary>
    public MillingTool? MountedTool { get; init; }
}
