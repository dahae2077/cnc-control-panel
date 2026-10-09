/*
 * MoveTiming.cs - part of ioSender Core library
 *
 * How long one resolved move takes, in one place. Both the job's time estimate and the viewer's
 * simulation clock charge a move the same way, so what the timeline plays is what the estimate promises.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

/*
BSD 3-Clause License

Copyright (c) 2017-2026, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Tokens;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// How long a resolved move takes.
/// </summary>
/// <remarks>
/// <para>
/// A move costs <c>distance ÷ rate</c>: the programmed feed for a cutting move and the rapid rate for a
/// rapid. This is the work the program <b>describes</b>, in millimetres per minute, not a measurement of
/// the machine — acceleration, dwells and a manual tool change are not in it (see <c>JobTimeEstimate</c>).
/// </para>
/// <para>
/// One implementation because two things time the same moves: the job's estimate
/// (<c>ProgramTimeEstimator</c>, walked for the whole program) and the viewer's simulation clock, which
/// charges each drawn segment as the path is built so the timeline plays exactly what is on screen. A
/// second copy of this arithmetic would be a second answer.
/// </para>
/// </remarks>
public static class MoveTiming
{
    /// <summary>
    /// Rapid rate assumed when the program does not say one, in millimetres per minute.
    /// </summary>
    /// <remarks>
    /// Grbl's own rapid rate is the axis maximum rate (<c>$110</c>–<c>$112</c>), which is not what this
    /// layer knows. It does not have to be right: the live prediction measures what the machine really
    /// does and corrects for it, and only the estimate shown before a run depends on this number.
    /// </remarks>
    public const double DefaultRapidRate = 3000d;

    /// <summary>
    /// How long a resolved move takes, in seconds, from the move's own endpoints and rate.
    /// </summary>
    /// <param name="action">The move the emulator resolved.</param>
    /// <param name="rapidRate">Rate a rapid is timed at, in millimetres per minute.</param>
    public static double Seconds(in RunAction action, double rapidRate)
    {
        // Positions are in the units the program was written in; the factor is what puts the distance
        // in millimetres, like every other length in the app. The feed is already millimetres per
        // minute (the parser converted the F word), so the two are in the same frame.
        double unit = action.UnitFactor > 0d ? action.UnitFactor : 1d;
        double dx = (action.End.X - action.Start.X) * unit;
        double dy = (action.End.Y - action.Start.Y) * unit;
        double dz = (action.End.Z - action.Start.Z) * unit;
        double distance = Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));

        return Seconds(distance, action.Token.Command == Commands.G0, action.Feed, rapidRate);
    }

    /// <summary>
    /// How long a move of <paramref name="distanceMm"/> takes, in seconds.
    /// </summary>
    /// <param name="distanceMm">How far the move travels, in millimetres.</param>
    /// <param name="isRapid">True for a G0, which moves at the rapid rate and ignores the feed word.</param>
    /// <param name="programmedFeed">The feed word in effect, in millimetres per minute (0 when none).</param>
    /// <param name="rapidRate">Rate a rapid is timed at, in millimetres per minute.</param>
    public static double Seconds(double distanceMm, bool isRapid, double programmedFeed, double rapidRate)
    {
        if (distanceMm <= 0d)
            return 0d;

        double rapid = rapidRate > 0d ? rapidRate : DefaultRapidRate;

        // A cutting move with no feed programmed cannot run on a real controller; time it as a
        // positioning move rather than as an instant, so a broken program does not report zero.
        double rate = isRapid ? rapid : (programmedFeed > 0d ? programmedFeed : rapid);

        return distanceMm / rate * 60d;
    }
}
