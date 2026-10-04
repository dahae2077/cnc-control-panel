/*
 * ViewCube.cs - part of ioSender Core library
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

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// The corner orientation widgets the viewport draws: the axis triad (the
/// <c>ShowCoordinateSystem</c> option) and the cube (<c>ShowViewCube</c>) that also answers what a
/// click on it asks for.
/// </summary>
/// <remarks>
/// <para>
/// Both show the camera's <em>orientation</em> only: the target and the distance do not move them,
/// because a widget that slid around with the part would be useless as a reference.
/// </para>
/// <para>
/// The geometry lives here rather than in the Avalonia control so that the mapping from a click to
/// a view can be tested without a window — a corner widget whose clicks silently do nothing is
/// exactly the failure the settings that drive it were warning about.
/// </para>
/// </remarks>
public static class ViewCube
{
    /// <summary>How much of the cube's half size counts as its middle, in fractions.</summary>
    private const float MiddleFraction = 0.35f;

    /// <summary>Face normals, in the order their view modes are listed.</summary>
    private static readonly Vector3[] FaceNormals =
    [
        Vector3.UnitZ, -Vector3.UnitZ,   // looking down, looking up
        Vector3.UnitY, -Vector3.UnitY,   // looking at the front, at the back
        Vector3.UnitX, -Vector3.UnitX    // looking from the right, from the left
    ];

    /// <summary>The view each of <see cref="FaceNormals"/> asks for when it is clicked.</summary>
    private static readonly int[] FaceModes =
    [
        ViewerCamera.ModeXY, ViewerCamera.ModeXY,
        ViewerCamera.ModeXZ, ViewerCamera.ModeXZ,
        ViewerCamera.ModeYZ, ViewerCamera.ModeYZ
    ];

    /// <summary>
    /// Where a world vector points on screen, in the camera's units: X right, Y down. Its length
    /// is how much of the vector ends up on screen, so a vector aimed at the camera is zero.
    /// </summary>
    public static Vector2 Offset(ViewerCamera camera, Vector3 world)
    {
        ArgumentNullException.ThrowIfNull(camera);

        return new Vector2(
            Vector3.Dot(world, camera.Right),
            -Vector3.Dot(world, camera.UpDirection));
    }

    /// <summary>Unit screen direction of a world vector; zero when it points at the camera.</summary>
    public static Vector2 Direction(ViewerCamera camera, Vector3 world)
    {
        Vector2 offset = Offset(camera, world);

        return offset.LengthSquared() > 1e-12f ? Vector2.Normalize(offset) : Vector2.Zero;
    }

    /// <summary>
    /// Pixels per world unit for a cube of half extent <paramref name="radius"/>: the scale that
    /// makes its furthest corner land on the radius, so the widget keeps its size on screen.
    /// </summary>
    public static float Scale(ViewerCamera camera, float radius)
    {
        float furthest = 0f;

        foreach (Vector2 corner in RawCorners(camera))
            furthest = MathF.Max(furthest, corner.Length());

        return furthest > 0f ? radius / furthest : 0f;
    }

    /// <summary>
    /// The eight corners of the cube in screen space, relative to its centre, scaled for a widget
    /// of the given half extent.
    /// </summary>
    public static Vector2[] Corners(ViewerCamera camera, float radius)
    {
        Vector2[] corners = RawCorners(camera);
        float scale = Scale(camera, radius);

        for (int i = 0; i < corners.Length; i++)
            corners[i] *= scale;

        return corners;
    }

    /// <summary>Corner index pairs that make up the cube's twelve edges.</summary>
    public static IEnumerable<(int From, int To)> Edges()
    {
        for (int corner = 0; corner < 8; corner++)
        {
            for (int bit = 1; bit <= 4; bit <<= 1)
            {
                int other = corner ^ bit;

                if (other > corner)
                    yield return (corner, other);
            }
        }
    }

    /// <summary>The corner a cube index stands for: -1 or +1 per axis, in index-bit order.</summary>
    public static Vector3 Corner(int index) => new(
        (index & 1) == 0 ? -1f : 1f,
        (index & 2) == 0 ? -1f : 1f,
        (index & 4) == 0 ? -1f : 1f);

    /// <summary>
    /// The four corner indices of the face <paramref name="axis"/> looks out of, in the order they
    /// go round it — the order matters, because the four corners are shaded as one quad and any
    /// other order crosses it over itself.
    /// </summary>
    public static int[] FaceCorners(Vector3 axis)
    {
        // The face a corner is on is decided by one bit of its index: index 1, 3, 5, 7 are on +X,
        // 2, 3, 6, 7 on +Y, 4-7 on +Z.
        int faceBit = axis.X != 0f ? 1 : axis.Y != 0f ? 2 : 4;

        int baseCorner = (axis.X > 0f ? 1 : 0) | (axis.Y > 0f ? 2 : 0) | (axis.Z > 0f ? 4 : 0);

        // The two axes the face does not constrain, lowest bit first.
        int others = faceBit ^ 7;
        int first = others & -others;
        int second = others ^ first;

        return
        [
            baseCorner,
            baseCorner | first,
            baseCorner | first | second,
            baseCorner | second
        ];
    }

    /// <summary>
    /// The view a click on the cube asks for, or null when the click missed it.
    /// </summary>
    /// <param name="camera">Camera the cube is drawn with.</param>
    /// <param name="offset">Click position relative to the cube's centre, in pixels.</param>
    /// <param name="radius">Half the cube's drawn extent, in pixels.</param>
    /// <remarks>
    /// The face a click asks for is the one whose outward normal points most nearly the way the
    /// click went: the middle of the cube is the face looking at the viewer, which is the free
    /// view, and the rim is the side faces. The opposite face of a pair asks for the same view,
    /// because the four view modes do not carry a direction (a view is XY, not "from above").
    /// </remarks>
    public static int? HitTest(ViewerCamera camera, Vector2 offset, double radius)
    {
        ArgumentNullException.ThrowIfNull(camera);

        if (!(radius > 0d) || offset.Length() > radius)
            return null;

        if (offset.Length() < radius * MiddleFraction)
            return ViewerCamera.Mode3D;

        Vector2 direction = Vector2.Normalize(offset);
        int best = -1;
        float bestDot = float.NegativeInfinity;

        for (int i = 0; i < FaceNormals.Length; i++)
        {
            float dot = Vector2.Dot(direction, Direction(camera, FaceNormals[i]));

            if (dot > bestDot)
            {
                bestDot = dot;
                best = i;
            }
        }

        // No face points the way the click went (a degenerate orientation): nothing to ask for.
        return best < 0 || bestDot <= 0f ? null : FaceModes[best];
    }

    /// <summary>The cube's corners in screen space, before the widget's size is applied.</summary>
    private static Vector2[] RawCorners(ViewerCamera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);

        var corners = new Vector2[8];

        for (int i = 0; i < corners.Length; i++)
            corners[i] = Offset(camera, Corner(i));

        return corners;
    }
}
