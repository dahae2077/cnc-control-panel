/*
 * ViewerMeasurePane.cs - part of ioSender UI library
 *
 * What the pointer is over and what the operator has measured with it.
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
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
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
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// The measurement tool: what the pointer is over, what has been measured, and the two things the
/// operator does with a measurement — read it and delete it.
/// </summary>
/// <remarks>
/// The state is held by collaborators: the pointer and its hit (<see cref="ViewerPointer"/>), the tool's
/// shape (<see cref="ViewerMeasureTool"/>), and the listing of what was taken
/// (<see cref="ViewerMeasurementListing"/>). This pane decides what follows from a change in them and
/// re-publishes each result under the name the view binds to.
///
/// The path is read through the two providers rather than held: a pointer reading, a picked line and a
/// measured point are all "where in the toolpath is this screen point", and the toolpath and the camera
/// belong to the view model that owns this pane.
/// </remarks>
public sealed partial class ViewerMeasurePane : ObservableObject, IDisposable
{
    private readonly ViewerPointer _pointer;
    private readonly ViewerMeasurementListing _listing;
    private readonly ViewerMeasureTool _tool;
    private readonly IClipboardService _clipboard;
    private readonly Func<ToolpathGeometry> _geometry;
    private readonly Func<ViewerCameraController> _camera;

    private uint _highlightedLine;

    /// <summary>
    /// Raised with the program line of the path under the pointer, when the operator asks the pane for it
    /// (a Ctrl+click, or a double click on the path).
    /// </summary>
    /// <remarks>
    /// An event and not a property: the same line can be asked for twice, and a repeated value announces
    /// nothing. What listens is the shell, which is where the pane and the program listing meet — neither
    /// of them knows about the other.
    /// </remarks>
    public event EventHandler<uint>? LinePicked;

    internal ViewerMeasurePane(ViewerPointer pointer, ViewerMeasurementListing listing, ViewerMeasureTool tool,
                               IClipboardService clipboard, Func<ToolpathGeometry> geometry,
                               Func<ViewerCameraController> camera)
    {
        _pointer = pointer;
        _listing = listing;
        _tool = tool;
        _clipboard = clipboard;
        _geometry = geometry;
        _camera = camera;

        // The listing is a line per measurement, and a line carries the two actions that take it, so it is
        // rebuilt out of the measurements whenever one is taken or dropped.
        _pointer.PropertyChanged += OnPointerChanged;
        _pointer.Measurements.CollectionChanged += (_, _) => RebuildRows();
        _tool.Changed += OnToolChanged;
    }

    // ── What the pointer is over ────────────────────────────────

    /// <summary>
    /// The point of the toolpath under the pointer, or null when the pointer is not over it. What the
    /// viewport's pointer readout names.
    /// </summary>
    public ToolpathHit? Hover => _pointer.Hover;

    /// <summary>
    /// The measurements the operator has taken, in the order they were closed. They stay until they are
    /// deleted, so a set of features can be read side by side; the renderer draws every one of them.
    /// </summary>
    public ObservableCollection<ViewerMeasurement> Measurements => _pointer.Measurements;

    /// <summary>
    /// The measurements as the listing shows them: one line each, numbered, carrying that line's copy and
    /// delete (see <see cref="ViewerMeasurementListing"/>).
    /// </summary>
    public ObservableCollection<ViewerMeasurementRow> MeasurementRows => _listing.Rows;

    /// <summary>
    /// The measurement being taken — the points picked so far, fewer than its mode needs — or null while
    /// none is.
    /// </summary>
    public ViewerMeasurement? Pending => _pointer.Pending;

    /// <summary>
    /// The measurement the readout reads against: the one being taken, or the last one taken.
    /// </summary>
    public ViewerMeasurement? Measurement => _pointer.Measurement;

    /// <summary>True while there is a measurement to draw.</summary>
    public bool HasMeasurement => _pointer.HasMeasurement;

    /// <summary>
    /// The program line the listing has selected, whose move is drawn emphasized on the path — or 0 while
    /// nothing is selected.
    /// </summary>
    /// <remarks>
    /// Set by the shell from the listing's own selection, which is the only thing that knows which line the
    /// operator is reading. The move itself is found while the path is projected rather than here: the
    /// projector walks every move anyway, so comparing each one's line to this is part of a walk that was
    /// going to happen.
    /// </remarks>
    public uint HighlightedLine
    {
        get => _highlightedLine;
        set
        {
            if (_highlightedLine == value)
                return;

            _highlightedLine = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Ask which program line of the path is under <paramref name="screen"/>, and say so
    /// (<see cref="PickLine"/>) when there is one. A press off the path says nothing: the pane is not the
    /// program, and a line invented from a screen position would be one the machine does not run.
    /// </summary>
    /// <param name="screen">Pointer position in pixels, from the top left corner of the viewport.</param>
    public void PickLine(Vector2 screen)
    {
        if (_pointer.Pick(_geometry(), _camera().Camera, _camera().Viewport, screen) is { } hit)
            LinePicked?.Invoke(this, hit.LineNumber);
    }

    /// <summary>
    /// Point the readout at what is under <paramref name="screen"/>: the nearest point of the loaded
    /// toolpath, or nothing when the pointer is not near it.
    /// </summary>
    /// <param name="screen">Pointer position in pixels, from the top left corner of the viewport.</param>
    public void TrackPointer(Vector2 screen) =>
        _pointer.Track(_geometry(), _camera().Camera, _camera().Viewport, screen);

    /// <summary>Forget the point under the pointer: the pointer has left the viewport.</summary>
    public void EndHover() => _pointer.Leave();

    /// <summary>
    /// Take the point of the path under <paramref name="screen"/> as the next point of the measurement
    /// being taken. The mark that gives it as many points as its mode needs closes it, and it stays drawn
    /// and listed until it is deleted.
    /// </summary>
    /// <param name="screen">Pointer position in pixels, from the top left corner of the viewport.</param>
    public void MarkMeasurementPoint(Vector2 screen) =>
        _pointer.Mark(_geometry(), _camera().Camera, _camera().Viewport, screen);

    /// <summary>Forget the measurements taken, and the one being taken.</summary>
    [RelayCommand]
    private void ClearMeasurement() => _pointer.Clear();

    /// <summary>Put every measurement's numbers on the clipboard, one to a line.</summary>
    [RelayCommand]
    private void CopyMeasurements() => _clipboard.SetText(_listing.Report(_pointer.Measurements));

    // ── The tool's shape ────────────────────────────────────────

    /// <summary>
    /// Shape the measurement tool takes (see <see cref="ViewerMeasureTool"/>). Saved with the rest of the
    /// viewer's options, so the tool comes back the way the operator left it.
    /// </summary>
    public ViewerMeasureMode MeasureMode
    {
        get => _tool.MeasureMode;
        set => _tool.MeasureMode = value;
    }

    /// <summary>True while the measurement tool takes a distance over two points (radio button display).</summary>
    public bool IsMeasureDistance => _tool.IsMeasureDistance;

    /// <summary>True while the measurement tool takes an angle over three points (radio button display).</summary>
    public bool IsMeasureAngle => _tool.IsMeasureAngle;

    /// <summary>Take a distance over two points. The radio's own command, so a click really moves the mode.</summary>
    [RelayCommand]
    private void SetMeasureDistance() => _tool.SetDistance();

    /// <summary>Take an angle over three points.</summary>
    [RelayCommand]
    private void SetMeasureAngle() => _tool.SetAngle();

    // ── What a collaborator's change means for the surface ──────

    /// <summary>Re-announce the pointer's change under the name the view binds to.</summary>
    private void OnPointerChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) =>
        OnPropertyChanged(e.PropertyName);

    /// <summary>A measure-tool change speaks in surface names: pass each of them on as it is.</summary>
    private void OnToolChanged(object? sender, IReadOnlyList<string> names)
    {
        foreach (string name in names)
            OnPropertyChanged(name);
    }

    /// <summary>Rebuild the listing: one numbered line per measurement, with that line's own actions.</summary>
    private void RebuildRows() =>
        _listing.Rebuild(_pointer.Measurements, measurement => _pointer.Remove(measurement));

    public void Dispose()
    {
        _pointer.PropertyChanged -= OnPointerChanged;
        _tool.Changed -= OnToolChanged;
        _pointer.Dispose();
    }
}
