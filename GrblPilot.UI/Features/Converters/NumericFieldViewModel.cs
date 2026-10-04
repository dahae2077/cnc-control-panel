/*
 * NumericFieldViewModel.cs - part of ioSender UI library
 *
 * ViewModel for a numeric input field with label, formatted value display,
 * and unit suffix.  Supports clear-to-NaN.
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
/// Numeric input field with label, optional unit, tooltip, and read-only support.
/// <see cref="DisplayText"/> is a computed property that formats <see cref="Value"/>
/// using <see cref="Format"/>; it returns an empty string when Value is NaN.
/// </summary>
public partial class NumericFieldViewModel : ObservableObject
{
    /// <summary>The numeric value.  Default is <see cref="double.NaN"/> (displayed as empty).</summary>
    [ObservableProperty]
    private double _value = double.NaN;

    /// <summary>.NET numeric format string, e.g. "F3", "F4", "0.000".  Default "F3".</summary>
    [ObservableProperty]
    private string _format = "F3";

    /// <summary>Label shown to the left of the text box.</summary>
    [ObservableProperty]
    private string _label = "Label:";

    /// <summary>Unit suffix shown to the right of the text box (e.g. "mm", "inch").</summary>
    [ObservableProperty]
    private string _unit = "mm";

    /// <summary>Optional tooltip shown on hover.  Empty = no tooltip.</summary>
    [ObservableProperty]
    private string _tooltip2 = "";

    /// <summary>When true the text box is read-only.</summary>
    [ObservableProperty]
    private bool _isReadOnly;

    /// <summary>
    /// Formats <see cref="Value"/> with <see cref="Format"/>.
    /// Returns an empty string when Value is <see cref="double.NaN"/>.
    /// </summary>
    public string DisplayText =>
        double.IsNaN(Value) ? string.Empty : Value.ToString(Format);

    /// <summary>Clears the value to NaN.</summary>
    [RelayCommand]
    private void Clear()
    {
        Value = double.NaN;
    }

    /// <summary>
    /// Called by the partial generator whenever <see cref="Value"/> or <see cref="Format"/> changes,
    /// so that <see cref="DisplayText"/> updates on the UI.
    /// </summary>
    partial void OnValueChanged(double value) => OnPropertyChanged(nameof(DisplayText));
    partial void OnFormatChanged(string value) => OnPropertyChanged(nameof(DisplayText));
}
