/*
 * ProbingViewModel.cs - part of ioSender UI library
 *
 * The probing widget's state: which way the probe moves.
 *
 * v0.01 / 2026-10-06 / Io Engineering (Terje Io)
 */

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace GrblPilot.UI.Features.Probing;

/// <summary>
/// The probing widget: the direction the probe travels (and, in time, the wizard that starts it — the
/// Start button stays disabled until then).
/// </summary>
/// <remarks>
/// The direction is one of six (<c>+X −X +Y −Y +Z −Z</c>) and the view lays them out the way the jog
/// pad is laid out, so the operator picks one with a fingertip instead of opening a drop-down, which
/// on a touch panel is tap-open-tap-item. It is held here rather than left in the control because the
/// probe command that will read it belongs to this ViewModel.
/// </remarks>
public partial class ProbingViewModel : ObservableObject
{
    /// <summary>
    /// The direction the probe moves. Straight down by default: that is the axis a probe is set up on
    /// first (tool length, or a touch-off on the work).
    /// </summary>
    [ObservableProperty]
    private string _direction = "-Z";

    /// <summary>Choose the direction the probe moves; the pad's buttons carry one direction each.</summary>
    [RelayCommand]
    private void SelectDirection(string? direction)
    {
        if (!string.IsNullOrWhiteSpace(direction))
            Direction = direction;
    }
}
