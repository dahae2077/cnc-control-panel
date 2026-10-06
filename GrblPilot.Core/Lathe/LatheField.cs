/*
 * LatheField.cs - part of ioSender Core library
 *
 * The parameters a drawn dimension stands for, so the page can put an input on the dimension line.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// The parameter a drawn dimension measures — what an input placed on that dimension line edits.
/// </summary>
/// <remarks>
/// The preview draws a dimension for every size the finished part is judged by, and the page puts an
/// editable box on it: the operator changes the number where the drawing shows it, the way they would
/// on a print. This is what ties the two together — the dimension says which parameter it is, so
/// neither the drawing nor the page has to guess from the order or the wording.
/// </remarks>
public enum LatheField
{
    /// <summary>Outside diameter of the bar as it is set up.</summary>
    StockDiameter,

    /// <summary>Diameter at the near end of the cut (turning), or the bore already there (boring).</summary>
    StartDiameter,

    /// <summary>Diameter at the far end of the cut — what makes a taper a taper.</summary>
    EndDiameter,

    /// <summary>The groove's core, the finished bore, or a thread's nominal size.</summary>
    TargetDiameter,

    /// <summary>How far the cut reaches along Z.</summary>
    Length,

    /// <summary>How much to take off the end face.</summary>
    Depth,

    /// <summary>How wide the groove is.</summary>
    GrooveWidth,
}
