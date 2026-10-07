/*
 * LineFollowController.cs - part of ioSender UI library
 *
 * Whether a program view follows the line the machine is on.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Controls;

/// <summary>
/// Whether a view of a running program follows the line the machine has reached.
/// </summary>
/// <remarks>
/// <para>
/// The rule is the operator's, and it is the same wherever a program is shown: pressing cycle start
/// arms the follow, taking hold of the view (a click, a scroll) stops it so reading ahead is not
/// interrupted, and a newly loaded program starts again from the top on the next run.
/// </para>
/// <para>
/// Framework-free on purpose: the scrolling is the view's business — a listing brings a row into view,
/// a text pane a line — and only the decision is shared. The main screen's listing and the lathe
/// console's script and program panes all follow it, so they behave alike.
/// </para>
/// </remarks>
public sealed class LineFollowController
{
    /// <summary>The machine line already followed; -1 until one is.</summary>
    private int _followed = -1;

    /// <summary>Whether the view is following the machine's line.</summary>
    public bool IsFollowing { get; private set; }

    /// <summary>A program was loaded: nothing of it has run, so there is nothing to follow yet.</summary>
    public void ProgramChanged()
    {
        IsFollowing = false;
        _followed = -1;
    }

    /// <summary>
    /// The job started or stopped. A start arms the follow and makes it pick the machine's line up
    /// again; a stop lets go of it.
    /// </summary>
    public void RunningChanged(bool running)
    {
        IsFollowing = running;
        _followed = -1;
    }

    /// <summary>
    /// The operator took hold of the view: the follow lets go, so what they are reading stays put.
    /// </summary>
    public void OperatorTookHold() => IsFollowing = false;

    /// <summary>
    /// The line to bring into view — counted from one — or <c>null</c> when the view is not following
    /// or the machine has not moved to a new line since the last look.
    /// </summary>
    public int? LineToFollow(int machineLine)
    {
        if (!IsFollowing || machineLine <= 0 || machineLine == _followed)
            return null;

        _followed = machineLine;
        return machineLine;
    }
}
