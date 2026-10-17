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

    /// <summary>Slide the part with the pointer.</summary>
    Pan,

    /// <summary>Turn the part around, the way a CAD viewer does.</summary>
    Rotate
}

/// <summary>What a click on the path asks the view for.</summary>
public enum ViewerClick
{
    /// <summary>The click asks for nothing: the pointing tool is off and no line was asked for.</summary>
    None,

    /// <summary>Take the point of the path under the click as a measurement point.</summary>
    Measure,

    /// <summary>Move the program listing to the line of the path under the click.</summary>
    PickLine
}

/// <summary>
/// The mouse map of the toolpath viewport: which drag does what.
/// </summary>
/// <remarks>
/// <para>
/// Deliberately the plainest map there is — <b>left drags pan, right drags rotate</b>, the wheel
/// zooms about the pointer, and no modifier key has to be held for any of it. The middle button
/// rotates as well, because that is the muscle memory a SolidWorks-trained operator arrives with.
/// </para>
/// <para>
/// The policy lives here rather than in the WPF control so that it can be tested without a window
/// and without injecting input: a mouse map that quietly disagrees with its own tooltip is not
/// something a screenshot can show.
/// </para>
/// </remarks>
public static class ViewerNavigation
{
    /// <summary>What a press of <paramref name="button"/> starts.</summary>
    /// <param name="button">Button that went down.</param>
    public static ViewerDrag DragFor(ViewerButton button) => button switch
    {
        ViewerButton.Left => ViewerDrag.Pan,
        ViewerButton.Middle => ViewerDrag.Rotate,
        ViewerButton.Right => ViewerDrag.Rotate,
        _ => ViewerDrag.None
    };

    /// <summary>What a left click on the path asks the view for.</summary>
    /// <param name="control">True while Ctrl is held.</param>
    /// <param name="clickCount">Clicks the press stands for, as the input event reports them.</param>
    /// <param name="measuring">True while the measurement tool is on.</param>
    /// <remarks>
    /// Asking for a line wins over the measurement: an operator who holds Ctrl — or who double-clicks — is
    /// naming where to read the program, not a point of the part, and taking both would leave a measurement
    /// behind on every trip to the listing. A plain click asks for nothing while the tool is off, so a viewer
    /// the operator is only looking at stays read-only.
    /// </remarks>
    public static ViewerClick ClickFor(bool control, int clickCount, bool measuring) =>
        control || clickCount >= 2 ? ViewerClick.PickLine
        : measuring ? ViewerClick.Measure
        : ViewerClick.None;

    /// <summary>One notch of the wheel, in the units a wheel event reports.</summary>
    private const int WheelUnitsPerNotch = 120;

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
            case ViewerDrag.Pan:
                camera.Pan(dxPixels, dyPixels, viewport);
                break;

            case ViewerDrag.Rotate:
                camera.Orbit(dxPixels, dyPixels);
                break;
        }
    }
}
