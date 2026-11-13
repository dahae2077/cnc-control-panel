/*
 * MillingOriginViewModel.cs - part of ioSender UI library
 *
 * ③ The zero: X0 Y0 on the corner, Z0 on the top face, and the check move that proves it.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.Milling;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The operator's work zero, as it is set at the machine.
/// </summary>
/// <remarks>
/// <para>
/// Tracked per axis because that is how it is done: X and Y together with the tool on the corner, Z on
/// its own with the tool on the top face. The machine position at the moment of each press is kept as
/// the zero's place in machine coordinates, which is what <see cref="MillingSafety"/> measures the
/// program's box against.
/// </para>
/// <para>
/// Setting Z0 is followed by the check move — up ten millimetres and back down one — because a zero below
/// the machine's reach must fail here, at the operator's own pace, and not at the first rapid of the cut.
/// It moves slowly (100 mm/min) and only along Z.
/// </para>
/// </remarks>
public sealed class MillingOriginViewModel : ObservableObject
{
    private readonly MillingConsoleMachine _machine;
    private readonly double _airRunHeight;

    /// <summary>Builds the zero on the machine it is set on.</summary>
    /// <param name="machine">The console's door to the machine: the zero and the jog.</param>
    /// <param name="airRunHeight">How far up the check move goes, in millimetres.</param>
    public MillingOriginViewModel(MillingConsoleMachine machine, double airRunHeight = MillingAirRun.DefaultHeight)
    {
        _machine = machine ?? throw new ArgumentNullException(nameof(machine));
        _airRunHeight = Math.Max(1, airRunHeight);
    }

    /// <summary>Which axes of X0, Y0 and Z0 have been set.</summary>
    public MillingOriginState State { get; private set; } = new();

    /// <summary>Where the zero sits in machine coordinates, as taken at the presses.</summary>
    public MillingPosition WorkZero { get; private set; } = MillingPosition.Zero;

    /// <summary>Whether all three axes have a zero.</summary>
    public bool IsSet => State.IsSet;

    /// <summary>Sets X0 Y0 where the tool stands: the corner of the stock.</summary>
    /// <param name="ct">Cancels the command.</param>
    /// <returns>Whether the controller took the command.</returns>
    public async Task<bool> ZeroXyAsync(CancellationToken ct = default)
    {
        MillingPosition here = _machine.ZeroHere();
        WorkZero = WorkZero with { X = here.X, Y = here.Y };

        await _machine.ZeroAsync(AxisFlags.XY, ct).ConfigureAwait(false);

        State = State with { XSet = true, YSet = true };
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(IsSet));
        return true;
    }

    /// <summary>
    /// Sets Z0 where the tool stands, then checks it by moving up and back down a millimetre.
    /// </summary>
    /// <param name="ct">Cancels the commands.</param>
    /// <returns>
    /// True when the zero was set and the check move succeeded; false when the zero is no longer to be
    /// trusted — <see cref="State"/> then has Z unset, and the operator is asked to set it again.
    /// </returns>
    public async Task<bool> ZeroZAsync(CancellationToken ct = default)
    {
        WorkZero = WorkZero with { Z = _machine.ZeroHere().Z };

        await _machine.ZeroAsync(AxisFlags.Z, ct).ConfigureAwait(false);

        State = State with { ZSet = true };
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(IsSet));

        try
        {
            await _machine.JogAsync('Z', _airRunHeight, ct).ConfigureAwait(false);
            await _machine.JogAsync('Z', -1, ct).ConfigureAwait(false);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            ClearZ();
            return false;
        }

        return true;
    }

    /// <summary>Moves one axis a signed distance, for the pad beside ③.</summary>
    /// <param name="axis">The axis letter: X, Y or Z.</param>
    /// <param name="distance">Signed travel in millimetres.</param>
    /// <param name="ct">Cancels the jog.</param>
    public Task JogAsync(char axis, double distance, CancellationToken ct = default) =>
        _machine.JogAsync(axis, distance, ct);

    /// <summary>Forgets the zero — the console takes it back when the operator steps behind ③.</summary>
    public void Reset()
    {
        State = new MillingOriginState();
        WorkZero = MillingPosition.Zero;
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(IsSet));
    }

    /// <summary>Z0 failed its check: it is no longer a zero anyone should cut against.</summary>
    private void ClearZ()
    {
        State = State with { ZSet = false };
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(IsSet));
    }
}
