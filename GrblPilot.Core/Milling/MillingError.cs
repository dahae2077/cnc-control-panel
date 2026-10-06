/*
 * MillingError.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// Why a milling program could not be generated.
/// </summary>
/// <remarks>
/// The generator reports one of these instead of throwing: a wizard's numbers are typed by hand, and
/// "the tool does not fit" is a sentence for the operator to read, not an exception for the app to
/// handle. The wording belongs to the ViewModel (the strings are localised there), so what travels
/// from Core is the reason alone.
/// </remarks>
public enum MillingError
{
    /// <summary>The program was generated.</summary>
    None,

    /// <summary>A dimension, feed or step is zero or negative, so there is nothing to cut.</summary>
    InvalidDimensions,

    /// <summary>The pocket or hole is not wider than the tool: its centre could not reach the wall.</summary>
    ToolDoesNotFit,
}
