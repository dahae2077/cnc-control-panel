/*
 * HpglConverterViewModel.cs - part of ioSender UI library
 *
 * ViewModel for the HPGL (plotter) file to GCode converter.
 * Exposes conversion parameters with sensible defaults for
 * engraving / cutting operations and placeholder commands.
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

namespace GrblPilot.UI.Features.Converters;

/// <summary>
/// ViewModel for the HPGL (plotter/engraving) to GCode converter dialog.
/// Provides conversion parameters with defaults suitable for laser engraving
/// or light cutting operations.  Set <see cref="IsCut"/> = false for engraving.
/// </summary>
public partial class HpglConverterViewModel : ObservableObject
{
    public HpglConverterViewModel()
    {
    }

    // ── Scaling ────────────────────────────────────────

    /// <summary>X-axis scale factor.</summary>
    [ObservableProperty]
    private double _scaleX = 1.0;

    /// <summary>Y-axis scale factor.</summary>
    [ObservableProperty]
    private double _scaleY = 1.0;

    // ── Z-axis heights ─────────────────────────────────

    /// <summary>Z rapids height (mm) — clearance plane for fast moves.</summary>
    [ObservableProperty]
    private double _zRapids = 3.0;

    /// <summary>Z safe height (mm) — safe retract between operations.</summary>
    [ObservableProperty]
    private double _zSafe = 1.0;

    /// <summary>Z minimum / engraving depth (mm).</summary>
    [ObservableProperty]
    private double _zMin = -0.5;

    /// <summary>Z home height (mm) — safe home / park position.</summary>
    [ObservableProperty]
    private double _zHome = 10.0;

    // ── Cutting / feed parameters ────────────────────────

    /// <summary>Cut rate (mm/min) — feed rate for cutting/engraving moves.</summary>
    [ObservableProperty]
    private double _cutRate = 500.0;

    /// <summary>Plunge rate (mm/min) — feed rate when plunging into material.</summary>
    [ObservableProperty]
    private double _plungeRate = 100.0;

    /// <summary>Spindle RPM.</summary>
    [ObservableProperty]
    private double _rpm = 10000.0;

    /// <summary>Tool diameter (mm) — for tool radius compensation.</summary>
    [ObservableProperty]
    private double _toolDiameter = 1.0;

    /// <summary>
    /// When true, perform a cut operation (ZMin depth).
    /// When false, engrave at surface level (no plunge).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEngrave))]
    private bool _isCut = true;

    /// <summary>True when in engraving mode (inverse of <see cref="IsCut"/>).</summary>
    public bool IsEngrave => !IsCut;

    // ── Commands ────────────────────────────────────────

    /// <summary>
    /// Convert the loaded HPGL file to GCode using the current parameters.
    /// (Placeholder — implementation deferred to converter service.)
    /// </summary>
    [RelayCommand]
    private void Convert()
    {
        // TODO: Wire to HPGL → GCode converter service
    }

    /// <summary>
    /// Close the converter dialog without performing a conversion.
    /// </summary>
    [RelayCommand]
    private void Cancel()
    {
        // The view will handle dialog close via a callback or interaction trigger
    }

    /// <summary>
    /// Callback invoked by the view when the dialog should close.
    /// </summary>
    public Action? OnCancel { get; set; }
}
