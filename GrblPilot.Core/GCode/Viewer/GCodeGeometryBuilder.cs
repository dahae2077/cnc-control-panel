/*
 * GCodeGeometryBuilder.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-04 / Io Engineering (Terje Io)
 */

/*
BSD 3-Clause License

Copyright (c) 2017-2025, Io Engineering (Terje Io)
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

using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.Machine;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// Default <see cref="IGCodeGeometryBuilder"/>: emulates the program from the origin and
/// collects the resolved moves, expanding arcs and splines along the way.
/// </summary>
/// <remarks>
/// The emulator is obtained from <paramref name="emulatorFactory"/> for every build. It holds
/// per-run modal state (machine position, plane, distance mode), so a shared instance would
/// interleave two builds — and the viewer builds geometry on a background thread.
/// </remarks>
public sealed class GCodeGeometryBuilder : IGCodeGeometryBuilder
{
    /// <summary>Coordinate systems a program can select: G54 to G59.3.</summary>
    private const int CoordinateSystemCount = WorkCoordinateSystems.Count;

    private readonly Func<IGCodeEmulator> _emulatorFactory;
    private readonly IWorkOffsetSource _workOffsets;
    private readonly IMachineState _machine;
    private readonly IToolLengthSource _toolLengths;

    public GCodeGeometryBuilder(Func<IGCodeEmulator> emulatorFactory, IWorkOffsetSource workOffsets,
                                IMachineState machine, IToolLengthSource toolLengths)
    {
        _emulatorFactory = emulatorFactory
            ?? throw new ArgumentNullException(nameof(emulatorFactory));

        _workOffsets = workOffsets ?? throw new ArgumentNullException(nameof(workOffsets));
        _machine = machine ?? throw new ArgumentNullException(nameof(machine));
        _toolLengths = toolLengths ?? throw new ArgumentNullException(nameof(toolLengths));
    }

    /// <inheritdoc/>
    public ToolpathGeometry Build(IReadOnlyList<GCodeToken> tokens, IGCodeViewerConfig config)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(config);

        if (tokens.Count == 0)
            return ToolpathGeometry.Empty;

        var accumulator = new ToolpathAccumulator(config.MinDistance);
        IGCodeEmulator emulator = _emulatorFactory();

        // Always emulate from the origin: the viewer shows the program as written, not where
        // the machine happens to sit. (Arcs cache their centre on first use, so the same token
        // list must always be emulated from the same start position.)
        emulator.SetStartPosition(new Point3D(0d, 0d, 0d));

        // Hand the emulator the offsets the controller reported, so a program that selects
        // G54…G59.3 is drawn in the machine frame rather than at the origin.
        for (int coordinateSystem = 1; coordinateSystem <= CoordinateSystemCount; coordinateSystem++)
            emulator.SetWorkOffset(coordinateSystem, _workOffsets.GetOffset(coordinateSystem));

        // …and the operator's tool table, which is where a program's G43 H… finds its length: the
        // controller reports its work offsets, not the lengths of the tools.
        foreach ((int tool, double length) in _toolLengths.GetToolLengths())
            emulator.SetToolLength(tool, length);

        // …and the G92 the machine is already applying. An operator who zeroed the axes with G92
        // moved the program's origin, so without this the viewer would draw the whole program
        // that far away from where the tool will cut it.
        Point6D g92 = _machine.GetG92Offset();
        emulator.SetG92Offset(new Point3D(g92.X, g92.Y, g92.Z));

        // Curves are already subdivided by the emulator, which owns the coordinate-system
        // transform; this layer only classifies and accumulates.
        foreach (RunAction action in emulator.Execute(tokens, config.ArcResolution))
        {
            // Modal-only blocks carry no motion. The emulator filters most of them, but the
            // geometry path must not depend on that filter staying exactly as it is.
            if (action.Token.Command == Commands.Undefined)
                continue;

            if (!HasExtent(action))
                continue;

            accumulator.AddMove(Radial(action.End, emulator.LatheMode), action.LineNumber,
                                ClassifyMove(action), action.UnitFactor,
                                isRapid: action.Token.Command == Commands.G0, feed: action.Feed);
        }

        return accumulator.ToGeometry(emulator.LatheMode);
    }

    /// <summary>
    /// A move's end point as the renderer draws it.
    /// </summary>
    /// <remarks>
    /// A lathe program in diameter mode names X as the work's diameter (<c>G7</c>), and what is drawn
    /// is the part's cross section — so the coordinate that goes into the path is the radius. Only X:
    /// the tool really does travel along Z as it was written. The geometry carries the mode on, so the
    /// positions the controller reports can be put in the same frame.
    /// </remarks>
    private static Point3D Radial(Point3D point, LatheMode latheMode) => latheMode switch
    {
        LatheMode.Diameter => new Point3D(point.X * 0.5d, point.Y, point.Z),
        _ => point,
    };

    /// <summary>True when the move actually changes the position.</summary>
    private static bool HasExtent(in RunAction action) =>
        action.Start.X != action.End.X
        || action.Start.Y != action.End.Y
        || action.Start.Z != action.End.Z;

    /// <summary>Classify a resolved move the way the viewer colours it.</summary>
    private static ToolpathMoveType ClassifyMove(in RunAction action)
    {
        if (action.IsRetract)
            return ToolpathMoveType.Retract;

        return action.Token.Command switch
        {
            Commands.G1 or Commands.G2 or Commands.G3
                or Commands.G5 or Commands.G5_1
                or Commands.G33 or Commands.G76 => ToolpathMoveType.Cut,
            _ => ToolpathMoveType.Rapid
        };
    }
}
