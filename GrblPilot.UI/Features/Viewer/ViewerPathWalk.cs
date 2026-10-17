/*
 * ViewerPathWalk.cs - part of ioSender UI library
 *
 * What one walk over the loaded path finds — where it leaves the machine's travel, and how far it goes —
 * held until the path or the travel it was walked against is replaced.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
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

using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// The answer to one walk over the loaded toolpath: the moves that leave the machine's travel, and how far
/// the cutting and rapid moves go.
/// </summary>
/// <remarks>
/// Held rather than walked on every read: the viewport readout asks for these on each frame, and a fresh
/// walk of a 50,000-move program per frame is work the answer does not need. What the walk is made against
/// is read here all the same, because the machine's travel arrives when the controller says so — in no
/// particular order relative to the program — so a read walks again only when one of the two has been
/// replaced (the envelope box itself is rebuilt only when the limits change).
/// </remarks>
internal sealed class ViewerPathWalk
{
    private readonly Func<ToolpathGeometry> _geometry;
    private readonly Func<GcodeBoundingBox?> _envelope;

    private (ToolpathGeometry Geometry, GcodeBoundingBox? Envelope, IReadOnlyList<TravelOverrun> Overruns,
             double CutLength, double RapidLength) _walk =
        (ToolpathGeometry.Empty, null, [], 0d, 0d);

    /// <summary>Walk whatever the two probes answer when a read asks for it.</summary>
    /// <param name="geometry">The loaded toolpath.</param>
    /// <param name="envelope">The machine's travel, or null while it is unknown.</param>
    public ViewerPathWalk(Func<ToolpathGeometry> geometry, Func<GcodeBoundingBox?> envelope)
    {
        _geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
        _envelope = envelope ?? throw new ArgumentNullException(nameof(envelope));
    }

    /// <summary>
    /// The moves of the loaded program that leave the machine's travel, in program order. Empty while the
    /// controller has not said how far the machine goes.
    /// </summary>
    public IReadOnlyList<TravelOverrun> Overruns
    {
        get
        {
            Refresh();
            return _walk.Overruns;
        }
    }

    /// <summary>How far the loaded program's cutting moves travel, in millimetres.</summary>
    public double CutLength
    {
        get
        {
            Refresh();
            return _walk.CutLength;
        }
    }

    /// <summary>How far the loaded program's rapid moves travel, in millimetres.</summary>
    public double RapidLength
    {
        get
        {
            Refresh();
            return _walk.RapidLength;
        }
    }

    /// <summary>
    /// Walk the loaded toolpath, when it or the machine's travel is not what the last walk was made
    /// against. Nothing is walked when neither has moved, so this is cheap between frames.
    /// </summary>
    /// <returns>True when it walked, false when what it would walk is what it already holds.</returns>
    public bool Refresh()
    {
        ToolpathGeometry geometry = _geometry();
        GcodeBoundingBox? envelope = _envelope();

        if (ReferenceEquals(_walk.Geometry, geometry) && ReferenceEquals(_walk.Envelope, envelope))
            return false;

        _walk = (geometry, envelope, TravelLimits.Overruns(geometry, envelope),
            ToolpathMotion.LengthOf(geometry, ToolpathMoveType.Cut),
            ToolpathMotion.LengthOf(geometry, ToolpathMoveType.Rapid));

        return true;
    }
}
