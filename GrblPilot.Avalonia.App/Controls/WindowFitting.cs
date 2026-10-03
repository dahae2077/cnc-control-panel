/*
 * WindowFitting.cs - part of ioSender App (Avalonia)
 *
 * v0.01 / 2026-10-04 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2026, Io Engineering (Terje Io)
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

using Avalonia;
using Avalonia.Controls;

namespace GrblPilot.Avalonia.App.Controls;

/// <summary>
/// Keeps a window inside the screen it opens on.
/// <para>
/// The main window asks for a Full HD desktop (see <c>MainWindow.axaml</c>), which is the right
/// default for a machine controller — but a window is not clipped to the screen, so on a smaller
/// work area it would open with its right edge and its status bar somewhere off-screen, with no
/// way to reach them. The requested size is therefore capped to what the screen offers.
/// </para>
/// </summary>
public static class WindowFitting
{
    /// <summary>Cap the window to the work area of the screen it opens on (default: off).</summary>
    public static readonly AttachedProperty<bool> FitToWorkAreaProperty =
        AvaloniaProperty.RegisterAttached<Window, bool>("FitToWorkArea", typeof(WindowFitting));

    static WindowFitting()
    {
        FitToWorkAreaProperty.Changed.AddClassHandler<Window>(OnFitToWorkAreaChanged);
    }

    public static bool GetFitToWorkArea(Window window) => window.GetValue(FitToWorkAreaProperty);

    public static void SetFitToWorkArea(Window window, bool value) =>
        window.SetValue(FitToWorkAreaProperty, value);

    /// <summary>
    /// The size to open with: <paramref name="requested"/> capped by <paramref name="workArea"/>.
    /// A small screen shrinks the window; one with room to spare never enlarges it.
    /// </summary>
    public static Size Fitting(Size requested, Size workArea) =>
        new(Math.Min(requested.Width, workArea.Width), Math.Min(requested.Height, workArea.Height));

    private static void OnFitToWorkAreaChanged(Window window, AvaloniaPropertyChangedEventArgs args)
    {
        // Re-added rather than duplicated when the property is set more than once.
        window.Opened -= OnOpened;

        if (args.NewValue is true)
            window.Opened += OnOpened;
    }

    /// <summary>
    /// The screen is only known once the window exists, so the fitting happens on the way up.
    /// </summary>
    private static void OnOpened(object? sender, EventArgs e)
    {
        if (sender is not Window window || window.Screens.ScreenFromWindow(window) is not { } screen)
            return;

        Size workArea = new(
            screen.WorkingArea.Width / screen.Scaling,
            screen.WorkingArea.Height / screen.Scaling);

        Size fitting = Fitting(new Size(window.Width, window.Height), workArea);

        window.Width = fitting.Width;
        window.Height = fitting.Height;
    }
}
