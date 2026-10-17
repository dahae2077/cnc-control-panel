/*
 * ViewportReadouts.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Globalization;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.UI.Features.Viewer;

namespace GrblPilot.App.Rendering;

/// <summary>
/// The text the viewport writes over the scene: the corner readout (where the tool is, and what the
/// program holds) and the pointer readout (the point of the path under the cursor, and how far it is
/// from the measurement's anchor).
/// </summary>
/// <remarks>
/// Apart from the control that draws them because this is the part of the drawing that is worth
/// reading twice: every number here is a coordinate the operator will compare with the program, so the
/// formatting is kept in one place instead of being spread through the pointer handling. The words are
/// the viewer's own, as they are for the corner readout — they name something the drawing shows and
/// are not part of the application's translated surface.
/// </remarks>
internal static class ViewportReadouts
{
    /// <summary>
    /// The tool position and the counters, shown over the lower left corner. While a sent move is being
    /// animated the position is the estimate the viewport draws, marked with "~" so it is not mistaken
    /// for what the controller reported.
    /// </summary>
    public static string Corner(GCodeViewerViewModel viewModel)
    {
        Point3D reported = viewModel.ToolPosition;
        Point3D tool = viewModel.ToolMarker;

        bool estimated = tool.X != reported.X || tool.Y != reported.Y || tool.Z != reported.Z;

        string position = string.Format(CultureInfo.InvariantCulture,
            "{0}X {1:F3}  Y {2:F3}  Z {3:F3}", estimated ? "~" : string.Empty,
            tool.X, tool.Y, tool.Z);

        if (!viewModel.HasToolpath)
            return position;

        // The counters, what the program actually travels, and the size of the part: the distances are read
        // off the moves themselves, and the size is what the loaded toolpath occupies.
        string readout = string.Format(CultureInfo.InvariantCulture,
            "{0}\n{1} moves  (cut {2} / rapid {3} / retract {4})" +
            "\npath  cut {5:F1} mm   rapid {6:F1} mm" +
            "\npart  {7:F1} x {8:F1} x {9:F1} mm",
            position, viewModel.SegmentCount, viewModel.CutCount, viewModel.RapidCount,
            viewModel.RetractCount, viewModel.CutLength, viewModel.RapidLength,
            viewModel.Bounds.Size[0], viewModel.Bounds.Size[1], viewModel.Bounds.Size[2]);

        // While the program is being played through, the clock that is driving the marker is worth reading
        // beside it: it is the run this would be, not a count of moves.
        if (viewModel.IsPlaybackActive)
        {
            readout += string.Format(CultureInfo.InvariantCulture,
                "\nplay  {0:F1} / {1:F1} s   x{2:0.#}",
                viewModel.PlaybackElapsed, viewModel.PlaybackTotal, viewModel.PlaybackSpeed);
        }

        return readout;
    }

    /// <summary>
    /// What the pointer is over: the coordinates of the point of the path it named, the program line
    /// and move that point belongs to, and — while a measurement is being taken — what that measurement
    /// would read with the point under the pointer as its next one.
    /// </summary>
    /// <remarks>
    /// Empty when nothing is under the pointer, so a caller can pass whatever this returns on without
    /// asking first. An unfinished measurement is read against the point under the pointer rather than
    /// against its own last point, so the operator can sweep the pointer across the part and read what
    /// each feature would come to before committing to it — which is what the next click is for.
    /// </remarks>
    public static string Pointer(GCodeViewerViewModel viewModel)
    {
        if (viewModel.Measure.Hover is not { } hit)
            return string.Empty;

        string text = string.Format(CultureInfo.InvariantCulture,
            "X {0:F3}  Y {1:F3}  Z {2:F3}\nline {3}  {4}",
            hit.Position.X, hit.Position.Y, hit.Position.Z, hit.LineNumber, MoveName(hit.MoveType));

        if (viewModel.Measure.Measurement is not { } measurement)
            return text;

        ViewerMeasurement live = measurement.Preview(hit.Position);

        // An angle reads as the angle at the point picked in the middle, between the arm already taken and
        // the arm the pointer is on; anything else reads as the run to the pointer and how far it is.
        if (live is { Mode: ViewerMeasureMode.Angle, AngleDegrees: { } angle })
        {
            return string.Format(CultureInfo.InvariantCulture,
                "{0}\nA  ∠ {1:F2}°   {2:F3} / {3:F3}",
                text, angle, Arm(live, 0), Arm(live, 1));
        }

        return string.Format(CultureInfo.InvariantCulture,
            "{0}\nA  dX {1:F3}  dY {2:F3}  dZ {3:F3}   d {4:F3}",
            text, live.DistanceX, live.DistanceY, live.DistanceZ, live.Distance);
    }

    /// <summary>One arm's length, or zero while the measurement has no such arm yet.</summary>
    private static double Arm(ViewerMeasurement measurement, int index)
    {
        IReadOnlyList<double> lengths = measurement.Lengths;

        return index < lengths.Count ? lengths[index] : 0d;
    }

    /// <summary>
    /// A warning about the loaded program, or an empty string when there is nothing to say.
    /// </summary>
    /// <remarks>
    /// Written as its own line — it starts with a newline — so a caller can put it after the corner
    /// readout and the two read as separate sentences. The moves it names are drawn in the alarm colour as
    /// well; this says how many there are and where the first one is, which is what tells the operator
    /// where to look.
    /// </remarks>
    public static string Warning(GCodeViewerViewModel viewModel)
    {
        IReadOnlyList<TravelOverrun> overruns = viewModel.TravelOverruns;

        if (overruns.Count == 0)
            return string.Empty;

        return string.Format(CultureInfo.InvariantCulture,
            "\nbeyond the machine's travel: {0} move(s), first on line {1}",
            overruns.Count, overruns[0].LineNumber);
    }

    /// <summary>The words the corner readout uses for a move, so both readouts name the same thing.</summary>
    private static string MoveName(ToolpathMoveType move) => move switch
    {
        ToolpathMoveType.Cut => "cut",
        ToolpathMoveType.Rapid => "rapid",
        ToolpathMoveType.Retract => "retract",
        _ => "move"
    };
}
