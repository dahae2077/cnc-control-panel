/*
 * LatheSequence.cs - part of ioSender Core library
 *
 * A lathe program as the operator built it: the cut settings, and the steps in the order they are
 * taken.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// A lathe program written down as a list of steps: what to cut, in what order, with what feeds.
/// </summary>
/// <remarks>
/// <para>
/// The wizard's single operation is the one-step case of this: the same <see cref="LatheParameters"/>
/// carry the cut settings (feeds, clearance, spindle, the stock and the tool), and the steps carry
/// what each cut adds on top. Keeping the settings in one place is what lets the operator change the
/// feed once and have every cut in the sequence take it.
/// </para>
/// <para>
/// The sequence is pure data — an ordered list plus the settings — so it can be written to a text
/// file, read back, and turned into GCode without a controller or a UI in sight
/// (<see cref="LatheTranspiler"/>, <see cref="LatheScript"/>).
/// </para>
/// </remarks>
public sealed record LatheSequence
{
    /// <summary>The feeds, clearance, spindle, stock and tool every step shares.</summary>
    public LatheParameters Settings { get; init; } = new();

    /// <summary>The steps, in the order they are taken.</summary>
    public IReadOnlyList<LatheStep> Steps { get; init; } = [];

    /// <summary>Whether there is anything to run.</summary>
    public bool IsEmpty => Steps.Count == 0;

    /// <summary>A sequence with nothing in it — where the console starts.</summary>
    public static LatheSequence Empty { get; } = new();

    /// <summary>
    /// Whether every cut in the sequence aims at the same stock: a cut that reaches outside the bar
    /// the operator set up would be a rapid through air, so the transpiler needs one stock to trust.
    /// </summary>
    public double StockDiameter => Settings.StockDiameter;
}
