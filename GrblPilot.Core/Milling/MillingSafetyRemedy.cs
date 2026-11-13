/*
 * MillingSafetyRemedy.cs - part of ioSender Core library
 *
 * What the operator can do about a refusal.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// The action that clears a safety finding.
/// </summary>
/// <remarks>
/// The remedy travels beside the finding so the console can offer the right next step without knowing
/// which check produced it. The wording is the ViewModel's; Core only says what kind of fix is needed.
/// </remarks>
public enum MillingSafetyRemedy
{
    /// <summary>Complete or correct the job's own numbers.</summary>
    FixJob,

    /// <summary>Set the missing work zero.</summary>
    SetOrigin,

    /// <summary>Move the stock on the table.</summary>
    MoveStock,

    /// <summary>Reduce a dimension so the cut fits.</summary>
    ReduceSize,

    /// <summary>Cut less deep.</summary>
    ReduceDepth,

    /// <summary>Raise Z above the stock.</summary>
    RaiseTool,

    /// <summary>Run the job in the air first.</summary>
    RunAir,

    /// <summary>Start the spindle and confirm it.</summary>
    ConfirmSpindle,

    /// <summary>Stop the spindle before the air run.</summary>
    TurnOffSpindle,

    /// <summary>Change to the tool the job expects.</summary>
    ChangeTool,

    /// <summary>Set Z0 again.</summary>
    RezeroZ,
}
