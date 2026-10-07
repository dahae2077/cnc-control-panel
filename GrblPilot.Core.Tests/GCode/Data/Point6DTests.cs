/*
 * Point6DTests.cs - part of ioSender Core test library
 *
 * v0.01 / 2025-06-20
 */

using GrblPilot.Core.GCode;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Tests.GCode.Data;

public class Point6DTests
{
    [Fact]
    public void Default_AllValuesAreZero()
    {
        var p = new Point6D();

        p.X.Should().Be(0);
        p.Y.Should().Be(0);
        p.Z.Should().Be(0);
        p.A.Should().Be(0);
        p.B.Should().Be(0);
        p.C.Should().Be(0);
        p.U.Should().Be(0);
        p.V.Should().Be(0);
        p.W.Should().Be(0);
    }

    [Fact]
    public void Indexer_SetAndGet_ReturnsSameValue()
    {
        var p = new Point6D();

        p[0] = 1.0;
        p[1] = 2.0;
        p[2] = 3.0;
        p[3] = 4.0;
        p[4] = 5.0;
        p[5] = 6.0;
        p[6] = 7.0;
        p[7] = 8.0;
        p[8] = 9.0;

        p[0].Should().Be(1.0);
        p[1].Should().Be(2.0);
        p[2].Should().Be(3.0);
        p[8].Should().Be(9.0);
    }

    [Fact]
    public void Set_WithAxisFlags_OnlySetsSpecifiedAxes()
    {
        var src = new Point6D { X = 10, Y = 20, Z = 30, A = 40 };
        var dest = new Point6D();

        dest.Set(src, AxisFlags.X | AxisFlags.Z);

        dest.X.Should().Be(10);
        dest.Y.Should().Be(0);
        dest.Z.Should().Be(30);
        dest.A.Should().Be(0);
    }

    [Fact]
    public void Add_WithAxisFlags_OnlyAddsSpecifiedAxes()
    {
        var dest = new Point6D { X = 5, Y = 5 };
        var add = new Point6D { X = 3, Y = 3, Z = 3 };

        dest.Add(add, AxisFlags.X | AxisFlags.Y);

        dest.X.Should().Be(8);
        dest.Y.Should().Be(8);
        dest.Z.Should().Be(0);
    }

    [Fact]
    public void Array_ReturnsAllValues()
    {
        var p = new Point6D { X = 1, Y = 2, Z = 3 };

        var arr = p.Array;

        arr.Should().Equal(1, 2, 3, 0, 0, 0, 0, 0, 0);
    }
}
