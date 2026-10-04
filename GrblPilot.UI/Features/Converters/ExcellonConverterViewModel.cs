/*
 * ExcellonConverterViewModel.cs - part of ioSender UI library
 *
 * ViewModel for the Excellon drill-file to GCode converter.
 * Exposes all conversion parameters with sensible defaults
 * and placeholder Convert / Cancel commands.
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
/// ViewModel for the Excellon drill-file to GCode converter dialog.
/// Provides all conversion parameters with factory defaults suitable
/// for typical PCB drilling operations.
/// </summary>
public partial class ExcellonConverterViewModel : ObservableObject
{
    public ExcellonConverterViewModel()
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

    /// <summary>Z minimum / drill depth (mm) — target drilling depth.</summary>
    [ObservableProperty]
    private double _zMin = -1.6;

    /// <summary>Z home height (mm) — safe home / park position.</summary>
    [ObservableProperty]
    private double _zHome = 10.0;

    // ── Cutting parameters ──────────────────────────────

    /// <summary>Plunge rate (mm/min) — feed rate when drilling into material.</summary>
    [ObservableProperty]
    private double _plungeRate = 100.0;

    /// <summary>Spindle RPM — drill spindle speed.</summary>
    [ObservableProperty]
    private double _rpm = 10000.0;

    /// <summary>Tool diameter (mm) — drill bit diameter for compensation.</summary>
    [ObservableProperty]
    private double _toolDiameter = 0.8;

    // ── Commands ────────────────────────────────────────

    /// <summary>
    /// Convert the loaded Excellon file to GCode using the current parameters.
    /// (Placeholder — implementation deferred to converter service.)
    /// </summary>
    [RelayCommand]
    private void Convert()
    {
        // TODO: Wire to Excellon → GCode converter service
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
