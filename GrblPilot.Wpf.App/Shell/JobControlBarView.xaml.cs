/*
 * JobControlBarView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Shell;

/// <summary>
/// The run bar across the bottom of a screen: the controller's controls, the job's run/hold/stop, and
/// the progress read-out.
/// </summary>
/// <remarks>
/// Shared by the main screen and the lathe console — both drive the same job, so both need the same
/// bar. It binds to the shell's own ViewModel (its <c>Status</c> and <c>Job</c>).
/// </remarks>
public partial class JobControlBarView : UserControl
{
    public JobControlBarView() => InitializeComponent();
}
