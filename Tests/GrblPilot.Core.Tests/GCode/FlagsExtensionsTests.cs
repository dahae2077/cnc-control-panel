/*
 * FlagsExtensionsTests.cs - part of ioSender Core test library
 *
 * v0.01 / 2025-06-20
 */

using GrblPilot.Core.GCode;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.Tests.GCode;

public class FlagsExtensionsTests
{
    [Fact]
    public void AxisFlags_ToIndices_None_ReturnsEmpty()
    {
        AxisFlags.None.ToIndices().Should().BeEmpty();
    }

    [Fact]
    public void AxisFlags_ToIndices_SingleBit_ReturnsCorrectIndex()
    {
        var indices = AxisFlags.X.ToIndices().ToList();
        indices.Should().Equal(0);
    }

    [Fact]
    public void AxisFlags_ToIndices_MultipleBits_ReturnsAllSetIndices()
    {
        var indices = (AxisFlags.X | AxisFlags.Z | AxisFlags.A).ToIndices().ToList();
        indices.Should().Equal(0, 2, 3);
    }

    [Fact]
    public void AxisFlags_ToIndices_XYZ_ReturnsIndicesInOrder()
    {
        var indices = AxisFlags.XYZ.ToIndices().ToList();
        indices.Should().Equal(0, 1, 2);
    }

    [Fact]
    public void IJKFlags_ToIndices_ReturnsCorrectIndices()
    {
        var indices = (IJKFlags.I | IJKFlags.K).ToIndices().ToList();
        indices.Should().Equal(0, 2);
    }
}
