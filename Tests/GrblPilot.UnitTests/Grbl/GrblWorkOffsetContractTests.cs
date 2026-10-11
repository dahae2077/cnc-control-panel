/*
 * GrblWorkOffsetContractTests.cs - part of ioSender Core test library
 *
 * The contract GrblCommandBuilder.WorkOffset must hold: every recognised work-offset system
 * produces its exact line, and a system the builder does not recognise is refused out loud
 * instead of silently producing nothing.
 *
 * v0.01 / 2026-10-09
 */

using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Grbl;

namespace GrblPilot.UnitTests.Grbl;

public class GrblWorkOffsetContractTests
{
    private static Point6D Offset() => new() { X = 1d, Y = 2d, Z = 3d, A = 4d };

    [Theory]
    [InlineData("G54", "G10 L2 P1 X1.0000 Y2.0000 Z3.0000 A4.0000")]
    [InlineData("G55", "G10 L2 P2 X1.0000 Y2.0000 Z3.0000 A4.0000")]
    [InlineData("G56", "G10 L2 P3 X1.0000 Y2.0000 Z3.0000 A4.0000")]
    [InlineData("G57", "G10 L2 P4 X1.0000 Y2.0000 Z3.0000 A4.0000")]
    [InlineData("G58", "G10 L2 P5 X1.0000 Y2.0000 Z3.0000 A4.0000")]
    [InlineData("G59", "G10 L2 P6 X1.0000 Y2.0000 Z3.0000 A4.0000")]
    [InlineData("G28", "G10 L20 P0 X1.0000 Y2.0000 Z3.0000 A4.0000")]
    [InlineData("G30", "G10 L20 P1 X1.0000 Y2.0000 Z3.0000 A4.0000")]
    [InlineData("G92", "G92 X1.0000 Y2.0000 Z3.0000 A4.0000")]
    public void WorkOffset_ForARecognisedSystem_WritesItsExactLine(string system, string expected)
    {
        Assert.Equal(expected, GrblCommandBuilder.WorkOffset(system, Offset()));
    }

    // 알 수 없는 system 을 조용히 빈 문자열로 돌려주면, 오타 하나가 "아무것도 안 보냄"이 되어
    // 아무도 모른다. 기계 제어 경로에서는 소리내어 실패해야 한다.
    [Theory]
    [InlineData("G53")]
    [InlineData("G59.1")]
    [InlineData("g54")]
    [InlineData("G54 ")]
    [InlineData("")]
    [InlineData("nonsense")]
    public void WorkOffset_ForAnUnrecognisedSystem_FailsOutLoud(string system)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            GrblCommandBuilder.WorkOffset(system, Offset());
        });
    }
}
