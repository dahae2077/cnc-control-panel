/*
 * ViewerPointer.cs - part of ioSender UI library
 *
 * What the pointer is over in the toolpath view: the point of the path it names, and the measurements
 * the operator takes from it.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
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

using System.Collections.ObjectModel;
using System.Numerics;
using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// Where the pointer is on the toolpath: the point of the path it names, and the measurements taken
/// from it.
/// </summary>
/// <remarks>
/// <para>
/// Read on demand rather than held: what is drawn is the path and the camera of the moment, so
/// <see cref="Track"/> and <see cref="Mark"/> are handed the three things a pick needs — the snapshot,
/// the camera and the size of the pane. Nothing here builds a program or moves a camera.
/// </para>
/// <para>
/// A measurement closes itself the moment it has as many points as its mode needs
/// (<see cref="IGCodeViewerConfig.MeasureMode"/>), and goes to <see cref="Measurements"/> to stay drawn
/// and listed; the next mark starts a new one. What is left in <see cref="Pending"/> is therefore only
/// ever the points picked so far — the shape the operator is half way through, which the readout reads
/// against the point under the pointer.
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
    /// The measurements the operator has taken, in the order they were closed. They stay until they are
    /// deleted, so several can be read side by side.
    /// </summary>
    public ObservableCollection<ViewerMeasurement> Measurements { get; } = [];

    /// <summary>
    /// The measurement being taken — the points picked so far, fewer than its mode needs — or null while
    /// none is.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Measurement))]
    [NotifyPropertyChangedFor(nameof(HasMeasurement))]
    private ViewerMeasurement? _pending;

    /// <summary>
    /// The measurement the readout reads against: the one being taken, or — once one has been closed —
    /// the last one taken.
    /// </summary>
    /// <remarks>
    /// Null only while the operator has not picked anything: an unfinished measurement is a reading of
    /// its own, which is what makes "how far from this corner" answerable between two clicks.
    /// </remarks>
    public ViewerMeasurement? Measurement =>
        Pending ?? (Measurements.Count > 0 ? Measurements[^1] : null);

    /// <summary>True while there is a measurement to draw — one being taken, or one already taken.</summary>
    public bool HasMeasurement => Measurement is not null;

    /// <summary>
    /// The point of the toolpath under the pointer, or null when the pointer is not over it. What the
    /// viewport's pointer readout names.
    /// </summary>
    [ObservableProperty]
    private ToolpathHit? _hover;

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
    /// <summary>
    /// The point of the path under <paramref name="screen"/>, or null when none is near enough.
    /// </summary>
    /// <param name="geometry">Toolpath the pointer is over.</param>
    /// <param name="camera">Camera it is drawn with.</param>
    /// <param name="viewport">Render surface size.</param>
    /// <param name="screen">Pointer position in pixels, from the top left corner of the viewport.</param>
    /// <remarks>
    /// Read on demand and not held: a caller that wants the point itself — the pane asking which program
    /// line is under a click — has no use for the readout, and holding it would leave the readout naming a
    /// point the pointer has since left.
    /// </remarks>
    public ToolpathHit? Pick(ToolpathGeometry geometry, ViewerCamera camera, ViewportSize viewport,
                             Vector2 screen) =>
        viewport.IsEmpty ? null : ToolpathPicker.Pick(geometry, camera, viewport, screen, PickRadiusPixels);

    public void Track(ToolpathGeometry geometry, ViewerCamera camera, ViewportSize viewport, Vector2 screen) =>
        Hover = Pick(geometry, camera, viewport, screen);

    /// <summary>Forget the point under the pointer: the pointer has left the viewport.</summary>
    public void Leave() => Hover = null;

    /// <summary>
    /// Take the point of the path under <paramref name="screen"/> as the next point of the measurement
    /// being taken: the first mark starts one, and the mark that gives it as many points as its mode
    /// needs closes it and puts it in <see cref="Measurements"/>.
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

        ViewerMeasurement next = Pending is { } open
            ? open.Extended(hit.Position)
            : ViewerMeasurement.StartingAt(_config.MeasureMode, hit.Position);

        if (!next.IsComplete)
        {
            Pending = next;
            return;
        }

        Measurements.Add(next);
        Pending = null;
        NotifyMeasurementsChanged();
    }

    /// <summary>Forget one of the measurements taken, leaving the rest as they were.</summary>
    /// <param name="measurement">The measurement to drop.</param>
    /// <returns>True when it was one of the measurements held.</returns>
    public bool Remove(ViewerMeasurement measurement)
    {
        if (!Measurements.Remove(measurement))
            return false;

        NotifyMeasurementsChanged();
        return true;
    }

    /// <summary>
    /// Forget the point under the pointer, the measurement being taken, and every measurement taken.
    /// </summary>
    public void Clear()
    {
        Hover = null;
        Pending = null;

        if (Measurements.Count == 0)
            return;

        Measurements.Clear();
        NotifyMeasurementsChanged();
    }

    /// <summary>
    /// Re-announce what a change to the measurement list means: the collection notifies for itself, but
    /// the readings derived from it (<see cref="Measurement"/>, <see cref="HasMeasurement"/>) do not.
    /// </summary>
    private void NotifyMeasurementsChanged()
    {
        OnPropertyChanged(nameof(Measurement));
        OnPropertyChanged(nameof(HasMeasurement));
    }

    /// <summary>One of the viewer's own options changed; the readout follows the ones that are its own.</summary>
    private void OnConfigChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IGCodeViewerConfig.MeasureMode))
        {
            // The points picked so far were picked for the other shape: half of a distance is not half of
            // an angle, so the measurement being taken starts over. What is already taken is left alone —
            // those measurements are complete and keep their own mode.
            Pending = null;
            return;
        }

        if (e.PropertyName != nameof(IGCodeViewerConfig.ShowMeasurement) || _config.ShowMeasurement)
            return;

        // The readout and the measurement are a mode: switching it off drops the points it was holding, or
        // they would be back the next time it was switched on — measuring a part the operator has long
        // since stopped looking at.
        Clear();
    }

    public void Dispose() => _config.PropertyChanged -= OnConfigChanged;
}
