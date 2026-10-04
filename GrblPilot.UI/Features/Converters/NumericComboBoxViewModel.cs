/*
 * NumericComboBoxViewModel.cs - part of ioSender UI library
 *
 * ViewModel for a combo box that selects from a list of numeric values.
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

namespace GrblPilot.UI.Features.Converters;

/// <summary>
/// Combo box that selects one value from an <see cref="ObservableCollection{T}"/> of doubles.
/// Items are displayed using <see cref="Format"/>.
/// </summary>
public partial class NumericComboBoxViewModel : ObservableObject
{
    /// <summary>Available numeric items to choose from.</summary>
    public ObservableCollection<double> Items { get; } = new();

    /// <summary>The currently selected value.</summary>
    [ObservableProperty]
    private double _selectedValue;

    /// <summary>.NET numeric format string, e.g. "F3", "F4".  Default "F3".</summary>
    [ObservableProperty]
    private string _format = "F3";

    /// <summary>
    /// Invoked when the selected item changes.
    /// Override in a subclass or bind to handle selection changes.
    /// </summary>
    [RelayCommand]
    private void SelectionChanged()
    {
        // Derived types or external handlers can react to selection changes.
    }
}
