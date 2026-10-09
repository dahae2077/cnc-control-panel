/*
 * GCodeViewerConfigViewModel.cs - part of ioSender UI library
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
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
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.GCode.Viewer;

using GrblPilot.UI.Features.AppConfig;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// ViewModel that wraps <see cref="IGCodeViewerConfig"/> for the
/// configuration panel in the 3D GCode viewer.
/// </summary>
/// <remarks>
/// The viewer's colours are not among the settings this panel persists: the theme decides them
/// (<see cref="GCodeViewerPalette"/>, applied by <see cref="GCodeViewerViewModel"/>), so a stored
/// colour would only fight the theme.
/// </remarks>
public partial class GCodeViewerConfigViewModel : ObservableObject
{
    /// <summary>Section these settings live in.</summary>
    private const string Section = "GCodeViewer";

    private readonly IGCodeViewerConfig _config;
    private readonly IAppConfigService _appConfig;

    public GCodeViewerConfigViewModel(IGCodeViewerConfig config, IAppConfigService appConfig)
    {
        _config = config;
        _appConfig = appConfig;

        LoadFromStorage();

        // The panel and the renderer change the same object; saving from the change event keeps
        // one place responsible for persistence.
        _config.PropertyChanged += (_, _) => SaveToStorage();
    }

    /// <summary>Restore the settings the user last chose.</summary>
    private void LoadFromStorage()
    {
        _config.IsEnabled = _appConfig.GetBool(Section, nameof(_config.IsEnabled), _config.IsEnabled);
        _config.ArcResolution = _appConfig.GetDouble(Section, nameof(_config.ArcResolution), _config.ArcResolution);
        _config.MinDistance = _appConfig.GetDouble(Section, nameof(_config.MinDistance), _config.MinDistance);
        _config.ToolDiameter = _appConfig.GetDouble(Section, nameof(_config.ToolDiameter), _config.ToolDiameter);
        _config.ShowGrid = _appConfig.GetBool(Section, nameof(_config.ShowGrid), _config.ShowGrid);
        _config.ShowAxes = _appConfig.GetBool(Section, nameof(_config.ShowAxes), _config.ShowAxes);
        _config.ShowBoundingBox = _appConfig.GetBool(Section, nameof(_config.ShowBoundingBox), _config.ShowBoundingBox);
        _config.ShowWorkEnvelope = _appConfig.GetBool(Section, nameof(_config.ShowWorkEnvelope), _config.ShowWorkEnvelope);
        _config.ShowViewCube = _appConfig.GetBool(Section, nameof(_config.ShowViewCube), _config.ShowViewCube);
        _config.ShowCoordinateSystem = _appConfig.GetBool(Section, nameof(_config.ShowCoordinateSystem), _config.ShowCoordinateSystem);
        _config.ShowTextOverlay = _appConfig.GetBool(Section, nameof(_config.ShowTextOverlay), _config.ShowTextOverlay);
        _config.ShowMeasurement = _appConfig.GetBool(Section, nameof(_config.ShowMeasurement), _config.ShowMeasurement);
        _config.MeasureMode = (ViewerMeasureMode)_appConfig.GetInt(
            Section, nameof(_config.MeasureMode), (int)_config.MeasureMode);
        _config.PlaybackSpeed = _appConfig.GetDouble(Section, nameof(_config.PlaybackSpeed), _config.PlaybackSpeed);
        _config.SliceEnabled = _appConfig.GetBool(Section, nameof(_config.SliceEnabled), _config.SliceEnabled);
        _config.SliceAxis = _appConfig.GetInt(Section, nameof(_config.SliceAxis), _config.SliceAxis);
        _config.SlicePosition = _appConfig.GetDouble(Section, nameof(_config.SlicePosition), _config.SlicePosition);
        _config.SliceKeepAbove = _appConfig.GetBool(Section, nameof(_config.SliceKeepAbove), _config.SliceKeepAbove);
        _config.RenderExecuted = _appConfig.GetBool(Section, nameof(_config.RenderExecuted), _config.RenderExecuted);
        _config.ToolAutoScale = _appConfig.GetBool(Section, nameof(_config.ToolAutoScale), _config.ToolAutoScale);
        _config.ViewMode = _appConfig.GetInt(Section, nameof(_config.ViewMode), _config.ViewMode);
        _config.ToolVisualizer = _appConfig.GetInt(Section, nameof(_config.ToolVisualizer), _config.ToolVisualizer);

        _config.CameraPosX = _appConfig.GetDouble(Section, nameof(_config.CameraPosX), _config.CameraPosX);
        _config.CameraPosY = _appConfig.GetDouble(Section, nameof(_config.CameraPosY), _config.CameraPosY);
        _config.CameraPosZ = _appConfig.GetDouble(Section, nameof(_config.CameraPosZ), _config.CameraPosZ);
        _config.CameraLookDirX = _appConfig.GetDouble(Section, nameof(_config.CameraLookDirX), _config.CameraLookDirX);
        _config.CameraLookDirY = _appConfig.GetDouble(Section, nameof(_config.CameraLookDirY), _config.CameraLookDirY);
        _config.CameraLookDirZ = _appConfig.GetDouble(Section, nameof(_config.CameraLookDirZ), _config.CameraLookDirZ);
        _config.CameraUpDirX = _appConfig.GetDouble(Section, nameof(_config.CameraUpDirX), _config.CameraUpDirX);
        _config.CameraUpDirY = _appConfig.GetDouble(Section, nameof(_config.CameraUpDirY), _config.CameraUpDirY);
        _config.CameraUpDirZ = _appConfig.GetDouble(Section, nameof(_config.CameraUpDirZ), _config.CameraUpDirZ);
    }

    /// <summary>Store the current settings.</summary>
    private void SaveToStorage()
    {
        _appConfig.SetBool(Section, nameof(_config.IsEnabled), _config.IsEnabled);
        _appConfig.SetDouble(Section, nameof(_config.ArcResolution), _config.ArcResolution);
        _appConfig.SetDouble(Section, nameof(_config.MinDistance), _config.MinDistance);
        _appConfig.SetDouble(Section, nameof(_config.ToolDiameter), _config.ToolDiameter);
        _appConfig.SetBool(Section, nameof(_config.ShowGrid), _config.ShowGrid);
        _appConfig.SetBool(Section, nameof(_config.ShowAxes), _config.ShowAxes);
        _appConfig.SetBool(Section, nameof(_config.ShowBoundingBox), _config.ShowBoundingBox);
        _appConfig.SetBool(Section, nameof(_config.ShowWorkEnvelope), _config.ShowWorkEnvelope);
        _appConfig.SetBool(Section, nameof(_config.ShowViewCube), _config.ShowViewCube);
        _appConfig.SetBool(Section, nameof(_config.ShowCoordinateSystem), _config.ShowCoordinateSystem);
        _appConfig.SetBool(Section, nameof(_config.ShowTextOverlay), _config.ShowTextOverlay);
        _appConfig.SetBool(Section, nameof(_config.ShowMeasurement), _config.ShowMeasurement);
        _appConfig.SetInt(Section, nameof(_config.MeasureMode), (int)_config.MeasureMode);
        _appConfig.SetBool(Section, nameof(_config.SliceEnabled), _config.SliceEnabled);
        _appConfig.SetInt(Section, nameof(_config.SliceAxis), _config.SliceAxis);
        _appConfig.SetDouble(Section, nameof(_config.SlicePosition), _config.SlicePosition);
        _appConfig.SetBool(Section, nameof(_config.SliceKeepAbove), _config.SliceKeepAbove);
        _appConfig.SetBool(Section, nameof(_config.RenderExecuted), _config.RenderExecuted);
        _appConfig.SetBool(Section, nameof(_config.ToolAutoScale), _config.ToolAutoScale);
        _appConfig.SetInt(Section, nameof(_config.ViewMode), _config.ViewMode);
        _appConfig.SetInt(Section, nameof(_config.ToolVisualizer), _config.ToolVisualizer);

        _appConfig.SetDouble(Section, nameof(_config.CameraPosX), _config.CameraPosX);
        _appConfig.SetDouble(Section, nameof(_config.CameraPosY), _config.CameraPosY);
        _appConfig.SetDouble(Section, nameof(_config.CameraPosZ), _config.CameraPosZ);
        _appConfig.SetDouble(Section, nameof(_config.CameraLookDirX), _config.CameraLookDirX);
        _appConfig.SetDouble(Section, nameof(_config.CameraLookDirY), _config.CameraLookDirY);
        _appConfig.SetDouble(Section, nameof(_config.CameraLookDirZ), _config.CameraLookDirZ);
        _appConfig.SetDouble(Section, nameof(_config.CameraUpDirX), _config.CameraUpDirX);
        _appConfig.SetDouble(Section, nameof(_config.CameraUpDirY), _config.CameraUpDirY);
        _appConfig.SetDouble(Section, nameof(_config.CameraUpDirZ), _config.CameraUpDirZ);

        _appConfig.Save();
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

    public ViewerMeasureMode MeasureMode
    {
        get => _config.MeasureMode;
        set => _config.MeasureMode = value;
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
