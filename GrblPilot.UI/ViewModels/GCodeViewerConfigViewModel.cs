/*
 * GCodeViewerConfigViewModel.cs - part of ioSender UI library
 *
 * v0.01 / 2025-06-21 / Io Engineering (Terje Io)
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
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.UI.ViewModels;

/// <summary>
/// ViewModel that wraps <see cref="IGCodeViewerConfig"/> for the
/// configuration panel in the 3D GCode viewer.
/// </summary>
public partial class GCodeViewerConfigViewModel : ObservableObject
{
    private readonly IGCodeViewerConfig _config;

    public GCodeViewerConfigViewModel(IGCodeViewerConfig config)
    {
        _config = config;
    }

    // ── Delegated properties ──

    public bool IsEnabled
    {
        get => _config.IsEnabled;
        set => _config.IsEnabled = value;
    }

    public double ArcResolution
    {
        get => _config.ArcResolution;
        set
        {
            if (_config.ArcResolution != value)
                _config.ArcResolution = value;
        }
    }

    public double MinDistance
    {
        get => _config.MinDistance;
        set => _config.MinDistance = value;
    }

    public double ToolDiameter
    {
        get => _config.ToolDiameter;
        set => _config.ToolDiameter = value;
    }

    public bool ShowGrid
    {
        get => _config.ShowGrid;
        set => _config.ShowGrid = value;
    }

    public bool ShowAxes
    {
        get => _config.ShowAxes;
        set => _config.ShowAxes = value;
    }

    public bool ShowBoundingBox
    {
        get => _config.ShowBoundingBox;
        set => _config.ShowBoundingBox = value;
    }

    public bool ShowWorkEnvelope
    {
        get => _config.ShowWorkEnvelope;
        set => _config.ShowWorkEnvelope = value;
    }

    public bool ShowViewCube
    {
        get => _config.ShowViewCube;
        set => _config.ShowViewCube = value;
    }

    public bool ShowCoordinateSystem
    {
        get => _config.ShowCoordinateSystem;
        set => _config.ShowCoordinateSystem = value;
    }

    public bool ShowTextOverlay
    {
        get => _config.ShowTextOverlay;
        set => _config.ShowTextOverlay = value;
    }

    public bool BlackBackground
    {
        get => _config.BlackBackground;
        set => _config.BlackBackground = value;
    }

    public bool ToolAutoScale
    {
        get => _config.ToolAutoScale;
        set => _config.ToolAutoScale = value;
    }

    public uint CutMotionColor
    {
        get => _config.CutMotionColor;
        set => _config.CutMotionColor = value;
    }

    public uint RapidMotionColor
    {
        get => _config.RapidMotionColor;
        set => _config.RapidMotionColor = value;
    }

    public uint RetractMotionColor
    {
        get => _config.RetractMotionColor;
        set => _config.RetractMotionColor = value;
    }

    public uint ToolOriginColor
    {
        get => _config.ToolOriginColor;
        set => _config.ToolOriginColor = value;
    }

    public uint GridColor
    {
        get => _config.GridColor;
        set => _config.GridColor = value;
    }

    public uint HighlightColor
    {
        get => _config.HighlightColor;
        set => _config.HighlightColor = value;
    }

    public int ViewMode
    {
        get => _config.ViewMode;
        set => _config.ViewMode = value;
    }

    public int ToolVisualizer
    {
        get => _config.ToolVisualizer;
        set => _config.ToolVisualizer = value;
    }
}
