/*
 * ViewerMeasureTool.cs - part of ioSender UI library
 *
 * The shape the viewer's measurement tool takes — a distance over two points, or an angle over three —
 * saved with the rest of the viewer's options so the tool comes back the way the operator left it.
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

using GrblPilot.Core.GCode.Viewer;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// Which measurement the tool takes: a distance over two points, or an angle over three.
/// </summary>
/// <remarks>
/// The choice lives on the viewer config, which is what the options panel saves; this holds the members
/// the pane reads it through — the two radio buttons show themselves off it — and says which of them a
/// change moves, so a click really moves the radio group.
/// </remarks>
internal sealed class ViewerMeasureTool
{
    private readonly IGCodeViewerConfig _config;

    /// <summary>Shape the tool of the viewer whose options are <paramref name="config"/>.</summary>
    public ViewerMeasureTool(IGCodeViewerConfig config) =>
        _config = config ?? throw new ArgumentNullException(nameof(config));

    /// <summary>Raised with the surface members a change moves, so the view is told about each of them.</summary>
    public event EventHandler<IReadOnlyList<string>>? Changed;

    /// <summary>Shape the measurement tool takes (see <see cref="ViewerMeasureMode"/>).</summary>
    public ViewerMeasureMode MeasureMode
    {
        get => _config.MeasureMode;
        set
        {
            if (_config.MeasureMode == value)
                return;

            _config.MeasureMode = value;
            Raise(nameof(MeasureMode), nameof(IsMeasureDistance), nameof(IsMeasureAngle));
        }
    }

    /// <summary>True while the tool takes a distance over two points (radio button display).</summary>
    public bool IsMeasureDistance => MeasureMode == ViewerMeasureMode.Distance;

    /// <summary>True while the tool takes an angle over three points (radio button display).</summary>
    public bool IsMeasureAngle => MeasureMode == ViewerMeasureMode.Angle;

    /// <summary>Take a distance over two points. The radio's own command, so a click really moves the mode.</summary>
    /// <remarks>
    /// The radios are display plus a command rather than a two-way <c>IsChecked</c>: WPF's radio-group
    /// housekeeping travels back through a two-way binding and would move the setting on its own (defect
    /// D1 — see the shell's audit of every radio group).
    /// </remarks>
    public void SetDistance() => MeasureMode = ViewerMeasureMode.Distance;

    /// <summary>Take an angle over three points.</summary>
    public void SetAngle() => MeasureMode = ViewerMeasureMode.Angle;

    private void Raise(params string[] names) => Changed?.Invoke(this, names);
}
