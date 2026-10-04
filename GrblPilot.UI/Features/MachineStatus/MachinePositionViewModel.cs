/*
 * MachinePositionViewModel.cs - part of ioSender UI library
 *
 * Machine position flyout ViewModel — displays machine coordinates
 * updated from Grbl status reports.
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
using GrblPilot.Core.Machine;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.MachineStatus;

/// <summary>
/// Machine position flyout — displays live machine coordinates (MPos)
/// pushed by <see cref="IGrblProtocol.StatusReportReceived"/>.
/// A/B/C axes are conditionally visible.
/// </summary>
public partial class MachinePositionViewModel : ObservableObject
{
    private readonly IGrblProtocol? _grbl;

    /// <summary>
    /// Reports arrive on the link's receive thread; the displayed position is only ever changed
    /// through this, so the UI thread owns it.
    /// </summary>
    private readonly IUiDispatcher _dispatcher;

    public MachinePositionViewModel(IGrblProtocol? grbl = null, IUiDispatcher? dispatcher = null)
    {
        _grbl = grbl;

        // Applied straight away when no UI framework registered one (unit tests, headless services).
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();

        if (_grbl is not null)
            _grbl.StatusReportReceived += OnStatusReportReceived;
    }

    // ── Machine coordinates ────────────────────────────

    [ObservableProperty]
    private double _x, _y, _z, _a, _b, _c;

    // ── Axis visibility ────────────────────────────────

    [ObservableProperty]
    private bool _isAXVisible = true;

    [ObservableProperty]
    private bool _isBVisible;

    [ObservableProperty]
    private bool _isCVisible;

    [ObservableProperty]
    private bool _isYAxisVisible = true;

    // ── Panel visibility ───────────────────────────────

    [ObservableProperty]
    private bool _isVisible = true;

    // ── Format string ──────────────────────────────────

    [ObservableProperty]
    private string _formatSigned = "0.000";

    // ── Commands ───────────────────────────────────────

    /// <summary>Hide the flyout panel.</summary>
    [RelayCommand]
    private void Close()
    {
        IsVisible = false;
    }

    // ── Status update handler ──────────────────────────

    private void OnStatusReportReceived(object? sender, GrblStateReport report) =>
        _dispatcher.Post(() => Apply(report));

    private void Apply(GrblStateReport report)
    {
        var mp = report.MachinePosition;
        X = mp.X;
        Y = mp.Y;
        Z = mp.Z;
        A = mp.A;
        B = mp.B;
        C = mp.C;
    }
}
