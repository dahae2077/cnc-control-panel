/*
 * Point6D.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using System.Runtime.CompilerServices;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Data;

/// <summary>
/// A 9-dimensional point representing up to 9 CNC axes (X,Y,Z,A,B,C,U,V,W).
/// </summary>
public struct Point6D
{
    public double X, Y, Z, A, B, C, U, V, W;

    public double this[int i]
    {
        get => i switch
        {
            0 => X, 1 => Y, 2 => Z, 3 => A, 4 => B, 5 => C, 6 => U, 7 => V, 8 => W,
            _ => throw new IndexOutOfRangeException()
        };
        set
        {
            switch (i)
            {
                case 0: X = value; break;
                case 1: Y = value; break;
                case 2: Z = value; break;
                case 3: A = value; break;
                case 4: B = value; break;
                case 5: C = value; break;
                case 6: U = value; break;
                case 7: V = value; break;
                case 8: W = value; break;
                default: throw new IndexOutOfRangeException();
            }
        }
    }

    public double[] Array => [X, Y, Z, A, B, C, U, V, W];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Set(int index, double value)
    {
        switch (index)
        {
            case 0: X = value; break;
            case 1: Y = value; break;
            case 2: Z = value; break;
            case 3: A = value; break;
            case 4: B = value; break;
            case 5: C = value; break;
            case 6: U = value; break;
            case 7: V = value; break;
            case 8: W = value; break;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Set(Point6D other)
    {
        X = other.X; Y = other.Y; Z = other.Z;
        A = other.A; B = other.B; C = other.C;
        U = other.U; V = other.V; W = other.W;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(int index, double value)
    {
        switch (index)
        {
            case 0: X += value; break;
            case 1: Y += value; break;
            case 2: Z += value; break;
            case 3: A += value; break;
            case 4: B += value; break;
            case 5: C += value; break;
            case 6: U += value; break;
            case 7: V += value; break;
            case 8: W += value; break;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(Point6D other)
    {
        X += other.X; Y += other.Y; Z += other.Z;
        A += other.A; B += other.B; C += other.C;
        U += other.U; V += other.V; W += other.W;
    }

    public void Set(Point6D values, AxisFlags axisFlags)
    {
        if (axisFlags.HasFlag(AxisFlags.X)) X = values.X;
        if (axisFlags.HasFlag(AxisFlags.Y)) Y = values.Y;
        if (axisFlags.HasFlag(AxisFlags.Z)) Z = values.Z;
        if (axisFlags.HasFlag(AxisFlags.A)) A = values.A;
        if (axisFlags.HasFlag(AxisFlags.B)) B = values.B;
        if (axisFlags.HasFlag(AxisFlags.C)) C = values.C;
        if (axisFlags.HasFlag(AxisFlags.U)) U = values.U;
        if (axisFlags.HasFlag(AxisFlags.V)) V = values.V;
        if (axisFlags.HasFlag(AxisFlags.W)) W = values.W;
    }

    public void Add(Point6D values, AxisFlags axisFlags)
    {
        if (axisFlags.HasFlag(AxisFlags.X)) X += values.X;
        if (axisFlags.HasFlag(AxisFlags.Y)) Y += values.Y;
        if (axisFlags.HasFlag(AxisFlags.Z)) Z += values.Z;
        if (axisFlags.HasFlag(AxisFlags.A)) A += values.A;
        if (axisFlags.HasFlag(AxisFlags.B)) B += values.B;
        if (axisFlags.HasFlag(AxisFlags.C)) C += values.C;
        if (axisFlags.HasFlag(AxisFlags.U)) U += values.U;
        if (axisFlags.HasFlag(AxisFlags.V)) V += values.V;
        if (axisFlags.HasFlag(AxisFlags.W)) W += values.W;
    }
    public void Subtract(Point6D values, AxisFlags axisFlags)
    {
        if (axisFlags.HasFlag(AxisFlags.X)) X -= values.X;
        if (axisFlags.HasFlag(AxisFlags.Y)) Y -= values.Y;
        if (axisFlags.HasFlag(AxisFlags.Z)) Z -= values.Z;
        if (axisFlags.HasFlag(AxisFlags.A)) A -= values.A;
        if (axisFlags.HasFlag(AxisFlags.B)) B -= values.B;
        if (axisFlags.HasFlag(AxisFlags.C)) C -= values.C;
        if (axisFlags.HasFlag(AxisFlags.U)) U -= values.U;
        if (axisFlags.HasFlag(AxisFlags.V)) V -= values.V;
        if (axisFlags.HasFlag(AxisFlags.W)) W -= values.W;
    }
}
