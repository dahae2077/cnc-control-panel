/*
 * GlobalEscapeShortcut.cs - part of GrblPilot App (WPF)
 *
 * Shared Escape key handler: stops any active motion immediately (safety first) —
 * jog cancel, NC job feed hold, MDI/run feed hold, or homing soft reset —
 * otherwise closes secondary windows/dialogs when no child control handled the key.
 */

using System.Windows;
using System.Windows.Input;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Features.Jog;
using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Features.Mdi;

namespace GrblPilot.App.Services;

/// <summary>
/// Attaches global Escape key behaviour to a <see cref="Window"/>.
/// <list type="bullet">
///   <item>While jogging, running an NC file job, executing an MDI command, or homing,
///   <c>Escape</c> is intercepted on <see cref="UIElement.PreviewKeyDownEvent"/> so it always stops
///   motion immediately regardless of which control has focus and never closes the window.</item>
///   <item>When no motion is active, if <paramref name="allowClose"/> is <see langword="true"/>,
///   an unhandled, non-repeat <c>Escape</c> closes the window (routing through <see cref="Window.Closing"/>
///   so unsaved-changes prompts and save-on-close hooks run normally).</item>
/// </list>
/// </summary>
public static class GlobalEscapeShortcut
{
    public static void Attach(
        Window window,
        JogViewModel? jog,
        StatusViewModel? status,
        bool allowClose,
        JobViewModel? job = null,
        MDIViewModel? mdi = null,
        IControllerProtocol? controller = null)
    {
        bool IsMotionActive() =>
            jog?.IsJogging == true
            || status?.State is ControllerStatus.Jog or ControllerStatus.Run or ControllerStatus.Hold or ControllerStatus.Home
            || job?.CanStop == true
            || mdi?.CanStop == true;

        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || !IsMotionActive())
                return;

            StopMotion(jog, status, job, mdi, controller);
            e.Handled = true;
        };

        if (!allowClose)
            return;

        window.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || e.Handled || e.IsRepeat || IsMotionActive())
                return;

            e.Handled = true;
            window.Close();
        };
    }

    private static void StopMotion(
        JogViewModel? jog,
        StatusViewModel? status,
        JobViewModel? job,
        MDIViewModel? mdi,
        IControllerProtocol? controller)
    {
        // 1. Jogging: real-time jog cancel (0x85) stops immediately without alarm.
        if (jog?.IsJogging == true || status?.State == ControllerStatus.Jog)
        {
            jog?.JogCancelCommand.Execute(null);
            return;
        }

        // 2. Active NC file job: feed hold (!) decelerates without alarm and remains resumable.
        //    When already paused, keep waiting in Hold so repeated Escape never triggers ALARM:3.
        if (job?.IsRunning == true)
        {
            job.PauseJobCommand.Execute(null);
            return;
        }

        if (job?.IsPaused == true)
            return;

        if (job?.CanStop == true)
        {
            job.StopJobCommand.Execute(null);
            return;
        }

        // 3. Homing ignores feed hold (!), so send a soft reset (0x18).
        if (status?.State == ControllerStatus.Home)
        {
            if (controller is not null)
                _ = controller.SoftResetAsync(CancellationToken.None);
            return;
        }

        // 4. MDI move / controller Run or Hold: decelerate cleanly via StopMDIIfActiveCommand
        //    (feed hold → wait Hold:0 → soft reset to Idle) so grblHAL never raises ALARM:3.
        if (mdi?.CanStop == true || status?.State is ControllerStatus.Run or ControllerStatus.Hold)
        {
            if (mdi is not null)
                mdi.StopMDIIfActiveCommand.Execute(null);
            else if (controller is not null)
            {
                if (status?.State == ControllerStatus.Run
                    || (status?.State == ControllerStatus.Hold && status.Substate != 0))
                    _ = controller.FeedHoldAsync(CancellationToken.None);
                else
                    _ = controller.SoftResetAsync(CancellationToken.None);
            }
        }
    }
}
