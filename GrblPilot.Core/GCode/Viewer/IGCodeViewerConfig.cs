/*
 * IGCodeViewerConfig.cs - part of ioSender Core library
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

using System.ComponentModel;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// Viewer configuration contract consumed by ViewModels and renderers.
/// The implementation may be persisted as JSON or user settings.
/// </summary>
/// <remarks>
/// Observable: the renderer redraws when a colour or a toggle changes, and the settings panel
/// binds straight to these properties.
/// </remarks>
public interface IGCodeViewerConfig : INotifyPropertyChanged
{
    // ── View options ──
    bool IsEnabled { get; set; }

    /// <summary>
    /// How finely arcs and splines are subdivided. Above 1 the value is points per full
    /// circle; 1 or below it is a chord tolerance in program units.
    /// </summary>
    double ArcResolution { get; set; }

    double MinDistance { get; set; }
    double ToolDiameter { get; set; }
    bool ShowGrid { get; set; }
    bool ShowAxes { get; set; }
    bool ShowBoundingBox { get; set; }
    bool ShowWorkEnvelope { get; set; }
    bool ShowViewCube { get; set; }
    bool ShowCoordinateSystem { get; set; }
    bool ShowTextOverlay { get; set; }

    /// <summary>
    /// True while the pointer readout and the two-point measurement are on: the point of the path
    /// under the cursor is shown beside it, and a click takes it as a measurement point.
    /// </summary>
    bool ShowMeasurement { get; set; }

    /// <summary>
    /// Shape the measurement tool takes: the distance between two points, or the angle at the middle of
    /// three (see <see cref="ViewerMeasureMode"/>).
    /// </summary>
    ViewerMeasureMode MeasureMode { get; set; }

    // ── Playback ──

    /// <summary>
    /// How many times real time the simulation clock runs at when the loaded program is played through the
    /// viewport (see the viewer's playback).
    /// </summary>
    double PlaybackSpeed { get; set; }

    // ── Slice ──

    /// <summary>
    /// True while only the part of the toolpath on one side of a plane is drawn — which is what lets the
    /// operator read what a step hides.
    /// </summary>
    bool SliceEnabled { get; set; }

    /// <summary>Axis the slice plane cuts across: 0 = X, 1 = Y, 2 = Z.</summary>
    int SliceAxis { get; set; }

    /// <summary>Where the slice plane stands, in machine coordinates on <see cref="SliceAxis"/>.</summary>
    double SlicePosition { get; set; }

    /// <summary>True while what is kept is the part above the plane; false keeps the part below it.</summary>
    bool SliceKeepAbove { get; set; }

    bool RenderExecuted { get; set; }
    bool BlackBackground { get; set; }
    bool ToolAutoScale { get; set; }

    // ── Colors (platform-neutral: stored as hex string or ARGB uint) ──
    uint CutMotionColor { get; set; }
    uint RapidMotionColor { get; set; }
    uint RetractMotionColor { get; set; }
    uint ToolOriginColor { get; set; }
    uint GridColor { get; set; }
    uint HighlightColor { get; set; }

    /// <summary>Colour of the moves that leave the machine's travel (see <see cref="TravelLimits"/>).</summary>
    uint OverrunMotionColor { get; set; }

    // ── Render mode ──
    /// <summary>0 = 3D, 1 = XY plane, 2 = XZ plane, 3 = YZ plane.</summary>
    int ViewMode { get; set; }

    /// <summary>0 = None, 1 = Cone, 2 = Crosshair.</summary>
    int ToolVisualizer { get; set; }

    // ── Camera state (serialisable) ──
    double CameraPosX { get; set; }
    double CameraPosY { get; set; }
    double CameraPosZ { get; set; }
    double CameraLookDirX { get; set; }
    double CameraLookDirY { get; set; }
    double CameraLookDirZ { get; set; }
    double CameraUpDirX { get; set; }
    double CameraUpDirY { get; set; }
    double CameraUpDirZ { get; set; }
}
