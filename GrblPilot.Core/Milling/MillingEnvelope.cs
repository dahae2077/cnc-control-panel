/*
 * MillingEnvelope.cs - part of ioSender Core library
 *
 * The box a job's tool centre travels through, in work coordinates.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// The smallest box that contains every move a job makes, in work coordinates.
/// </summary>
/// <remarks>
/// The bounds are the tool <em>centre</em>, because that is what the controller's travel limits apply to;
/// the cutter's radius reaches beyond them, which the stock and the fixture take up. The box includes the
/// safe height above the stock, so a retract is part of the check too.
/// </remarks>
public sealed record MillingEnvelope
{
    /// <summary>The lowest X the tool centre reaches.</summary>
    public required double MinX { get; init; }

    /// <summary>The highest X the tool centre reaches.</summary>
    public required double MaxX { get; init; }

    /// <summary>The lowest Y the tool centre reaches.</summary>
    public required double MinY { get; init; }

    /// <summary>The highest Y the tool centre reaches.</summary>
    public required double MaxY { get; init; }

    /// <summary>The deepest Z the tool centre reaches (negative below the stock's top).</summary>
    public required double MinZ { get; init; }

    /// <summary>The highest Z the tool centre reaches.</summary>
    public required double MaxZ { get; init; }
}
