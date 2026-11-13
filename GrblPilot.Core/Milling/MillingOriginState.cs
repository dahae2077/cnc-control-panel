/*
 * MillingOriginState.cs - part of ioSender Core library
 *
 * Which of X0, Y0 and Z0 have been set.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// Which axes of the work zero the operator has set.
/// </summary>
/// <remarks>
/// Tracked per axis because that is how the zero is set at the machine — X and Y together at the corner,
/// Z separately on the top face — and because the console has to be able to say which one is still
/// missing rather than a bare "원점이 없습니다".
/// </remarks>
public sealed record MillingOriginState
{
    /// <summary>Whether X0 has been set.</summary>
    public bool XSet { get; init; }

    /// <summary>Whether Y0 has been set.</summary>
    public bool YSet { get; init; }

    /// <summary>Whether Z0 has been set.</summary>
    public bool ZSet { get; init; }

    /// <summary>Whether all three axes have a zero.</summary>
    public bool IsSet => XSet && YSet && ZSet;

    /// <summary>The axes still missing, as "X", "Y Z", and so on.</summary>
    public string Missing
    {
        get
        {
            var missing = new List<string>(3);

            if (!XSet)
                missing.Add("X");
            if (!YSet)
                missing.Add("Y");
            if (!ZSet)
                missing.Add("Z");

            return string.Join(' ', missing);
        }
    }
}
