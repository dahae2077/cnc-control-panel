/*
 * ViewerNavigation.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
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

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>Mouse button a navigation gesture starts with.</summary>
public enum ViewerButton
{
    Left,
    Middle,
    Right
}

/// <summary>What a mouse drag does to the camera.</summary>
public enum ViewerDrag
{
    /// <summary>The drag is not a navigation gesture; the view must not move.</summary>
    None,

    /// <summary>Turn the part around (the middle button).</summary>
    Rotate,

    /// <summary>Slide the part with the pointer (Ctrl and the middle button).</summary>
    Pan,

    /// <summary>Move the camera closer/further by dragging (Shift and the middle button).</summary>
    Zoom
}

/// <summary>
/// The mouse map of the toolpath viewport: which drag does what, and how far.
/// </summary>
/// <remarks>
/// <para>
/// It is SolidWorks' map, because that is the muscle memory a CNC operator arrives with: the
/// <b>middle button</b> is the whole of the navigation — drag to rotate, Ctrl + drag to pan,
/// Shift + drag to zoom — and neither the left nor the right button is a navigation gesture, so a
/// left press is free for the view cube and for whatever the pane grows later. Scrolling the wheel
/// zooms about the pointer, and double-clicking the middle button frames the part.
/// </para>
/// <para>
/// The policy lives here rather than in the WPF control so that it can be tested without a window
/// and without injecting input: a mouse map that quietly disagrees with its own tooltip is not
/// something a screenshot can show.
/// </para>
/// </remarks>
public static class ViewerNavigation
{
    /// <summary>Pixels of drag that add up to one wheel notch of zoom.</summary>
    /// <remarks>
    /// A drag is a longer gesture than a notch, so it is deliberately more sensitive than the
    /// wheel: a quarter of a 1200-pixel pane is worth ten notches, which is about 2.6 times.
    /// </remarks>
    public const double DragZoomPixelsPerNotch = 30d;

    /// <summary>What a press of <paramref name="button"/> starts, given the modifier keys held.</summary>
    /// <param name="button">Button that went down.</param>
    /// <param name="control">Ctrl was held.</param>
    /// <param name="shift">Shift was held.</param>
    public static ViewerDrag DragFor(ViewerButton button, bool control, bool shift)
    {
        if (button != ViewerButton.Middle)
            return ViewerDrag.None;

        if (control)
            return ViewerDrag.Pan;

        // Ctrl wins when both are held: it is the one that keeps the part on screen.
        return shift ? ViewerDrag.Zoom : ViewerDrag.Rotate;
    }

    /// <summary>Wheel notches a horizontal drag is worth: dragging right zooms in.</summary>
    /// <param name="dxPixels">Horizontal drag since the last frame, in pixels.</param>
    public static double ZoomNotchesForDrag(double dxPixels) =>
        dxPixels / DragZoomPixelsPerNotch;

    /// <summary>One notch of the wheel, in the units a wheel event reports.</summary>
    public const int WheelUnitsPerNotch = 120;

    /// <summary>
    /// Wheel notches a raw wheel delta stands for.
    /// </summary>
    /// <param name="delta">Delta as the input event reports it: 120 per notch, and a fraction of
    /// that on a high-resolution wheel.</param>
    /// <remarks>
    /// The camera counts notches. Handing it the raw units instead made one click of the wheel a
    /// hundred and twenty notches — a jump straight into the part, and straight back out of it.
    /// </remarks>
    public static double WheelNotches(int delta) => delta / (double)WheelUnitsPerNotch;

    /// <summary>
    /// Apply one frame of a drag to the camera.
    /// </summary>
    /// <param name="camera">Camera to move.</param>
    /// <param name="drag">Gesture the drag is, from <see cref="DragFor"/>.</param>
    /// <param name="dxPixels">Horizontal pointer movement since the previous frame.</param>
    /// <param name="dyPixels">Vertical pointer movement since the previous frame.</param>
    /// <param name="viewport">Render surface size.</param>
    /// <remarks>
    /// The deltas are per frame rather than from where the drag started, so a gesture can be
    /// slowed down, reversed or interrupted without the view catching up in one jump.
    /// </remarks>
    public static void Apply(ViewerCamera camera, ViewerDrag drag,
                             double dxPixels, double dyPixels, ViewportSize viewport)
    {
        ArgumentNullException.ThrowIfNull(camera);

        switch (drag)
        {
            case ViewerDrag.Rotate:
                camera.Orbit(dxPixels, dyPixels);
                break;

            case ViewerDrag.Pan:
                camera.Pan(dxPixels, dyPixels, viewport);
                break;

            case ViewerDrag.Zoom:
                // About the target, not the pointer: a dynamic zoom that re-aimed itself while the
                // pointer crossed the pane would slide the part sideways as it grew.
                camera.Zoom(ZoomNotchesForDrag(dxPixels));
                break;
        }
    }
}
