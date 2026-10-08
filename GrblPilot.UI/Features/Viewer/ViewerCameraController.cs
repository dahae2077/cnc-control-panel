/*
 * ViewerCameraController.cs - part of ioSender UI library
 *
 * The camera the toolpath view projects with, the standard views and the saved one, and the surface it
 * is measured against.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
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

using System.Numerics;
using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// Where the operator is looking from: the camera, the viewport it is measured against, the standard
/// views, and the view that is kept in the settings.
/// </summary>
/// <remarks>
/// The camera itself is Core's (<see cref="ViewerCamera"/>); what lives here is everything the viewer
/// does <em>to</em> it and everything it needs in order to do it — the pane size a drag is measured
/// against, and the settings a saved view is written to. Changing the camera's lock (a drag out of a
/// plane view) is written back to the settings here rather than in the view: the camera is the one that
/// knows, and the configuration must not keep claiming a lock the operator has already turned out of.
/// </remarks>
internal sealed partial class ViewerCameraController : ObservableObject
{
    private readonly IGCodeViewerConfig _config;

    public ViewerCameraController(IGCodeViewerConfig config)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));

        Camera = new ViewerCamera { MinDistance = config.MinDistance };
    }

    /// <summary>Camera the view projects with.</summary>
    public ViewerCamera Camera { get; }

    /// <summary>Render surface size, or empty until the view has been laid out.</summary>
    public ViewportSize Viewport { get; private set; }

    /// <summary>True once a view has been saved, so <see cref="Restore"/> has something to put back.</summary>
    [ObservableProperty]
    private bool _canRestoreView;

    /// <summary>
    /// Tell the camera how big the surface is. Fitting needs the aspect ratio, and only the view knows it.
    /// </summary>
    public void SetViewport(ViewportSize viewport) => Viewport = viewport;

    /// <summary>Frame <paramref name="bounds"/> in the viewport, or leave the camera alone without one.</summary>
    public void FitToBox(GcodeBoundingBox bounds)
    {
        ArgumentNullException.ThrowIfNull(bounds);

        if (Viewport.IsEmpty)
            return;

        Camera.FitToBox(bounds, Viewport);
    }

    /// <summary>Snap the camera to one of the plane views (see <see cref="ViewerCamera.Mode3D"/>).</summary>
    /// <remarks>
    /// Kept for callers that have the mode as a value (the view cube works out which side was clicked).
    /// The toolbar has one button per view instead: XAML hands a command parameter over as a
    /// <em>string</em>, and passing that to a command that takes an int left all four buttons failing to
    /// bind — and therefore dead.
    /// </remarks>
    public void SetViewMode(int viewMode)
    {
        Camera.SetViewMode(viewMode);
        _config.ViewMode = Camera.ViewMode;
    }

    /// <summary>Store the current camera in the viewer settings.</summary>
    public void Save()
    {
        Vector3 position = Camera.Position;
        Vector3 look = Camera.LookDirection;
        Vector3 up = Camera.UpDirection;

        _config.CameraPosX = position.X;
        _config.CameraPosY = position.Y;
        _config.CameraPosZ = position.Z;

        _config.CameraLookDirX = look.X;
        _config.CameraLookDirY = look.Y;
        _config.CameraLookDirZ = look.Z;

        _config.CameraUpDirX = up.X;
        _config.CameraUpDirY = up.Y;
        _config.CameraUpDirZ = up.Z;

        _config.ViewMode = Camera.ViewMode;
        CanRestoreView = true;
    }

    /// <summary>Put the camera back where <see cref="Save"/> left it.</summary>
    public void Restore()
    {
        if (!CanRestoreView)
            return;

        Camera.SetView(
            new Vector3((float)_config.CameraPosX, (float)_config.CameraPosY, (float)_config.CameraPosZ),
            new Vector3((float)_config.CameraLookDirX, (float)_config.CameraLookDirY, (float)_config.CameraLookDirZ),
            new Vector3((float)_config.CameraUpDirX, (float)_config.CameraUpDirY, (float)_config.CameraUpDirZ),
            _config.ViewMode);
    }

    /// <summary>
    /// Apply one frame of a navigation drag from the viewport (see <see cref="ViewerNavigation"/>).
    /// </summary>
    /// <param name="drag">Gesture the drag is.</param>
    /// <param name="dxPixels">Pointer movement since the previous frame, in pixels.</param>
    /// <param name="dyPixels">Pointer movement since the previous frame, in pixels.</param>
    public void Navigate(ViewerDrag drag, double dxPixels, double dyPixels)
    {
        ViewerNavigation.Apply(Camera, drag, dxPixels, dyPixels, Viewport);

        if (_config.ViewMode != Camera.ViewMode)
            _config.ViewMode = Camera.ViewMode;
    }

    /// <summary>
    /// Zoom by mouse-wheel notches about the pointer, so the detail under it stays under it
    /// (see <see cref="ViewerCamera.ZoomAt"/>).
    /// </summary>
    /// <param name="notches">Wheel notches; positive zooms in.</param>
    /// <param name="screen">Pointer position in pixels, from the top left corner of the viewport.</param>
    public void ZoomAtPointer(double notches, Vector2 screen) =>
        Camera.ZoomAt(notches, screen, Viewport);
}
