/*
 * DroMotion.cs - part of ioSender UI library
 *
 * DRO 좌표의 이동: 두 상태보고 사이를 프레임 단위로 메운다.
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2026, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UI.Features.MachineStatus;

/// <summary>
/// The coordinates a DRO shows, moved from one reported position to the next so the display runs at
/// frame rate instead of jumping at the status polling rate.
/// </summary>
/// <remarks>
/// <para>
/// The controller link is not part of this: nothing here sends anything, and no report is asked for
/// more often than before. A report says where the machine was when it was written, and the numbers
/// travel to it over the interval to the next one — the rule the viewer's tool marker already
/// follows (<c>GCodeViewerViewModel</c>), applied to the two sets of coordinates the DRO draws.
/// </para>
/// <para>
/// <see cref="Advance"/> lands on the reported coordinates <b>exactly</b>: the display's job is to be
/// the position the controller reported, not an interpolation of it that is always a hair off. The
/// frames in between are what the operator reads as movement.
/// </para>
/// <para>
/// The clock is a parameter and never read from inside, so what is on screen at a given moment is a
/// calculation rather than a race — the tests step time by hand.
/// </para>
/// </remarks>
public sealed class DroMotion
{
    /// <summary>How long the numbers take to travel to a reported position, in milliseconds.</summary>
    private readonly int _travelMilliseconds;

    private Point6D _work;
    private Point6D _machine;

    private Point6D _workFrom;
    private Point6D _machineFrom;
    private Point6D _workTarget;
    private Point6D _machineTarget;

    private long _startedMs;
    private bool _moving;

    public DroMotion(int travelMilliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(travelMilliseconds, 1);
        _travelMilliseconds = travelMilliseconds;
    }

    /// <summary>The work coordinates as they are on screen.</summary>
    public Point6D Work => _work;

    /// <summary>The machine coordinates as they are on screen.</summary>
    public Point6D Machine => _machine;

    /// <summary>True while the numbers are somewhere between two reported positions.</summary>
    public bool IsMoving => _moving;

    /// <summary>
    /// Put the reported coordinates on screen at once, ending any travel in flight.
    /// </summary>
    /// <remarks>
    /// For the changes that are not movement: the first report of a link, a work origin that moved
    /// under a standing machine, a homing move that finished, a reset. Smoothing those would draw
    /// motion that never happened.
    /// </remarks>
    public void Snap(Point6D work, Point6D machine)
    {
        _moving = false;
        _work = _workFrom = _workTarget = work;
        _machine = _machineFrom = _machineTarget = machine;
    }

    /// <summary>Travel to the reported coordinates, starting from where the numbers are now.</summary>
    /// <remarks>
    /// Re-aiming from the current position — not from the previous leg's start — is what keeps a
    /// report that arrives mid-travel from throwing the frames already drawn away.
    /// </remarks>
    public void MoveTo(Point6D work, Point6D machine, long nowMs)
    {
        _workFrom = _work;
        _machineFrom = _machine;
        _workTarget = work;
        _machineTarget = machine;
        _startedMs = nowMs;

        _moving = !Same(_work, work) || !Same(_machine, machine);

        if (!_moving)
        {
            // Nothing to travel: a machine holding still keeps reporting the same position.
            _work = work;
            _machine = machine;
        }
    }

    /// <summary>
    /// Move the numbers along the travel. Returns true while there is still some of it left, so the
    /// caller knows whether another frame is worth drawing.
    /// </summary>
    public bool Advance(long nowMs)
    {
        if (!_moving)
            return false;

        double progress = (nowMs - _startedMs) / (double)_travelMilliseconds;

        if (progress >= 1d)
        {
            _work = _workTarget;
            _machine = _machineTarget;
            _moving = false;
            return false;
        }

        _work = Lerp(_workFrom, _workTarget, progress);
        _machine = Lerp(_machineFrom, _machineTarget, progress);
        return true;
    }

    /// <summary>Every axis between two positions, with <paramref name="progress"/> clamped to 0..1.</summary>
    private static Point6D Lerp(in Point6D from, in Point6D to, double progress)
    {
        double t = Math.Clamp(progress, 0d, 1d);

        return new Point6D
        {
            X = from.X + (to.X - from.X) * t,
            Y = from.Y + (to.Y - from.Y) * t,
            Z = from.Z + (to.Z - from.Z) * t,
            A = from.A + (to.A - from.A) * t,
            B = from.B + (to.B - from.B) * t,
            C = from.C + (to.C - from.C) * t,
            U = from.U + (to.U - from.U) * t,
            V = from.V + (to.V - from.V) * t,
            W = from.W + (to.W - from.W) * t,
        };
    }

    /// <summary>True when two positions are the same point (Point6D has no equality operator).</summary>
    private static bool Same(in Point6D a, in Point6D b) =>
        a.X == b.X && a.Y == b.Y && a.Z == b.Z &&
        a.A == b.A && a.B == b.B && a.C == b.C &&
        a.U == b.U && a.V == b.V && a.W == b.W;
}
