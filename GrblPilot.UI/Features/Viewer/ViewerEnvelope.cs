/*
 * ViewerEnvelope.cs - part of ioSender UI library
 *
 * The machine's travel limits as a box the viewport can draw, rebuilt only when they change.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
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
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.Machine;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// The machine's travel limits, as a box in machine coordinates for the viewport to draw — or nothing
/// while the controller has not reported them.
/// </summary>
/// <remarks>
/// <para>
/// The machine origin is the front-left corner on top of the travel, so the reachable box is X/Y in
/// <c>[0, travel]</c> and Z in <c>[-travel, 0]</c>. It is rebuilt only when the limits change, because
/// the renderer asks for it every frame.
/// </para>
/// <para>
/// Nothing is announced when the limits arrive, which is deliberate and is how the viewer has always
/// behaved: the box is read while a frame is being drawn, so a frame drawn after the controller reports
/// its travel already shows it.
/// </para>
/// </remarks>
internal sealed class ViewerEnvelope
{
    private readonly IMachineState _machine;

    private GcodeBoundingBox? _box;
    private Point6D _travel;

    public ViewerEnvelope(IMachineState machine) =>
        _machine = machine ?? throw new ArgumentNullException(nameof(machine));

    /// <summary>The reachable box in machine coordinates, or null while the limits are unknown.</summary>
    public GcodeBoundingBox? Box
    {
        get
        {
            Point6D travel = _machine.MaxTravel;

            if (_box != null && SameTravel(travel, _travel))
                return _box;

            _travel = travel;

            if (travel.X <= 0d && travel.Y <= 0d && travel.Z <= 0d)
            {
                _box = null;
                return null;
            }

            var box = new GcodeBoundingBox();
            box.AddPoint(new Point3D(0d, 0d, -travel.Z));
            box.AddPoint(new Point3D(travel.X, travel.Y, 0d));
            box.Conclude();

            _box = box;

            return _box;
        }
    }

    /// <summary>True when the machine's travel limits are known.</summary>
    public bool IsKnown => Box != null;

    /// <summary>True when two travel limits describe the same box.</summary>
    private static bool SameTravel(Point6D a, Point6D b) =>
        a.X == b.X && a.Y == b.Y && a.Z == b.Z;
}
