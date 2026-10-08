using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Toolpath geometry for the viewer collaborator tests: straight cutting moves along X, built by hand so
/// that a test says exactly what is on the path rather than going through the parser to find out.
/// </summary>
internal static class ViewerGeometryFixture
{
    /// <summary>
    /// A program of cutting moves along X, one between each pair of the given positions, each move on its
    /// own program line (3, 4, …) so a test can tell them apart.
    /// </summary>
    public static ToolpathGeometry AlongX(params double[] x)
    {
        int moves = Math.Max(0, x.Length - 1);

        var segments = new float[moves * ToolpathGeometry.FloatsPerSegment];
        var kinds = new byte[moves];
        var lines = new uint[moves];
        var bounds = new GcodeBoundingBox();

        for (int i = 0; i < moves; i++)
        {
            int offset = i * ToolpathGeometry.FloatsPerSegment;

            segments[offset] = (float)x[i];
            segments[offset + 3] = (float)x[i + 1];

            kinds[i] = (byte)ToolpathMoveType.Cut;
            lines[i] = (uint)(3 + i);

            bounds.AddPoint(new Point3D(x[i], 0d, 0d));
            bounds.AddPoint(new Point3D(x[i + 1], 0d, 0d));
        }

        bounds.Conclude();

        return new ToolpathGeometry(segments, kinds, lines, bounds);
    }
}
