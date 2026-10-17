/*
 * ViewerCamera.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-04 / Io Engineering (Terje Io)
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
using GrblPilot.Core.GCode.Tokens;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// Orbit camera for the toolpath viewer, in machine coordinates (X right, Y away, Z up).
/// <para>
/// The camera is stored as an orbit around <see cref="Target"/> (yaw about world Z, pitch
/// above the XY plane, distance). <see cref="Position"/>, <see cref="LookDirection"/> and
/// <see cref="UpDirection"/> are derived, which is what makes an orbit camera stable: no
/// degenerate cases at the poles and no accidental roll.
/// </para>
/// <para>
/// Projection is orthographic by default and falls back to perspective from the same
/// distance, so switching modes does not change the apparent size of the part.
/// </para>
/// </summary>
public sealed class ViewerCamera
{
    /// <summary>Free 3D orientation (the user may orbit).</summary>
    public const int Mode3D = 0;

    /// <summary>Locked top view, looking down the Z axis.</summary>
    public const int ModeXY = 1;

    /// <summary>Locked front view, looking along +Y.</summary>
    public const int ModeXZ = 2;

    /// <summary>Locked right view, looking along -X.</summary>
    public const int ModeYZ = 3;

    private const double DefaultFieldOfView = 45d;
    private const double MinFieldOfView = 1d;
    private const double MaxFieldOfView = 179d;

    /// <summary>Half angle of the view cone, radians.</summary>
    private const double Quadrant = Math.PI / 2d;

    private const double DefaultDistance = 100d;
    private const double ZoomFactor = 1.1d;

    private double _fieldOfView = DefaultFieldOfView;
    private double _minDistance = 0.05d;

    public ViewerCamera()
    {
        OrbitRate = Math.PI / 900d;   // a fifth of a degree per pixel
        SetViewMode(Mode3D);
    }

    /// <summary>Point the camera orbits around, in machine coordinates.</summary>
    public Vector3 Target { get; private set; }

    /// <summary>Rotation about the world Z axis, radians. 0 places the camera on -Y.</summary>
    public double Yaw { get; private set; }

    /// <summary>Elevation above the XY plane, radians. +90° is straight above the target.</summary>
    public double Pitch { get; private set; }

    /// <summary>Distance between <see cref="Position"/> and <see cref="Target"/>.</summary>
    public double Distance { get; private set; } = DefaultDistance;

    /// <summary>Independent axis: 3D, or a locked plane view (XY / XZ / YZ).</summary>
    public int ViewMode { get; private set; } = Mode3D;

    /// <summary>True when the view is locked to a plane, so orbiting would break the semantics.</summary>
    public bool IsPlaneLocked => ViewMode != Mode3D;

    /// <summary>Vertical field of view in degrees; clamped to a usable range.</summary>
    public double FieldOfView
    {
        get => _fieldOfView;
        set => _fieldOfView = Math.Clamp(value, MinFieldOfView, MaxFieldOfView);
    }

    /// <summary>Zoom/pan floor in machine units, so the camera cannot be pushed into the part.</summary>
    public double MinDistance
    {
        get => _minDistance;
        set => _minDistance = Math.Max(1e-6d, value);
    }

    /// <summary>
    /// Radians of orbit applied per pixel of drag. It is a fifth of a degree by default: the slow,
    /// fine rotation a CAD viewer is known for, where a sweep across the pane is worth about a
    /// turn. Half a degree per pixel (which is what this started as) spins the part twice over in
    /// the same sweep and reads as jumpy rather than as a part being turned.
    /// </summary>
    private double OrbitRate { get; set; }

    /// <summary>True by default: CNC geometry is measured orthographically.</summary>
    public bool Orthographic { get; set; } = true;

    /// <summary>Camera position in machine coordinates.</summary>
    public Vector3 Position => Target + OffsetDirection * (float)Distance;

    /// <summary>Vector from the camera to <see cref="Target"/>; its length is <see cref="Distance"/>.</summary>
    public Vector3 LookDirection => -OffsetDirection * (float)Distance;

    /// <summary>Unit vector pointing along the camera's view direction.</summary>
    public Vector3 Forward => new(
        (float)(-Math.Cos(Pitch) * Math.Sin(Yaw)),
        (float)(Math.Cos(Pitch) * Math.Cos(Yaw)),
        (float)(-Math.Sin(Pitch)));

    /// <summary>Unit vector pointing right on screen.</summary>
    public Vector3 Right => new((float)Math.Cos(Yaw), (float)Math.Sin(Yaw), 0f);

    /// <summary>Unit vector pointing up on screen, perpendicular to <see cref="Forward"/>.</summary>
    public Vector3 UpDirection => Vector3.Normalize(Vector3.Cross(Right, Forward));

    /// <summary>Unit vector from <see cref="Target"/> towards the camera.</summary>
    private Vector3 OffsetDirection => new(
        (float)(Math.Cos(Pitch) * Math.Sin(Yaw)),
        (float)(-Math.Cos(Pitch) * Math.Cos(Yaw)),
        (float)Math.Sin(Pitch));

    private double HalfFieldOfView => _fieldOfView * Math.PI / 360d;

    /// <summary>
    /// Frame <paramref name="bounds"/> in the current view mode: centre the target on the
    /// box and pull back until it fits both viewport axes.
    /// </summary>
    /// <param name="bounds">Toolpath bounds in machine coordinates.</param>
    /// <param name="viewport">Render surface size; its aspect ratio scales the fit.</param>
    /// <param name="margin">Extra room around the part, 1.0 fits it exactly.</param>
    public void FitToBox(GcodeBoundingBox bounds, ViewportSize viewport, double margin = 1.15d)
    {
        ArgumentNullException.ThrowIfNull(bounds);

        if (viewport.IsEmpty)
            return;

        var target = new Vector3(
            (float)Half(bounds.Min[0], bounds.Max[0]),
            (float)Half(bounds.Min[1], bounds.Max[1]),
            (float)Half(bounds.Min[2], bounds.Max[2]));

        GetFitExtents(bounds, out double width, out double height);

        double halfHeight = Math.Max(height * 0.5d, width * 0.5d / viewport.Aspect);
        double distance = margin * halfHeight / Math.Tan(HalfFieldOfView);

        Distance = Math.Max(_minDistance, distance);
        Target = target;
    }

    /// <summary>
    /// Snap the camera to a view mode, keeping the current target and distance.
    /// </summary>
    public void SetViewMode(int viewMode)
    {
        ViewMode = NormalizeMode(viewMode);

        (Yaw, Pitch) = ViewMode switch
        {
            ModeXZ => (0d, 0d),                  // in front of the part (-Y), looking along +Y
            ModeYZ => (Quadrant, 0d),            // to the right of the part (+X), looking along -X
            _ => (0d, Quadrant)                  // above the part, looking down
        };

        // A locked plane view is what users take measurements in, so it always sits at a
        // sane working distance.
        if (Distance < _minDistance)
            Distance = _minDistance;
    }

    /// <summary>
    /// Restore an explicit orientation together with the view mode it was saved in.
    /// </summary>
    /// <remarks>
    /// Unlike <see cref="SetViewMode"/> this does not snap the orientation: the caller supplies
    /// the exact one, and the mode is only recorded so a plane view stays locked.
    /// </remarks>
    public void SetView(Vector3 position, Vector3 lookDirection, Vector3 upDirection, int viewMode)
    {
        SetView(position, lookDirection, upDirection);
        ViewMode = NormalizeMode(viewMode);
    }

    /// <summary>Clamp a view mode to one of the four supported values.</summary>
    private static int NormalizeMode(int viewMode) => viewMode switch
    {
        ModeXY => ModeXY,
        ModeXZ => ModeXZ,
        ModeYZ => ModeYZ,
        _ => Mode3D
    };

    /// <summary>
    /// Restore an explicit camera orientation, e.g. from persisted settings.
    /// </summary>
    /// <remarks>
    /// <paramref name="upDirection"/> is a hint: it is re-orthogonalised against the view
    /// direction, so the legacy (0, 1, 1) top-view hint restores exactly the same screen
    /// orientation as a perpendicular (0, 1, 0).
    /// </remarks>
    public void SetView(Vector3 position, Vector3 lookDirection, Vector3 upDirection)
    {
        float length = lookDirection.Length();
        if (!float.IsFinite(length) || length <= 0f)
            return;

        Vector3 forward = Vector3.Normalize(lookDirection);
        Vector3 up = NormalizeOrFallback(upDirection, Vector3.UnitZ);
        Vector3 right = Vector3.Cross(forward, up);

        if (right.LengthSquared() < 1e-12f)
            right = Vector3.Cross(forward, Vector3.UnitY);

        right = NormalizeOrFallback(right, Vector3.UnitX);

        Target = position + lookDirection;
        Distance = Math.Max(_minDistance, length);
        Yaw = Math.Atan2(right.Y, right.X);
        Pitch = Math.Clamp(-Math.Asin(Math.Clamp(forward.Z, -1f, 1f)), -Quadrant, Quadrant);
    }

    /// <summary>Orbit the camera around <see cref="Target"/> from a mouse drag in pixels.</summary>
    /// <remarks>
    /// Orbiting leaves a plane view behind — the mode goes back to the free view — because a
    /// standard view is a place to start from, not a lock: whoever drags has just asked to look
    /// from somewhere else, and a fit or a saved camera that followed would otherwise still
    /// describe the view they left.
    /// </remarks>
    public void Orbit(double dxPixels, double dyPixels)
    {
        ViewMode = Mode3D;
        Yaw -= dxPixels * OrbitRate;
        Pitch = Math.Clamp(Pitch + dyPixels * OrbitRate, -Quadrant, Quadrant);
    }

    /// <summary>
    /// Slide the camera in the view plane. The drag is in pixels, so the part follows the
    /// mouse one-to-one at the target distance.
    /// </summary>
    public void Pan(double dxPixels, double dyPixels, ViewportSize viewport)
    {
        if (viewport.IsEmpty)
            return;

        double unitsPerPixel = 2d * Distance * Math.Tan(HalfFieldOfView) / viewport.Height;
        float scale = (float)unitsPerPixel;

        Target += (-Right * (float)dxPixels + UpDirection * (float)dyPixels) * scale;
    }

    /// <summary>Zoom in (<paramref name="notches"/> &gt; 0) or out by mouse-wheel notches.</summary>
    public void Zoom(double notches)
    {
        if (!double.IsFinite(notches))
            return;

        Distance = Math.Max(_minDistance, Distance * Math.Pow(ZoomFactor, -notches));
    }

    /// <summary>
    /// Zoom in (<paramref name="notches"/> &gt; 0) or out about a point on screen, so whatever is
    /// under that point stays under it.
    /// </summary>
    /// <param name="notches">Wheel notches; one notch changes the distance by 10 percent.</param>
    /// <param name="screen">Pointer position in pixels: X right, Y down, origin at the top left.</param>
    /// <param name="viewport">Render surface size.</param>
    /// <remarks>
    /// This is what makes the wheel zoom into the detail the pointer is over instead of the middle
    /// of the pane — the behaviour a CAD viewer's wheel has, and the reason a corner can be zoomed
    /// into without panning to it first. The pivot is taken on the target plane, where both
    /// projections agree on scale, so it holds for either one; it is the middle of the pane when
    /// there is no viewport to measure yet.
    /// </remarks>
    public void ZoomAt(double notches, Vector2 screen, ViewportSize viewport)
    {
        if (!double.IsFinite(notches))
            return;

        if (viewport.IsEmpty)
        {
            Zoom(notches);
            return;
        }

        double before = Distance;
        Zoom(notches);

        // Distance per pixel at the target plane, which is where the pivot point is taken.
        double unitsPerPixel = 2d * before * Math.Tan(HalfFieldOfView) / viewport.Height;

        // The pivot's offset from the middle of the pane, in machine units on that plane.
        float right = (float)((screen.X - viewport.Width * 0.5d) * unitsPerPixel);
        float up = (float)((viewport.Height * 0.5d - screen.Y) * unitsPerPixel);

        // Moving the target by the part of that offset the zoom did not consume keeps the pivot
        // where it was: the offset from the target to it shrinks by the same factor as the
        // distance, so it projects to the same pixel.
        float scale = (float)(1d - Distance / before);

        Target += (Right * right + UpDirection * up) * scale;
    }

    /// <summary>
    /// Project a machine-coordinate point onto the viewport.
    /// </summary>
    /// <param name="world">Point in machine coordinates.</param>
    /// <param name="viewport">Render surface size.</param>
    /// <param name="screen">Pixel position; X right, Y down, origin at the top-left corner.</param>
    /// <param name="depth">Distance from the camera in machine units.</param>
    /// <returns><c>false</c> when the point is behind the near plane and must not be drawn.</returns>
    /// <remarks>
    /// For a point or two at a time, as the decorations draw. A whole toolpath goes through
    /// <see cref="CreateProjection"/> instead: this call has to rebuild the view matrix every time,
    /// which a loop over a program must not pay for.
    /// </remarks>
    public bool Project(Vector3 world, ViewportSize viewport, out Vector2 screen, out double depth) =>
        CreateProjection(viewport).Project(world, out screen, out depth);

    /// <summary>
    /// This camera's projection into <paramref name="viewport"/>, ready to project many points with
    /// (see <see cref="ViewerProjection"/>).
    /// </summary>
    /// <remarks>
    /// The view matrix and the two scale factors are derived here, once, so that projecting a program
    /// costs one transform per point instead of one matrix build. The result does not follow the
    /// camera afterwards, which is what makes it usable as the frame a repaint works in.
    /// </remarks>
    public ViewerProjection CreateProjection(ViewportSize viewport)
    {
        double tanHalfFieldOfView = Math.Tan(HalfFieldOfView);

        return new ViewerProjection(
            GetViewMatrix(), Orthographic, Distance * tanHalfFieldOfView, tanHalfFieldOfView, viewport);
    }

    /// <summary>View matrix for the current camera orientation (right-handed, looking down -Z).</summary>
    public Matrix4x4 GetViewMatrix()
    {
        Vector3 forward = Forward;

        if (forward.LengthSquared() < 1e-12f)
            return Matrix4x4.Identity;

        return Matrix4x4.CreateLookAt(Position, Target, UpDirection);
    }

    /// <summary>Horizontal/vertical extents that must fit on screen for the current view mode.</summary>
    private void GetFitExtents(GcodeBoundingBox bounds, out double width, out double height)
    {
        double sizeX = Math.Abs(bounds.Max[0] - bounds.Min[0]);
        double sizeY = Math.Abs(bounds.Max[1] - bounds.Min[1]);
        double sizeZ = Math.Abs(bounds.Max[2] - bounds.Min[2]);

        switch (ViewMode)
        {
            case ModeXZ:
                width = sizeX;
                height = sizeZ;
                break;

            case ModeYZ:
                width = sizeY;
                height = sizeZ;
                break;

            default:
                // Mode3D starts as the XY view, so it is the XY extent that has to fit.
                width = sizeX;
                height = sizeY;
                break;
        }
    }

    private static double Half(double min, double max) =>
        double.IsFinite(min) && double.IsFinite(max) ? (min + max) * 0.5d : 0d;

    private static Vector3 NormalizeOrFallback(Vector3 value, Vector3 fallback) =>
        value.LengthSquared() > 1e-12f ? Vector3.Normalize(value) : fallback;
}
