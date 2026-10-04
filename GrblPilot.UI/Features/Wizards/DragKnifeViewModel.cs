/*
 * DragKnifeViewModel.cs - part of ioSender UI library
 *
 * ViewModel for drag knife parameters.
 * The Apply command is a placeholder — the actual GCode
 * transform logic depends on legacy GCode types and will
 * be wired up once those are ported to GrblPilot.Core.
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
using GrblPilot.Core.Diagnostics;

namespace GrblPilot.UI.Features.Wizards;

/// <summary>
/// Holds drag knife tool parameters and exposes an Apply
/// command placeholder. The full GCode poly-line transform
/// will be implemented once legacy token types are ported.
/// </summary>
public partial class DragKnifeViewModel : ObservableObject
{
    private readonly IDiagnosticsService _diagnostics;

    public DragKnifeViewModel(IDiagnosticsService diagnostics)
    {
        _diagnostics = diagnostics;
    }

    // ── Knife parameters ───────────────────────────────

    /// <summary>Offset from the tip of the drag knife to its centre (mm).</summary>
    [ObservableProperty]
    private double _knifeTipOffset = 1.5;

    /// <summary>Cutting depth (negative Z, mm).</summary>
    [ObservableProperty]
    private double _cutDepth = -1.0;

    /// <summary>Minimum angle change (degrees) that triggers a swivel move.</summary>
    [ObservableProperty]
    private double _swivelAngle = 20.0;

    /// <summary>Minimum dent length for a swivel (mm).</summary>
    [ObservableProperty]
    private double _dentLength = 0.02;

    /// <summary>Angle to retract the knife at the end of a cut (degrees).</summary>
    [ObservableProperty]
    private double _retractAngle = 40.0;

    /// <summary>Retract depth (negative Z, mm).</summary>
    [ObservableProperty]
    private double _retractDepth = -0.05;

    /// <summary>Whether retract-on-end is enabled.</summary>
    [ObservableProperty]
    private bool _retractEnable;

    // ── Commands ───────────────────────────────────────

    /// <summary>
    /// Placeholder apply command. The real implementation requires
    /// the GCode token model from the legacy CNC.GCode namespace.
    /// Once ported, this will perform the poly-line drag knife transform.
    /// </summary>
    [RelayCommand]
    private void Apply()
    {
        _diagnostics.LogTrace(
            "Drag knife Apply triggered (placeholder). " +
            $"Offset={KnifeTipOffset:F3} Depth={CutDepth:F3} " +
            $"Swivel={SwivelAngle:F1}° Dent={DentLength:F3} " +
            $"Retract={RetractAngle:F1}° RetractDepth={RetractDepth:F3} " +
            $"RetractEnable={RetractEnable}");
    }
}
