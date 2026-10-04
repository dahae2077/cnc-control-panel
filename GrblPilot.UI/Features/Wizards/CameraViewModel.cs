/*
 * CameraViewModel.cs - part of ioSender UI library
 *
 * ViewModel for camera-assisted positioning.
 * Allows moving the machine to align a camera crosshair
 * with the spindle position.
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
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;


namespace GrblPilot.UI.Features.Wizards;

/// <summary>
/// Camera-assisted positioning ViewModel.
/// Controls camera open/close, axis offsets, and move/publish
/// operations for aligning the spindle to the camera crosshair.
/// </summary>
public partial class CameraViewModel : ObservableObject
{
    private readonly IGrblProtocol _grbl;
    private readonly IDiagnosticsService _diagnostics;

    public CameraViewModel(IGrblProtocol grbl, IDiagnosticsService diagnostics)
    {
        _grbl = grbl;
        _diagnostics = diagnostics;
    }

    // ── Camera state ───────────────────────────────────

    /// <summary>Whether a camera device is detected / available.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpen))]
    private bool _hasCamera;

    /// <summary>Whether the camera stream is currently open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpen))]
    [NotifyPropertyChangedFor(nameof(CanClose))]
    private bool _isCameraOpen;

    /// <summary>The Open button is enabled when a camera exists and is not open.</summary>
    public bool CanOpen => HasCamera && !IsCameraOpen;

    /// <summary>The Close button is enabled when the camera is open.</summary>
    public bool CanClose => IsCameraOpen;

    // ── Offsets ────────────────────────────────────────

    /// <summary>X-axis offset from camera centre to spindle (mm).</summary>
    [ObservableProperty]
    private double _xOffset;

    /// <summary>Y-axis offset from camera centre to spindle (mm).</summary>
    [ObservableProperty]
    private double _yOffset;

    // ── Movement ───────────────────────────────────────

    /// <summary>Which axis/axes the move command affects.</summary>
    [ObservableProperty]
    private CameraMoveMode _mode = CameraMoveMode.BothAxes;

    /// <summary>
    /// Guide scale factor for the camera overlay grid.
    /// Default is 10, meaning each grid square is 10 mm.
    /// </summary>
    [ObservableProperty]
    private int _guideScale = 10;

    /// <summary>Whether the Move command is currently available.</summary>
    [ObservableProperty]
    private bool _isMoveEnabled = true;

    /// <summary>
    /// When true, the Move command sends the machine to the
    /// spindle position after offsetting from the camera centre.
    /// </summary>
    [ObservableProperty]
    private bool _moveCameraToSpindlePosition;

    // ── Commands ───────────────────────────────────────

    /// <summary>Open the camera stream.</summary>
    [RelayCommand]
    private void OpenCamera()
    {
        _diagnostics.LogTrace("Camera: open requested.");
        IsCameraOpen = true;
    }

    /// <summary>Close the camera stream.</summary>
    [RelayCommand]
    private void CloseCamera()
    {
        _diagnostics.LogTrace("Camera: close requested.");
        IsCameraOpen = false;
    }

    /// <summary>
    /// Move the machine by the configured offsets to align
    /// the spindle with the camera crosshair.
    /// </summary>
    [RelayCommand]
    private async Task MoveAsync(CancellationToken ct)
    {
        double x = XOffset;
        double y = YOffset;

        string line = Mode switch
        {
            CameraMoveMode.XAxis => $"$J=G91 X{x:F3} F500",
            CameraMoveMode.YAxis => $"$J=G91 Y{y:F3} F500",
            _ => $"$J=G91 X{x:F3} Y{y:F3} F500"
        };

        _diagnostics.LogTrace($"Camera move: {line}");

        try
        {
            await _grbl.SendLineAsync(line, ct);
        }
        catch (Exception ex)
        {
            _diagnostics.LogWarning($"Camera move failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Publish the current camera offset as a work coordinate
    /// adjustment. Sends the offset values via a G92 command
    /// pending full implementation.
    /// </summary>
    [RelayCommand]
    private async Task PublishAsync(CancellationToken ct)
    {
        string line = $"G92 X{XOffset:F3} Y{YOffset:F3}";
        _diagnostics.LogTrace($"Camera publish: {line}");

        try
        {
            await _grbl.SendLineAsync(line, ct);
        }
        catch (Exception ex)
        {
            _diagnostics.LogWarning($"Camera publish failed: {ex.Message}");
        }
    }
}
