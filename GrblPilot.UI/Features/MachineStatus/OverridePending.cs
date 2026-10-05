/*
 * OverridePending.cs - part of ioSender UI library
 *
 * Feature: a dial the operator has moved, waiting for the controller to agree.
 *
 * v0.01 / 2026-10-06 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Features.MachineStatus;

/// <summary>
/// Tracks an override the operator dialled in but the controller has not confirmed yet.
/// </summary>
/// <remarks>
/// <para>
/// Grbl's override commands are relative — there is no "set the feed override to 150%" byte, only
/// reset, step +10/-10 and step +1/-1 — so dialling a value sends a short run of steps and the
/// controller only agrees over the next status reports.
/// </para>
/// <para>
/// Those reports must not be mirrored back into the dial while that run is in flight, or the slider
/// springs back to where the machine still is and the setting looks like it was ignored. Once the
/// controller reaches the value, or once the settle window runs out (a controller that will not
/// move — an override disabled by M50, a link that died), the reports take over again, so a reset or
/// another sender still shows up here.
/// </para>
/// </remarks>
internal struct OverridePending
{
    /// <summary>Reports to set aside after a request: one for the steps to land, two for slack.</summary>
    private const int SettleReports = 3;

    private int _target;
    private int _settle;

    /// <summary>True while a run of steps is on its way and unconfirmed.</summary>
    public bool IsWaiting { get; private set; }

    /// <summary>Note that the operator asked for <paramref name="target"/>.</summary>
    public void Request(int target)
    {
        _target = target;
        _settle = SettleReports;
        IsWaiting = true;
    }

    /// <summary>
    /// Whether a reported value should be shown on the dial. False means "leave the operator's value
    /// alone for now"; true hands the dial back to the machine.
    /// </summary>
    public bool ShouldMirror(int reported)
    {
        if (!IsWaiting)
            return true;

        if (reported == _target)
        {
            IsWaiting = false;
            return true;
        }

        if (_settle > 0)
        {
            _settle--;
            return false;
        }

        // The controller is not going to reach the value we asked for. Believe it rather than leave
        // the dial showing a setting the machine never took.
        IsWaiting = false;
        return true;
    }
}
