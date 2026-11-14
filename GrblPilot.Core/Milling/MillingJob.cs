/*
 * MillingJob.cs - part of ioSender Core library
 *
 * One setup: the stock, the operations cut on it, and who runs the spindle.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// One setup — a stock, one work zero, and the operations cut without re-zeroing.
/// </summary>
/// <remarks>
/// <para>
/// The job is immutable: <see cref="Add"/>, <see cref="RemoveAt"/> and <see cref="Replace"/> return a
/// new job, which is what lets the console keep the list it is reading while a new answer is being
/// considered. The order is the cutting order and is never sorted — the operator chose it.
/// </para>
/// <para>
/// A job carries the spindle policy as well as the operations: <see cref="MillingSpindleControl.Manual"/>
/// is the shipped default, and a program controlled spindle is a decision the operator made on this job.
/// </para>
/// </remarks>
public sealed record MillingJob
{
    /// <summary>The block the part is cut out of.</summary>
    public required MillingStock Stock { get; init; }

    /// <summary>The operations, in cutting order.</summary>
    public IReadOnlyList<MillingOperationSpec> Operations { get; init; } = [];

    /// <summary>Height the tool clears at between passes, above the stock's top.</summary>
    public double SafeZ { get; init; } = 5;

    /// <summary>Who starts and stops the spindle.</summary>
    public MillingSpindleControl SpindleControl { get; init; } = MillingSpindleControl.Manual;

    /// <summary>The deepest cut in the job, in millimetres below the stock's top.</summary>
    public double MaxDepth => Operations.Count == 0 ? 0 : Operations.Max(operation => operation.Parameters.Depth);

    /// <summary>Returns the job with one more operation at the end.</summary>
    /// <param name="operation">The operation to append.</param>
    public MillingJob Add(MillingOperationSpec operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return this with { Operations = [.. Operations, operation] };
    }

    /// <summary>Returns the job with one operation taken out.</summary>
    /// <param name="index">The operation's place in the cutting order.</param>
    public MillingJob RemoveAt(int index)
    {
        if (index < 0 || index >= Operations.Count)
            throw new ArgumentOutOfRangeException(nameof(index), index, "No operation at that place.");

        var remaining = Operations.ToList();
        remaining.RemoveAt(index);
        return this with { Operations = remaining };
    }

    /// <summary>Returns the job with one operation moved to another place in the cutting order.</summary>
    /// <param name="from">The operation's place now.</param>
    /// <param name="to">The place it takes — the row it swaps with, not a slot beside it.</param>
    public MillingJob Move(int from, int to)
    {
        if (from == to)
            return this;

        if (from < 0 || from >= Operations.Count)
            throw new ArgumentOutOfRangeException(nameof(from), from, "No operation at that place.");

        if (to < 0 || to >= Operations.Count)
            throw new ArgumentOutOfRangeException(nameof(to), to, "No operation at that place.");

        var moved = Operations.ToList();
        MillingOperationSpec operation = moved[from];
        moved.RemoveAt(from);
        moved.Insert(to, operation);
        return this with { Operations = moved };
    }

    /// <summary>Returns the job with one operation replaced in place.</summary>
    /// <param name="index">The operation's place in the cutting order.</param>
    /// <param name="operation">The operation that takes its place.</param>
    public MillingJob Replace(int index, MillingOperationSpec operation)
    {
        ArgumentNullException.ThrowIfNull(operation);

        if (index < 0 || index >= Operations.Count)
            throw new ArgumentOutOfRangeException(nameof(index), index, "No operation at that place.");

        var replaced = Operations.ToList();
        replaced[index] = operation;
        return this with { Operations = replaced };
    }
}
