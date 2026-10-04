/*
 * THCMonitorViewModel.cs - part of ioSender UI library
 *
 * Torch Height Control monitor ViewModel.
 * Displays arc voltage and THC signal states from the plasma controller.
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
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

namespace GrblPilot.UI.Features.MachineStatus;

/// <summary>
/// Torch Height Control monitor ViewModel.
/// Reflects arc voltage and THC signal states.
/// When <see cref="IGrblProtocol"/> is injected, future firmware
/// responses can be parsed via <see cref="UpdateSignals"/>.
/// </summary>
public partial class THCMonitorViewModel : ObservableObject
{
    private readonly IGrblProtocol? _grbl;

    /// <summary>
    /// Creates the THC monitor ViewModel.
    /// </summary>
    /// <param name="grbl">
    /// Optional Grbl protocol reference.  THC signals are not yet
    /// reported by the firmware; when they are, wire them through
    /// <see cref="UpdateSignals"/>.
    /// </param>
    public THCMonitorViewModel(IGrblProtocol? grbl = null)
    {
        _grbl = grbl;
    }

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
    /// Hide the THC monitor panel.
    /// </summary>
    [RelayCommand]
    private void Close()
    {
        IsVisible = false;
    }

    // ── Extension point ─────────────────────────────────

    /// <summary>
    /// Bulk-update THC signal states from a parsed firmware response.
    /// Override or extend this method when the protocol gains THC support.
    /// </summary>
    /// <param name="thcEnabled">THC enabled state.</param>
    /// <param name="thcActive">THC actively controlling height.</param>
    /// <param name="ohmicProbe">Ohmic probe contact detected.</param>
    /// <param name="up">Torch moving up.</param>
    /// <param name="down">Torch moving down.</param>
    /// <param name="torchOn">Torch firing.</param>
    /// <param name="floatSwitch">Float switch triggered.</param>
    /// <param name="velocityLock">Velocity-based lock active.</param>
    /// <param name="arcOk">Arc transfer OK.</param>
    /// <param name="breakaway">Breakaway detected.</param>
    /// <param name="voidLock">Void lock active.</param>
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
