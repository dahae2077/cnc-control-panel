/*
 * ViewerMeasurement.cs - part of ioSender Core library
 *
 * A measurement taken on the toolpath: the points of the path the operator picked, in order, and what
 * the mode's shape makes of them — a distance over two, an angle over three.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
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

using System.Globalization;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// What a measurement answers: the distance between two picked points, or the angle at the middle of
/// three.
/// </summary>
public enum ViewerMeasureMode
{
    /// <summary>Distance between two points of the path.</summary>
    Distance,

    /// <summary>Angle at the middle of three points, with the two arm lengths it is read from.</summary>
    Angle
}

/// <summary>
/// A measurement the operator has taken on the toolpath: the points of the path they picked, in order,
/// and what the mode's shape makes of them.
/// </summary>
/// <remarks>
/// <para>
/// The points are the measurement rather than a pair of endpoints: picking a third one is what turns a
/// distance into an angle, and the drawing and the listing both want the points the operator actually
/// picked. What the mode decides is only how many points close it and what the numbers mean
/// (<see cref="RequiredPoints"/>).
/// </para>
/// <para>
/// An incomplete measurement — fewer points than the mode needs — is a state of its own rather than a
/// half-built one: it is what the operator has picked so far, and the point the pointer is over is
/// measured against it without being taken (<see cref="Preview"/>).
/// </para>
/// <para>
/// <see cref="Summary"/> is written here rather than where it is shown because the viewport readout and
/// the measurement listing have to name the same number the same way — the viewer's own words, like the
/// rest of its readouts, and not part of the application's translated surface.
/// </para>
/// </remarks>
public readonly record struct ViewerMeasurement
{
    /// <summary>The points picked so far, in the order they were picked.</summary>
    private readonly Point3D[]? _points;

    /// <summary>A measurement of <paramref name="mode"/> over the points picked so far.</summary>
    /// <param name="mode">Shape the points are read as.</param>
    /// <param name="points">Points picked so far, in order; null is a measurement with nothing picked.</param>
    public ViewerMeasurement(ViewerMeasureMode mode, IReadOnlyList<Point3D>? points = null)
    {
        Mode = mode;
        _points = points is null ? [] : [.. points];
    }

    /// <summary>Shape the points are read as.</summary>
    public ViewerMeasureMode Mode { get; }

    /// <summary>The points picked so far, in the order they were picked.</summary>
    public IReadOnlyList<Point3D> Points => _points ?? [];

    /// <summary>How many points the mode needs before the measurement answers anything.</summary>
    public int RequiredPoints => Mode == ViewerMeasureMode.Angle ? 3 : 2;

    /// <summary>True once the mode has as many points as it needs.</summary>
    public bool IsComplete => Points.Count >= RequiredPoints;

    /// <summary>True while nothing has been picked.</summary>
    public bool IsEmpty => Points.Count == 0;

    /// <summary>The point the measurement is taken from, or the origin while nothing is picked.</summary>
    /// <remarks>The anchor a preview is read against, which is what the drawing marks first.</remarks>
    public Point3D Start => Points.Count > 0 ? Points[0] : default;

    /// <summary>The point last picked, or null while only the anchor is down.</summary>
    public Point3D? End => Points.Count > 1 ? Points[^1] : null;

    /// <summary>X distance from the first point picked to the last, in millimetres; zero before two.</summary>
    public double DistanceX => End is { } end ? end.X - Start.X : 0d;

    /// <summary>Y distance from the first point picked to the last, in millimetres; zero before two.</summary>
    public double DistanceY => End is { } end ? end.Y - Start.Y : 0d;

    /// <summary>Z distance from the first point picked to the last, in millimetres; zero before two.</summary>
    public double DistanceZ => End is { } end ? end.Z - Start.Z : 0d;

    /// <summary>
    /// Straight-line distance between the first point picked and the last, in millimetres; zero before
    /// two points.
    /// </summary>
    public double Distance => End is { } end ? ToolpathMotion.Distance(Start, end) : 0d;

    /// <summary>Length of each arm — the distance between consecutive points, in millimetres.</summary>
    public IReadOnlyList<double> Lengths
    {
        get
        {
            IReadOnlyList<Point3D> points = Points;

            if (points.Count < 2)
                return [];

            var lengths = new double[points.Count - 1];

            for (int i = 0; i < lengths.Length; i++)
                lengths[i] = ToolpathMotion.Distance(points[i], points[i + 1]);

            return lengths;
        }
    }

    /// <summary>Length of the path through every point picked, in millimetres.</summary>
    public double TotalLength
    {
        get
        {
            double total = 0d;

            foreach (double length in Lengths)
                total += length;

            return total;
        }
    }

    /// <summary>
    /// The angle at the middle of three picked points, in degrees, or null while there are not three.
    /// </summary>
    /// <remarks>
    /// Null rather than zero when an arm has no length: three points where two coincide have no angle
    /// between them, and reporting one would be inventing a direction the operator never took.
    /// </remarks>
    public double? AngleDegrees
    {
        get
        {
            IReadOnlyList<Point3D> points = Points;

            if (points.Count != 3)
                return null;

            Point3D vertex = points[1];

            double ax = points[0].X - vertex.X, ay = points[0].Y - vertex.Y, az = points[0].Z - vertex.Z;
            double bx = points[2].X - vertex.X, by = points[2].Y - vertex.Y, bz = points[2].Z - vertex.Z;

            double armA = Math.Sqrt(ax * ax + ay * ay + az * az);
            double armB = Math.Sqrt(bx * bx + by * by + bz * bz);

            if (armA <= 0d || armB <= 0d)
                return null;

            double cosine = (ax * bx + ay * by + az * bz) / (armA * armB);

            return Math.Acos(Math.Clamp(cosine, -1d, 1d)) * 180d / Math.PI;
        }
    }

    /// <summary>The one line that names this measurement's numbers, for the drawing and the listing.</summary>
    /// <remarks>
    /// The same words the viewport readout uses, so a measurement is described once and read the same
    /// wherever it appears.
    /// </remarks>
    public string Summary => Mode == ViewerMeasureMode.Angle
        ? AngleDegrees is { } angle
            ? string.Format(CultureInfo.InvariantCulture, "∠ {0:F2}°  ({1:F3} / {2:F3})",
                angle, Arm(0), Arm(1))
            : string.Format(CultureInfo.InvariantCulture, "∠ … ({0}/{1} points)", Points.Count, RequiredPoints)
        : IsComplete
            ? string.Format(CultureInfo.InvariantCulture, "d {0:F3}", Distance)
            : string.Format(CultureInfo.InvariantCulture, "d … ({0}/{1} points)", Points.Count, RequiredPoints);

    /// <summary>One arm's length, or zero when there is no such arm yet.</summary>
    private double Arm(int index)
    {
        IReadOnlyList<double> lengths = Lengths;

        return index < lengths.Count ? lengths[index] : 0d;
    }

    /// <summary>A measurement of <paramref name="mode"/> that has picked <paramref name="point"/> and nothing else.</summary>
    /// <remarks>
    /// Named for beginning one rather than for the point it holds: <see cref="Start"/> is the point a
    /// measurement is taken from, and a member of the same name cannot exist beside it.
    /// </remarks>
    public static ViewerMeasurement StartingAt(ViewerMeasureMode mode, Point3D point) => new(mode, [point]);

    /// <summary>The same measurement with <paramref name="point"/> picked after the ones it holds.</summary>
    /// <remarks>What a click does: it takes the point the pointer named.</remarks>
    public ViewerMeasurement Extended(Point3D point)
    {
        IReadOnlyList<Point3D> points = Points;
        var extended = new Point3D[points.Count + 1];

        for (int i = 0; i < points.Count; i++)
            extended[i] = points[i];

        extended[^1] = point;

        return new ViewerMeasurement(Mode, extended);
    }

    /// <summary>
    /// The same measurement read against <paramref name="point"/> — the point under the pointer — so an
    /// unfinished one reports what it would come to before the operator commits to it.
    /// </summary>
    /// <remarks>
    /// A complete measurement is left alone: its points are the operator's, and a value that followed
    /// the pointer after it was taken would be one they never confirmed.
    /// </remarks>
    public ViewerMeasurement Preview(Point3D point) => IsComplete ? this : Extended(point);
}
