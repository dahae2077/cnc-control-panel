/*
 * GCodeEmulatorLatheTests.cs - part of ioSender test library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Viewer;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.Tests.GCode.Viewer;

/// <summary>
/// The lathe's diameter mode in the viewer: G7 makes the program's X a diameter, while what is drawn
/// is the part's cross-section — the radius — so a Ø20 shaft is drawn 20 across and not 40.
/// </summary>
/// <remarks>
/// The emulator itself keeps the program's own numbers; it is the geometry builder that works at the
/// radius, and the mode rides along on the geometry so the reported positions can be put in the same
/// frame (GCodeViewerViewModel).
/// </remarks>
public class GCodeEmulatorLatheTests
{
    [Fact]
    public void DiameterMode_DrawsThePathAtTheRadius()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build(
            "G18", "G7", "G0 X40 Z5", "G1 X20 Z-20 F100");

        geometry.IsEmpty.Should().BeFalse();
        geometry.LatheMode.Should().Be(LatheMode.Diameter);

        int last = geometry.SegmentCount - 1;

        geometry.EndOf(last).X.Should().BeApproximately(10d, 1e-6d, "Ø20 stands 10mm off the axis");
        geometry.EndOf(last).Z.Should().BeApproximately(-20d, 1e-6d,
            "the tool travels along Z as it was written");
    }

    [Fact]
    public void RadiusMode_AndNoLatheMode_LeaveXAsProgrammed()
    {
        ToolpathGeometry radius = ViewerTestSupport.Build(
            "G18", "G8", "G0 X10 Z5", "G1 X5 Z-20 F100");

        radius.LatheMode.Should().Be(LatheMode.Radius);
        radius.EndOf(radius.SegmentCount - 1).X.Should().BeApproximately(5d, 1e-6d);

        ToolpathGeometry milling = ViewerTestSupport.Build("G0 X40 Z5", "G1 X20 Z-20 F100");

        milling.LatheMode.Should().Be(LatheMode.Disabled);
        milling.EndOf(milling.SegmentCount - 1).X.Should().BeApproximately(20d, 1e-6d,
            "a program that never selected a lathe mode is drawn as written");
    }

    /// <summary>
    /// Every run starts fresh: the mode the previous program left behind must not scale the next
    /// one's X.
    /// </summary>
    [Fact]
    public void TheMode_DoesNotSurviveARun()
    {
        var emulator = new GCodeEmulator();

        foreach (RunAction action in emulator.Execute(ViewerTestSupport.Parse("G7", "G0 X20 Z0")))
        {
            _ = action;
        }

        emulator.LatheMode.Should().Be(LatheMode.Diameter);

        // Execute resets the state before it runs, the same way a new program is a new frame.
        emulator.Execute(ViewerTestSupport.Parse("G0 X20 Z0")).ToList();

        emulator.LatheMode.Should().Be(LatheMode.Disabled);
    }
}
