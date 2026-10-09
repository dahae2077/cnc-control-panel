/*
 * GCodeViewerConfig.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-21 / Io Engineering (Terje Io)
 */

/*
BSD 3-Clause License

Copyright (c) 2017-2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using CommunityToolkit.Mvvm.ComponentModel;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// Default implementation of <see cref="IGCodeViewerConfig"/>.
/// All properties are observable for MVVM binding.
/// </summary>
public partial class GCodeViewerConfig : ObservableObject, IGCodeViewerConfig
{
    /// <summary>
    /// Default arc/spline resolution: a chord tolerance of 0.01 mm (see
    /// <see cref="IGCodeViewerConfig.ArcResolution"/>).
    /// </summary>
    /// <remarks>
    /// A chord tolerance rather than a point count because it is scale independent: a
    /// "points per circle" value low enough to be cheap on a small arc turns a large one into
    /// a visible polygon.
    /// </remarks>
    public const double DefaultArcResolution = 0.01d;

    // ── View options ──
    [ObservableProperty]
    private bool _isEnabled = true;

    [ObservableProperty]
    private double _arcResolution = DefaultArcResolution;

    [ObservableProperty]
    private double _minDistance = 0.05;

    [ObservableProperty]
    private double _toolDiameter = 3.0;

    [ObservableProperty]
    private bool _showGrid = true;

    [ObservableProperty]
    private bool _showAxes = true;

    [ObservableProperty]
    private bool _showBoundingBox;

    [ObservableProperty]
    private bool _showWorkEnvelope;

    [ObservableProperty]
    private bool _showViewCube = true;

    [ObservableProperty]
    private bool _showCoordinateSystem;

    [ObservableProperty]
    private bool _showTextOverlay;

    [ObservableProperty]
    private bool _showMeasurement;

    [ObservableProperty]
    private ViewerMeasureMode _measureMode = ViewerMeasureMode.Distance;

    /// <summary>How many times real time the simulation clock runs at when a program is played through.</summary>
    [ObservableProperty]
    private double _playbackSpeed = 1.0;

    /// <summary>True while the toolpath is cut by a plane and only one side of it is drawn.</summary>
    [ObservableProperty]
    private bool _sliceEnabled;

    /// <summary>Axis the slice plane cuts across: 0 = X, 1 = Y, 2 = Z. Z by default — the usual case.</summary>
    [ObservableProperty]
    private int _sliceAxis = 2;

    /// <summary>Where the slice plane stands, in machine coordinates on <see cref="SliceAxis"/>.</summary>
    [ObservableProperty]
    private double _slicePosition;

    /// <summary>True while what is kept is the part above the plane; false keeps the part below it.</summary>
    [ObservableProperty]
    private bool _sliceKeepAbove;

    [ObservableProperty]
    private bool _renderExecuted;

    [ObservableProperty]
    private bool _blackBackground;

    [ObservableProperty]
    private bool _toolAutoScale = true;

    // ── Colors (ARGB uint: 0xAARRGGBB) ──
    private uint _cutMotionColor = 0xFFFF0000;     // Red
    private uint _rapidMotionColor = 0xFFFFB6C1;   // LightPink
    private uint _retractMotionColor = 0xFF008000; // Green
    private uint _toolOriginColor = 0xFF008000;    // Green
    private uint _gridColor = 0xFF808080;          // Gray
    private uint _highlightColor = 0xFFDC143C;     // Crimson
    private uint _overrunColor = 0xFFFF3B30;       // Alarm red

    public uint CutMotionColor
    {
        get => _cutMotionColor;
        set => SetProperty(ref _cutMotionColor, value);
    }

    public uint RapidMotionColor
    {
        get => _rapidMotionColor;
        set => SetProperty(ref _rapidMotionColor, value);
    }

    public uint RetractMotionColor
    {
        get => _retractMotionColor;
        set => SetProperty(ref _retractMotionColor, value);
    }

    public uint ToolOriginColor
    {
        get => _toolOriginColor;
        set => SetProperty(ref _toolOriginColor, value);
    }

    public uint GridColor
    {
        get => _gridColor;
        set => SetProperty(ref _gridColor, value);
    }

    public uint HighlightColor
    {
        get => _highlightColor;
        set => SetProperty(ref _highlightColor, value);
    }

    public uint OverrunMotionColor
    {
        get => _overrunColor;
        set => SetProperty(ref _overrunColor, value);
    }

    // ── Render mode ──
    [ObservableProperty]
    private int _viewMode;    // 0=3D, 1=XY, 2=XZ, 3=YZ

    [ObservableProperty]
    private int _toolVisualizer = 1;  // 0=None, 1=Cone, 2=Crosshair

    // ── Camera state ──
    [ObservableProperty]
    private double _cameraPosX = 10.0;
    [ObservableProperty]
    private double _cameraPosY = 10.0;
    [ObservableProperty]
    private double _cameraPosZ = 10.0;
    [ObservableProperty]
    private double _cameraLookDirX = -1.0;
    [ObservableProperty]
    private double _cameraLookDirY = -1.0;
    [ObservableProperty]
    private double _cameraLookDirZ = -1.0;
    [ObservableProperty]
    private double _cameraUpDirX;
    [ObservableProperty]
    private double _cameraUpDirY = 1.0;
    [ObservableProperty]
    private double _cameraUpDirZ;
}
