/*
 * LatheError.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// Why a lathe program could not be generated.
/// </summary>
/// <remarks>
/// The generator reports one of these instead of throwing: a wizard's numbers are typed by hand, and
/// "there is nothing left to cut" is a sentence for the operator to read, not an exception for the app
/// to handle. The wording belongs to the ViewModel (the strings are localised there), so what travels
/// from Core is the reason alone.
/// </remarks>
public enum LatheError
{
    /// <summary>The program was generated.</summary>
    None,

    /// <summary>A diameter, length, feed, step or pitch is zero or negative, so there is nothing to cut.</summary>
    InvalidDimensions,

    /// <summary>
    /// The finished size is not inside the material — a turned diameter at or above the stock, or a
    /// bore at or below the hole that is already there. Cutting it would be a rapid through the work.
    /// </summary>
    NoMaterialToRemove,

    /// <summary>The tool does not fit what it was asked to cut: a groove narrower than the tool.</summary>
    ToolDoesNotFit,
}
