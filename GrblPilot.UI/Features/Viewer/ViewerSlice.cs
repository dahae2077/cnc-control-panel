/*
 * ViewerSlice.cs - part of ioSender UI library
 *
 * Cutting the loaded path with a plane: whether only one side is drawn, which axis the plane cuts across,
 * where it stands, and the range its slider moves over.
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
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// The sectioning plane the viewer draws with: on or off, the axis it cuts across, where it stands, which
/// side is kept, and the range its slider travels over.
/// </summary>
/// <remarks>
/// The settings live on the viewer config, which is what the renderer reads and what the options panel
/// saves; this holds the rules that go with them — a switch moves the slider's ends, an axis moves them
/// again — and announces the surface members a change moves so one binding hears all of them.
/// </remarks>
internal sealed class ViewerSlice
{
    private readonly IGCodeViewerConfig _config;
    private readonly Func<ToolpathGeometry> _geometry;

    /// <summary>Drive a plane over the path the probe answers.</summary>
    /// <param name="config">Viewer options, where the plane's settings live.</param>
    /// <param name="geometry">The loaded toolpath.</param>
    public ViewerSlice(IGCodeViewerConfig config, Func<ToolpathGeometry> geometry)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
    }

    /// <summary>Raised with the surface members a change moves, so the view is told about each of them.</summary>
    public event EventHandler<IReadOnlyList<string>>? Changed;

    /// <summary>
    /// True while only one side of the plane is drawn, so what a step or a wall hides can be read (see
    /// <see cref="ToolpathSlice"/>).
    /// </summary>
    public bool SliceEnabled
    {
        get => _config.SliceEnabled;
        set
        {
            if (_config.SliceEnabled == value)
                return;

            _config.SliceEnabled = value;

            // The plane is driven against the loaded part, so its range is announced with it: switching the
            // slice on is what makes the range matter.
            Raise(nameof(SliceEnabled), nameof(SliceMinimum), nameof(SliceMaximum));
        }
    }

    /// <summary>Axis the plane cuts across: 0 = X, 1 = Y, 2 = Z.</summary>
    public int SliceAxis
    {
        get => _config.SliceAxis;
        set
        {
            if (_config.SliceAxis == value)
                return;

            _config.SliceAxis = value;
            Raise(nameof(SliceAxis), nameof(SliceMinimum), nameof(SliceMaximum));
        }
    }

    /// <summary>Where the plane stands, in machine coordinates on <see cref="SliceAxis"/>.</summary>
    public double SlicePosition
    {
        get => _config.SlicePosition;
        set
        {
            if (_config.SlicePosition.Equals(value))
                return;

            _config.SlicePosition = value;
            Raise(nameof(SlicePosition));
        }
    }

    /// <summary>True while what is kept is the part above the plane; false keeps the part below it.</summary>
    public bool SliceKeepAbove
    {
        get => _config.SliceKeepAbove;
        set
        {
            if (_config.SliceKeepAbove == value)
                return;

            _config.SliceKeepAbove = value;
            Raise(nameof(SliceKeepAbove));
        }
    }

    /// <summary>Lower end of the plane's travel: the part's own minimum on the axis it cuts.</summary>
    public double SliceMinimum => SliceBound(0);

    /// <summary>Upper end of the plane's travel: the part's own maximum on the axis it cuts.</summary>
    public double SliceMaximum => SliceBound(1);

    /// <summary>Say the range has moved, for a path that has just been loaded.</summary>
    public void RefreshRange() => Raise(nameof(SliceMinimum), nameof(SliceMaximum));

    /// <summary>One end of the range the plane moves over, along the axis it cuts.</summary>
    /// <remarks>
    /// Read off the loaded part: a plane driven outside it would draw everything or nothing, and the slider
    /// would spend most of its travel there. Without a part the range is a millimetre either side of zero,
    /// so the control is usable before anything is loaded.
    /// </remarks>
    private double SliceBound(int end)
    {
        ToolpathGeometry geometry = _geometry();

        if (geometry.IsEmpty)
            return end == 0 ? -1d : 1d;

        GcodeBoundingBox bounds = geometry.Bounds;

        double low = bounds.Min[_config.SliceAxis];
        double high = bounds.Max[_config.SliceAxis];

        // A part with no extent on this axis — a flat program cut on Z, say — would give a zero-width range,
        // which a slider cannot move in.
        if (low.Equals(high))
            return end == 0 ? low - 1d : high + 1d;

        return end == 0 ? low : high;
    }

    private void Raise(params string[] names) => Changed?.Invoke(this, names);
}
