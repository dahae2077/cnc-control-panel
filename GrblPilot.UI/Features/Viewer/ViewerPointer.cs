/*
 * ViewerPointer.cs - part of ioSender UI library
 *
 * What the pointer is over in the toolpath view: the point of the path it names, and the two-point
 * measurement the operator takes from it.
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

using System.Numerics;
using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// Where the pointer is on the toolpath: the point of the path it names, and the measurement taken
/// between two of them.
/// </summary>
/// <remarks>
/// <para>
/// Read on demand rather than held: what is drawn is the path and the camera of the moment, so
/// <see cref="Track"/> and <see cref="Mark"/> are handed the three things a pick needs — the snapshot,
/// the camera and the size of the pane. Nothing here builds a program or moves a camera.
/// </para>
/// <para>
/// The readout and the measurement are one mode, and turning it off is turning off what it holds — see
/// <see cref="OnConfigChanged"/>. A new program also drops them, but that is the view model's to do,
/// because it is the view model that knows a new path has arrived.
/// </para>
/// </remarks>
internal sealed partial class ViewerPointer : ObservableObject, IDisposable
{
    /// <summary>
    /// How far from the pointer, in pixels, the path may be for the pointer to count as being on it.
    /// </summary>
    /// <remarks>
    /// Generous on purpose: the operator aims at a corner they can see, and a line is a hard thing to
    /// hit. Too generous would snap to the pass beside the one aimed at, which on a fine raster is a
    /// fraction of a millimetre away — ten pixels is about the width of a fingertip at the scales a part
    /// is normally viewed at.
    /// </remarks>
    private const double PickRadiusPixels = 10d;

    private readonly IGCodeViewerConfig _config;

    public ViewerPointer(IGCodeViewerConfig config)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));

        // The readout and the measurement are one mode, and switching it off drops what it was holding.
        _config.PropertyChanged += OnConfigChanged;
    }

    /// <summary>
    /// The point of the toolpath under the pointer, or null when the pointer is not over it. What the
    /// viewport's pointer readout names.
    /// </summary>
    [ObservableProperty]
    private ToolpathHit? _hover;

    /// <summary>
    /// The measurement the operator has taken between two points of the path, or null while none is
    /// being taken.
    /// </summary>
    [ObservableProperty]
    private ViewerMeasurement? _measurement;

    /// <summary>
    /// Point the readout at what is under <paramref name="screen"/>: the nearest point of the path, or
    /// nothing when the pointer is not near it.
    /// </summary>
    /// <param name="geometry">Toolpath the pointer is over.</param>
    /// <param name="camera">Camera it is drawn with.</param>
    /// <param name="viewport">Render surface size.</param>
    /// <param name="screen">Pointer position in pixels, from the top left corner of the viewport.</param>
    /// <remarks>
    /// Named for the tracking rather than for what it sets, because this also <em>has</em> the readout
    /// (<see cref="Hover"/>) and a member of the same name cannot exist beside it.
    /// </remarks>
    public void Track(ToolpathGeometry geometry, ViewerCamera camera, ViewportSize viewport, Vector2 screen) =>
        Hover = viewport.IsEmpty
            ? null
            : ToolpathPicker.Pick(geometry, camera, viewport, screen, PickRadiusPixels);

    /// <summary>Forget the point under the pointer: the pointer has left the viewport.</summary>
    public void Leave() => Hover = null;

    /// <summary>
    /// Take the point of the path under <paramref name="screen"/> as a measurement point: the first press
    /// sets the anchor, the second one closes the measurement, and a third starts a new one.
    /// </summary>
    /// <param name="geometry">Toolpath the pointer is over.</param>
    /// <param name="camera">Camera it is drawn with.</param>
    /// <param name="viewport">Render surface size.</param>
    /// <param name="screen">Pointer position in pixels, from the top left corner of the viewport.</param>
    /// <remarks>
    /// A press that is not near the path is ignored rather than taken as a point of its own: these are the
    /// program's coordinates, and one invented from a screen position — which stands for a whole ray
    /// through the scene — would be a number the part cannot confirm.
    /// </remarks>
    public void Mark(ToolpathGeometry geometry, ViewerCamera camera, ViewportSize viewport, Vector2 screen)
    {
        if (viewport.IsEmpty)
            return;

        if (ToolpathPicker.Pick(geometry, camera, viewport, screen, PickRadiusPixels) is not { } hit)
            return;

        Measurement = Measurement is { IsComplete: false } open
            ? open.MeasuredTo(hit.Position)
            : new ViewerMeasurement(hit.Position, End: null);
    }

    /// <summary>Forget both the point under the pointer and the measurement taken from it.</summary>
    public void Clear()
    {
        Hover = null;
        Measurement = null;
    }

    /// <summary>One of the viewer's own options changed; the readout follows the one that is its own.</summary>
    private void OnConfigChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(IGCodeViewerConfig.ShowMeasurement) || _config.ShowMeasurement)
            return;

        // The readout and the measurement are a mode: switching it off drops the points it was holding, or
        // they would be back the next time it was switched on — measuring a part the operator has long
        // since stopped looking at.
        Clear();
    }

    public void Dispose() => _config.PropertyChanged -= OnConfigChanged;
}
