/*
 * MainWindow.xaml.cs - part of the GrblPilot viewer harness
 *
 * The harness window. Its one view concern is the frame meter: counting the frames WPF actually
 * paints is what turns "the window looks stuck" into a number (the same job the Avalonia harness did
 * with RequestAnimationFrame).
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Media;
using GrblPilot.Wpf.ViewerHarness;

namespace GrblPilot.Wpf.ViewerHarness;

/// <summary>
/// The viewer harness window: the production canvas on the right, the gauge panel on the left.
/// </summary>
public partial class MainWindow : Window
{
    private TimeSpan _lastRenderingTime = TimeSpan.MinValue;

    /// <summary>Creates the window and starts counting frames.</summary>
    public MainWindow()
    {
        InitializeComponent();
        CompositionTarget.Rendering += OnRendering;
    }

    /// <summary>
    /// One painted frame. WPF raises this more than once for the same frame, so the render time is
    /// compared and duplicates are dropped — otherwise the count would overstate the frame rate and
    /// hide exactly what it exists to show.
    /// </summary>
    private void OnRendering(object? sender, EventArgs e)
    {
        if (e is not RenderingEventArgs args || args.RenderingTime == _lastRenderingTime)
            return;

        _lastRenderingTime = args.RenderingTime;

        if (DataContext is ViewerHarnessViewModel viewModel)
            viewModel.RecordFrame(args.RenderingTime);
    }
}
