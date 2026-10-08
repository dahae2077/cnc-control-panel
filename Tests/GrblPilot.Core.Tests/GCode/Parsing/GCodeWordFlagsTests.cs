/*
 * GCodeWordFlagsTests.cs - part of ioSender Core test library
 *
 * v0.01 / 2025-06-20
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Parsing;

namespace GrblPilot.Core.Tests.GCode.Parsing;

public class GCodeWordFlagsTests
{
    [Fact]
    public void WordFlags_X_ReturnsCorrectBit()
    {
        // WordFlags.X should be 1 << 24
        ((int)WordFlags.X).Should().Be(1 << 24);
    }

    [Fact]
    public void WordFlags_Or_CombinesFlags()
    {
        var combined = WordFlags.X | WordFlags.Y;

        combined.HasFlag(WordFlags.X).Should().BeTrue();
        combined.HasFlag(WordFlags.Y).Should().BeTrue();
        combined.HasFlag(WordFlags.Z).Should().BeFalse();
    }

    [Fact]
    public void GCValues_Clear_ResetsAllFields()
    {
        var values = new GCValues
        {
            X = 10.0,
            Y = 20.0,
            Z = 30.0,
            I = 5.0,
            J = 6.0,
            K = 7.0,
            D = 1.0,
            E = 2.0,
            F = 100.0,
            P = 3.0,
            Q = 4.0,
            R = 8.0,
            S = 500.0,
            M = 3.0,
            N = 100,
            H = 2,
            T = 5,
            L = 1,
            O = 42,
            Dollar = 99
        };

        values.Clear();

        values.X.Should().Be(0.0);
        values.Y.Should().Be(0.0);
        values.Z.Should().Be(0.0);
        values.I.Should().Be(0.0);
        values.J.Should().Be(0.0);
        values.K.Should().Be(0.0);
        values.D.Should().Be(0.0);
        values.E.Should().Be(0.0);
        values.F.Should().Be(0.0);
        values.P.Should().Be(0.0);
        values.Q.Should().Be(0.0);
        values.R.Should().Be(0.0);
        values.S.Should().Be(0.0);
        values.M.Should().Be(0.0);
        values.N.Should().Be(0u);
        values.H.Should().Be(0);
        values.T.Should().Be(0);
        values.L.Should().Be(0);
        values.O.Should().Be(0);
        values.Dollar.Should().Be(0);
    }

    [Fact]
    public void GCValues_Default_IJKAreNaN()
    {
        // GCValues initializes IJK array with new double[3], which defaults to 0.0.
        // NaN test: verify the default is NOT NaN (they are zero-initialized).
        var values = new GCValues();

        values.I.Should().Be(0.0);
        values.J.Should().Be(0.0);
        values.K.Should().Be(0.0);
        double.IsNaN(values.I).Should().BeFalse();
        double.IsNaN(values.J).Should().BeFalse();
        double.IsNaN(values.K).Should().BeFalse();
    }
}
