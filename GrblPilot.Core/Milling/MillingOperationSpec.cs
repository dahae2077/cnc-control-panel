/*
 * MillingOperationSpec.cs - part of ioSender Core library
 *
 * One operation in a job: the pattern, its numbers, and the cutter it is cut with.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// One operation of a job, with the cutter that cuts it.
/// </summary>
/// <remarks>
/// A job is a list of these. The cutter travels beside the parameters rather than inside them because the
/// job has to know when the tool changes — the console stops there and waits for "바꿨습니다". The
/// diameter is duplicated in <see cref="MillingParameters.ToolDiameter"/> for the generator's sake;
/// <see cref="IsConsistent"/> is what stops the two from disagreeing.
/// </remarks>
public sealed record MillingOperationSpec
{
    /// <summary>The pattern to cut.</summary>
    public required MillingOperation Operation { get; init; }

    /// <summary>The dimensions, depth, feeds and steps the pattern reads.</summary>
    public required MillingParameters Parameters { get; init; }

    /// <summary>The cutter this operation is cut with.</summary>
    public required MillingTool Tool { get; init; }

    /// <summary>Whether the parameter's tool diameter is the cutter's diameter.</summary>
    public bool IsConsistent =>
        Math.Abs(Parameters.ToolDiameter - Tool.Diameter) <= MillingGeometry.Tolerance;
}
