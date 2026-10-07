/*
 * FlagsExtensions.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode;

/// <summary>
/// Extension methods to iterate over set bits in flag enums.
/// </summary>
public static class FlagsExtensions
{
    public static IEnumerable<int> ToIndices(this AxisFlags axes)
    {
        int i = 0, j = (int)axes;
        while (j != 0)
        {
            if ((j & 0x01) != 0)
                yield return i;
            i++; j >>= 1;
        }
    }

    public static IEnumerable<int> ToIndices(this IJKFlags ijkFlags)
    {
        int i = 0, j = (int)ijkFlags;
        while (j != 0)
        {
            if ((j & 0x01) != 0)
                yield return i;
            i++; j >>= 1;
        }
    }

    public static IEnumerable<int> ToIndices(this ThreadingFlags flags)
    {
        int i = 0, j = (int)flags;
        while (j != 0)
        {
            if ((j & 0x01) != 0)
                yield return i;
            i++; j >>= 1;
        }
    }
}
