/*
 * ViewerProjection.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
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

using System.Numerics;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// One camera's projection into one viewport: the view matrix and the two scale factors, taken once
/// so that a whole toolpath can be projected with them.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ViewerCamera.Project"/> is the call for a point or two. It cannot be used inside a loop
/// over a program, because it rebuilds the view matrix on every call — and building it means the
/// trigonometry of an orbit camera (position, forward and up all derive from yaw, pitch and
/// distance). Measured (2026-10-07, 1200x800 viewport): projecting 200,000 segments took 18.6 ms a
/// frame that way and 2.3 ms through this type, with byte-identical output. That walk is what a
/// frame costs when the camera is zoomed into a detail and almost nothing is drawn, so the frame
/// stays slow exactly where it looks like there is nothing left to draw.
/// </para>
/// <para>
/// This is a snapshot, not a view onto the camera: moving the camera afterwards does not change where
/// the points already in hand land. Nothing here holds the camera.
/// </para>
/// </remarks>
public readonly struct ViewerProjection
{
    /// <summary>Distance in front of the camera below which geometry is discarded.</summary>
    private const double NearPlane = 1e-4d;

    private readonly Matrix4x4 _view;
    private readonly ViewportSize _viewport;

    /// <summary>Vertical half-height of the view at the target plane, in machine units.</summary>
    private readonly double _halfHeightAtTarget;

    private readonly double _tanHalfFieldOfView;
    private readonly bool _orthographic;

    /// <summary>
    /// A projection of the given camera state. Built by
    /// <see cref="ViewerCamera.CreateProjection"/> — the camera is what knows how to derive these.
    /// </summary>
    internal ViewerProjection(Matrix4x4 view, bool orthographic, double halfHeightAtTarget,
                              double tanHalfFieldOfView, ViewportSize viewport)
    {
        _view = view;
        _orthographic = orthographic;
        _halfHeightAtTarget = halfHeightAtTarget;
        _tanHalfFieldOfView = tanHalfFieldOfView;
        _viewport = viewport;
    }

    /// <summary>
    /// Project a machine-coordinate point onto the viewport.
    /// </summary>
    /// <param name="world">Point in machine coordinates.</param>
    /// <param name="screen">Pixel position; X right, Y down, origin at the top-left corner.</param>
    /// <param name="depth">Distance from the camera in machine units.</param>
    /// <returns><c>false</c> when the point is behind the near plane and must not be drawn.</returns>
    public bool Project(Vector3 world, out Vector2 screen, out double depth)
    {
        screen = default;
        depth = 0d;

        if (_viewport.IsEmpty)
            return false;

        Vector3 viewSpace = Vector3.Transform(world, _view);
        double distanceToCamera = -viewSpace.Z;

        if (distanceToCamera <= NearPlane)
            return false;

        // Orthographic scale is fixed at the target plane; perspective scales with depth. Both use the
        // same half-height, so toggling the projection keeps the part the same apparent size.
        double halfHeight = _orthographic
            ? _halfHeightAtTarget
            : distanceToCamera * _tanHalfFieldOfView;

        double ndcX = viewSpace.X / (halfHeight * _viewport.Aspect);
        double ndcY = viewSpace.Y / halfHeight;

        screen = new Vector2(
            (float)((ndcX * 0.5d + 0.5d) * _viewport.Width),
            (float)((0.5d - ndcY * 0.5d) * _viewport.Height));

        depth = distanceToCamera;

        return true;
    }
}
