/*
 * GCodeRotateViewModel.cs - part of ioSender UI library
 *
 * ViewModel for the GCode rotation dialog.
 * Allows the user to specify an angle and origin anchor
 * for rotating loaded GCode geometry.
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

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Machine;

namespace GrblPilot.UI.Features.Converters;

/// <summary>
/// ViewModel for the GCode rotation dialog.
/// Lets the user specify a rotation angle and origin anchor point.
/// </summary>
public partial class GCodeRotateViewModel : ObservableObject
{
    // ── Observable properties ───────────────────────────

    /// <summary>Rotation angle in degrees (counter-clockwise).</summary>
    [ObservableProperty]
    private double _angle;

    /// <summary>Origin anchor point for the rotation.</summary>
    [ObservableProperty]
    private OriginType _origin = OriginType.None;

    // ── ComboBox items source ────────────────────────────

    /// <summary>Available origin types for the ComboBox.</summary>
    public ObservableCollection<OriginType> OriginTypes { get; } = new()
    {
        OriginType.None,
        OriginType.A,
        OriginType.B,
        OriginType.C,
        OriginType.D,
        OriginType.Center,
        OriginType.AB,
        OriginType.AD,
        OriginType.CB,
        OriginType.CD
    };

    // ── Dialog result ────────────────────────────────────

    /// <summary>
    /// Invoked when the dialog closes.
    /// Parameter: true = OK (confirmed), false = Cancel.
    /// </summary>
    public Action<bool>? CloseAction { get; set; }

    // ── Commands ─────────────────────────────────────────

    /// <summary>
    /// Apply the rotation to the loaded GCode and close.
    /// </summary>
    [RelayCommand]
    private void Apply()
    {
        // TODO: Wire to GCode rotation service when implemented
        CloseAction?.Invoke(true);
    }

    /// <summary>
    /// Cancel the dialog without applying changes.
    /// </summary>
    [RelayCommand]
    private void Cancel()
    {
        CloseAction?.Invoke(false);
    }
}
