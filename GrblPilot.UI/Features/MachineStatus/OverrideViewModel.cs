/*
 * OverrideViewModel.cs - part of ioSender UI library
 *
 * Feature: the operator's override dials (feed, rapid, spindle) and the live feed rate.
 *
 * v0.01 / 2026-10-06 / Io Engineering (Terje Io)
 */

using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.Grbl;

namespace GrblPilot.UI.Features.MachineStatus;

/// <summary>
/// The three overrides — feed, rapid and spindle — plus the live feed rate, as one widget.
/// </summary>
/// <remarks>
/// <para>
/// Grbl has no "set the feed override to 150%" command. Everything it takes over the real-time
/// channel is relative: reset to 100%, or step up/down by 10 (coarse) or 1 (fine). A dial therefore
/// cannot state its value, it can only walk the controller to it — <see cref="StepAsync"/> sends the
/// run of steps. Skipping that is what makes an override feel broken: the slider moves, nothing goes
/// out, and the next status report puts the value straight back.
/// </para>
/// <para>
/// The steps are worked out from the dial's <em>previous</em> value, not from the last report. Ours
/// are the only override commands on the link, so the previous value is where the controller already
/// is (or is about to be), which makes each edit a plain difference and keeps two quick drags from
/// sending the same steps twice.
/// </para>
/// <para>
/// Reports are still the truth about the machine — that is the only way an outside change (a panel
/// button, a reset, another sender) shows up here — so they are mirrored onto the dials, except while
/// a run of steps is unconfirmed (<see cref="OverridePending"/>). Ranges are Grbl's: 10–200% for feed
/// and spindle, 25/50/100% for rapid, and the dials clamp to them so every run ends somewhere the
/// controller can reach.
/// </para>
/// </remarks>
public partial class OverrideViewModel : ObservableObject
{
    /// <summary>Lowest override Grbl takes for feed and spindle, in percent.</summary>
    public const int MinPercent = 10;

    /// <summary>Highest override Grbl takes for feed and spindle, in percent.</summary>
    public const int MaxPercent = 200;

    /// <summary>Coarse step of the feed and spindle overrides, in percent.</summary>
    private const int CoarseStep = 10;

    /// <summary>The only rapid overrides there are: 0x95 (100%), 0x96 (50%), 0x97 (25%).</summary>
    private static readonly int[] RapidStops = [25, 50, 100];

    private readonly IGrblProtocol _grbl;

    private OverridePending _feedPending, _rapidPending, _spindlePending;
    private bool _mirroring;

    private int _feedOverride = 100, _rapidOverride = 100, _spindleOverride = 100;

    public OverrideViewModel(IGrblProtocol grbl) =>
        _grbl = grbl ?? throw new ArgumentNullException(nameof(grbl));

    /// <summary>Feed rate the controller reports: mm/min, or in/min while it is in G20.</summary>
    [ObservableProperty]
    private double _feedRate;

    /// <summary>Feed override in percent, as the operator dialled it.</summary>
    public int FeedOverride
    {
        get => _feedOverride;
        set
        {
            int dialled = Math.Clamp(value, MinPercent, MaxPercent);
            int previous = _feedOverride;

            if (!SetProperty(ref _feedOverride, dialled, nameof(FeedOverride)) || _mirroring)
                return;

            _feedPending.Request(dialled);
            _ = SendAsync(() => StepAsync(previous, dialled,
                (plus, ct) => plus ? _grbl.FeedOverrideCoarsePlusAsync(ct) : _grbl.FeedOverrideCoarseMinusAsync(ct),
                (plus, ct) => plus ? _grbl.FeedOverrideFinePlusAsync(ct) : _grbl.FeedOverrideFineMinusAsync(ct)));
        }
    }

    /// <summary>Rapid override in percent. Grbl knows three stops: 25, 50 and 100.</summary>
    public int RapidOverride
    {
        get => _rapidOverride;
        set
        {
            int dialled = NearestRapidStop(value);
            int previous = _rapidOverride;

            if (!SetProperty(ref _rapidOverride, dialled, nameof(RapidOverride)) || _mirroring)
                return;

            _rapidPending.Request(dialled);

            if (dialled == previous)
                return;

            _ = SendAsync(() => dialled switch
            {
                25 => _grbl.RapidOverride25Async(),
                50 => _grbl.RapidOverride50Async(),
                _ => _grbl.RapidOverrideResetAsync(),
            });
        }
    }

    /// <summary>Spindle override in percent, as the operator dialled it.</summary>
    public int SpindleOverride
    {
        get => _spindleOverride;
        set
        {
            int dialled = Math.Clamp(value, MinPercent, MaxPercent);
            int previous = _spindleOverride;

            if (!SetProperty(ref _spindleOverride, dialled, nameof(SpindleOverride)) || _mirroring)
                return;

            _spindlePending.Request(dialled);
            _ = SendAsync(() => StepAsync(previous, dialled,
                (plus, ct) => plus ? _grbl.SpindleOverrideCoarsePlusAsync(ct) : _grbl.SpindleOverrideCoarseMinusAsync(ct),
                (plus, ct) => plus ? _grbl.SpindleOverrideFinePlusAsync(ct) : _grbl.SpindleOverrideFineMinusAsync(ct)));
        }
    }

    /// <summary>
    /// Fold a status report in: the machine's truth, except for a dial that is still waiting for its
    /// steps to land. Called on the UI thread by the status ViewModel.
    /// </summary>
    public void ApplyReport(GrblStateReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        FeedRate = report.FeedRate;

        if (_feedPending.ShouldMirror(report.FeedOverride))
            Mirror(() => FeedOverride = report.FeedOverride);

        if (_rapidPending.ShouldMirror(report.RapidOverride))
            Mirror(() => RapidOverride = report.RapidOverride);

        if (_spindlePending.ShouldMirror(report.SpindleOverride))
            Mirror(() => SpindleOverride = report.SpindleOverride);
    }

    /// <summary>Move an override from <paramref name="from"/> to <paramref name="to"/> in Grbl's steps.</summary>
    private static async Task StepAsync(int from, int to,
                                        Func<bool, CancellationToken, Task> coarse,
                                        Func<bool, CancellationToken, Task> fine)
    {
        int delta = to - from;

        if (delta == 0)
            return;

        bool plus = delta > 0;
        int magnitude = Math.Abs(delta);

        for (int i = 0; i < magnitude / CoarseStep; i++)
            await coarse(plus, CancellationToken.None);

        for (int i = 0; i < magnitude % CoarseStep; i++)
            await fine(plus, CancellationToken.None);
    }

    /// <summary>Set a dial from a report without treating the assignment as an operator edit.</summary>
    private void Mirror(Action assign)
    {
        _mirroring = true;

        try
        {
            assign();
        }
        finally
        {
            _mirroring = false;
        }
    }

    /// <summary>The rapid stop closest to what was dialled.</summary>
    private static int NearestRapidStop(int value)
    {
        int nearest = RapidStops[0];

        foreach (int stop in RapidStops)
        {
            if (Math.Abs(stop - value) < Math.Abs(nearest - value))
                nearest = stop;
        }

        return nearest;
    }

    /// <summary>
    /// Send a run of override commands, swallowing what a dead link throws. The dial keeps the
    /// operator's value and the next status report puts it back where the machine really is.
    /// </summary>
    private static async Task SendAsync(Func<Task> send)
    {
        try
        {
            await send();
        }
        catch (Exception)
        {
        }
    }
}
