/*
 * THCMonitorViewModel.cs - part of ioSender UI library
 *
 * Torch Height Control monitor ViewModel.
 * Displays arc voltage and THC signal states from the plasma controller.
 *
 * v0.03 / 2026-10-12 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.MachineStatus;

/// <summary>
/// Torch Height Control monitor ViewModel.
/// Reflects arc voltage and THC signal states, fed from the controller's status reports:
/// a report carrying a THC field (<c>THC:voltage,signals</c>) moves the panel and shows it.
/// A close by the operator outlasts those reports — only a new arc brings the panel back.
/// </summary>
public partial class THCMonitorViewModel : ObservableObject
{
    private readonly IControllerProtocol? _controller;

    /// <summary>Reports arrive on the link's receive thread; bound state is only touched here.</summary>
    private readonly IUiDispatcher _dispatcher;

    /// <summary>
    /// The operator closed the panel with × — a decision a status report must not overturn. While it
    /// stands the values keep following the reports but the panel stays away; it is not off forever:
    /// a new arc (the torch having gone off and on again) releases it.
    /// </summary>
    private bool _closedByOperator;

    /// <summary>The torch has been reported off since that close, so an arc starting now is a new one.</summary>
    private bool _torchSeenOffSinceClose;

    /// <summary>
    /// Creates the THC monitor ViewModel.
    /// </summary>
    /// <param name="controller">Controller protocol whose status reports feed the panel; null leaves it hidden.</param>
    /// <param name="dispatcher">Marshals a report onto the UI thread; runs inline when none is registered.</param>
    public THCMonitorViewModel(IControllerProtocol? controller = null, IUiDispatcher? dispatcher = null)
    {
        _controller = controller;
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();

        // One subscription for the panel's lifetime; every report the controller pushes is a candidate.
        if (_controller is not null)
            _controller.StateChanged += OnStateChanged;
    }

    /// <summary>Status report; a <see cref="GrblStateReport"/> decides whether the panel is shown at all.</summary>
    private void OnStateChanged(object? sender, ControllerState report)
    {
        // Only a Grbl report speaks about the torch — another protocol's report leaves the panel alone.
        if (report is not GrblStateReport grbl)
            return;

        // THC is a grblHAL extension: the panel follows the report that really carries it, and hides
        // when a report comes without it — a reading nobody is reporting now must not be shown as now.
        bool carriesThc = !double.IsNaN(grbl.THCVoltage) || grbl.THCSignals != THCSignals.Off;

        // The torch's own signal is what tells one arc from the next.
        bool torchOn = Has(grbl.THCSignals, THCSignals.TorchOn);

        _dispatcher.Post(() =>
        {
            if (!carriesThc)
            {
                // No THC in the report means the arc is not being reported now — that is this arc
                // ending (the link dropping is one way it happens). Remember it, so a THC report
                // arriving later is read as a new arc rather than the one the operator closed for.
                if (_closedByOperator)
                    _torchSeenOffSinceClose = true;

                IsVisible = false;
                return;
            }

            // The close is the operator's decision, so reports must not overturn it: the values still
            // move but the panel stays away. Only a new arc releases it — the torch having gone off
            // and on again (the torch merely being off is not a new arc, it is the end of this one).
            if (_closedByOperator)
            {
                if (!torchOn)
                    _torchSeenOffSinceClose = true;
                else if (_torchSeenOffSinceClose)
                    _closedByOperator = false;
            }

            UpdateSignals(
                grbl.THCVoltage,
                Has(grbl.THCSignals, THCSignals.THCEnabled),
                Has(grbl.THCSignals, THCSignals.THCActive),
                Has(grbl.THCSignals, THCSignals.OhmicProbe),
                Has(grbl.THCSignals, THCSignals.Up),
                Has(grbl.THCSignals, THCSignals.Down),
                Has(grbl.THCSignals, THCSignals.TorchOn),
                Has(grbl.THCSignals, THCSignals.FloatSwitch),
                Has(grbl.THCSignals, THCSignals.VelocityLock),
                Has(grbl.THCSignals, THCSignals.ArcOk),
                Has(grbl.THCSignals, THCSignals.Breakaway),
                Has(grbl.THCSignals, THCSignals.VoidLock));

            // A reading nobody can see is worth nothing: the first word about the torch shows the panel
            // — unless this arc is the one the operator closed it for.
            if (!_closedByOperator)
                IsVisible = true;
        });
    }

    /// <summary>Is <paramref name="flag"/> set in the reported signal bits?</summary>
    private static bool Has(THCSignals signals, THCSignals flag) => (signals & flag) == flag;

    // ── Arc voltage ─────────────────────────────────────

    [ObservableProperty]
    private double _voltage;

    // ── Panel visibility ────────────────────────────────

    [ObservableProperty]
    private bool _isVisible;

    // ── THC signal flags ────────────────────────────────

    [ObservableProperty]
    private bool _thcEnabled;

    [ObservableProperty]
    private bool _thcActive;

    [ObservableProperty]
    private bool _ohmicProbe;

    [ObservableProperty]
    private bool _up;

    [ObservableProperty]
    private bool _down;

    [ObservableProperty]
    private bool _torchOn;

    [ObservableProperty]
    private bool _floatSwitch;

    [ObservableProperty]
    private bool _velocityLock;

    [ObservableProperty]
    private bool _arcOk;

    [ObservableProperty]
    private bool _breakaway;

    [ObservableProperty]
    private bool _voidLock;

    // ── Commands ────────────────────────────────────────

    /// <summary>
    /// Hide the THC monitor panel. Remembers the operator's decision, so the reports of the arc
    /// running right now leave the panel hidden; the next arc shows it again.
    /// </summary>
    [RelayCommand]
    private void Close()
    {
        _closedByOperator = true;
        _torchSeenOffSinceClose = false;
        IsVisible = false;
    }

    // ── Extension point ─────────────────────────────────

    /// <summary>
    /// Bulk-update THC signal states from a parsed firmware response.
    /// Override or extend this method when the protocol gains THC support.
    /// </summary>
    public virtual void UpdateSignals(
        bool thcEnabled,
        bool thcActive,
        bool ohmicProbe,
        bool up,
        bool down,
        bool torchOn,
        bool floatSwitch,
        bool velocityLock,
        bool arcOk,
        bool breakaway,
        bool voidLock)
    {
        ThcEnabled = thcEnabled;
        ThcActive = thcActive;
        OhmicProbe = ohmicProbe;
        Up = up;
        Down = down;
        TorchOn = torchOn;
        FloatSwitch = floatSwitch;
        VelocityLock = velocityLock;
        ArcOk = arcOk;
        Breakaway = breakaway;
        VoidLock = voidLock;
    }

    /// <summary>
    /// Bulk-update arc voltage together with all THC signals.
    /// </summary>
    public virtual void UpdateSignals(
        double voltage,
        bool thcEnabled,
        bool thcActive,
        bool ohmicProbe,
        bool up,
        bool down,
        bool torchOn,
        bool floatSwitch,
        bool velocityLock,
        bool arcOk,
        bool breakaway,
        bool voidLock)
    {
        Voltage = voltage;
        UpdateSignals(thcEnabled, thcActive, ohmicProbe, up, down,
                       torchOn, floatSwitch, velocityLock, arcOk,
                       breakaway, voidLock);
    }
}
