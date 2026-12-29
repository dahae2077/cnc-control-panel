/*
 * DroZeroPending.cs - part of GrblPilot UI library
 *
 * Feature: an axis work-zero the operator clicked, waiting for the controller to confirm.
 */

namespace GrblPilot.UI.Features.MachineStatus;

/// <summary>
/// Tracks an optimistic work-zero on a single axis while the controller has not confirmed it yet.
/// </summary>
/// <remarks>
/// Follows the same settle-window pattern as <see cref="OverridePending"/>:
/// keep showing <c>0</c> briefly until the controller reports zero, or snap straight back to the
/// controller's reported position if the request fails, an alarm fires, the machine drifts
/// (machine coordinate moves), or the settle window runs out.
/// </remarks>
internal struct DroZeroPending
{
    /// <summary>Reports to wait after a zero request before believing the controller again.</summary>
    internal const int SettleReports = 3;

    /// <summary>Tolerance (mm or deg) for confirming zero and detecting machine-position drift.</summary>
    internal const double PositionTolerance = 0.005d;

    private double _snapshotMpos;
    private int _settle;

    /// <summary>True while an optimistic zero is waiting for controller confirmation.</summary>
    public bool IsWaiting { get; private set; }

    /// <summary>Record an optimistic zero request anchored at <paramref name="snapshotMpos"/>.</summary>
    public void Request(double snapshotMpos)
    {
        _snapshotMpos = snapshotMpos;
        _settle = SettleReports;
        IsWaiting = true;
    }

    /// <summary>Drop any pending optimistic zero so the controller's truth is shown immediately.</summary>
    public void Cancel() => IsWaiting = false;

    /// <summary>
    /// Resolve the work position to display for an incoming status report.
    /// Returns <c>0</c> only while waiting inside the settle window with no alarm or drift;
    /// otherwise clears the pending state and returns <paramref name="reportedWork"/>.
    /// </summary>
    public double Resolve(double reportedWork, double reportedMpos, bool isAlarm)
    {
        if (!IsWaiting)
            return reportedWork;

        if (isAlarm)
        {
            IsWaiting = false;
            return reportedWork;
        }

        if (Math.Abs(reportedWork) <= PositionTolerance)
        {
            IsWaiting = false;
            return reportedWork;
        }

        // Real machine movement before the controller confirmed zero: never mask actual motion.
        if (Math.Abs(reportedMpos - _snapshotMpos) > PositionTolerance)
        {
            IsWaiting = false;
            return reportedWork;
        }

        if (_settle > 0)
        {
            _settle--;
            return 0d;
        }

        IsWaiting = false;
        return reportedWork;
    }
}
