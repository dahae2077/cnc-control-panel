/*
 * GCodeWrapViewModel.cs - part of ioSender UI library
 *
 * ViewModel for GCode wrap (cylindrical mapping) dialog.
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
/// ViewModel for the GCode wrap (cylindrical mapping) dialog.
/// Wraps a flat GCode toolpath around a cylinder of a given diameter.
/// </summary>
public partial class GCodeWrapViewModel : ObservableObject
{
    public class WrapAxisItem
    {
        public int AxisId { get; }
        public string Name { get; }

        public WrapAxisItem(int axisId, string name)
        {
            AxisId = axisId;
            Name = name;
        }

        public override string ToString() => Name;
    }

    public GCodeWrapViewModel()
    {
        SourceAxes.Add(new WrapAxisItem(0, "X-axis"));
        SourceAxes.Add(new WrapAxisItem(1, "Y-axis"));
        TargetAxes.Add(new WrapAxisItem(3, "A-axis"));
        TargetAxes.Add(new WrapAxisItem(4, "B-axis"));
    }

    [ObservableProperty]
    private double _diameter = 50.0;

    [ObservableProperty]
    private bool _z0AtCenter;

    [ObservableProperty]
    private int _sourceAxis;

    public ObservableCollection<WrapAxisItem> SourceAxes { get; } = new();

    [ObservableProperty]
    private int _targetAxis = 3;

    public ObservableCollection<WrapAxisItem> TargetAxes { get; } = new();

    /// <summary>
    /// Applies the wrap transform to the loaded GCode.
    /// Placeholder — full implementation requires legacy GCode types.
    /// </summary>
    [RelayCommand]
    private void Apply()
    {
        // TODO: Implement cylindrical mapping when GCode transform infrastructure is ported
    }

    [RelayCommand]
    private void Cancel()
    {
        // Dialog will close via DialogResult
    }
}
