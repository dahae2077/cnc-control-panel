/*
 * MainWindow.axaml.cs - part of the GrblPilot viewer harness
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using Avalonia.Controls;

namespace GrblPilot.ViewerHarness;

/// <summary>
/// The harness window. Its one view concern is the frame meter: asking for the next frame and
/// counting them is how a stalled repaint shows up as a number instead of a guess.
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        RequestAnimationFrame(OnFrame);
    }

    private void OnFrame(TimeSpan frameTime)
    {
        if (DataContext is ViewerHarnessViewModel viewModel)
            viewModel.RecordFrame(frameTime);

        RequestAnimationFrame(OnFrame);
    }
}
