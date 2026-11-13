/*
 * MillingConsoleStep.cs - part of ioSender UI library
 *
 * The eight steps the console band counts: stock, tool, origin, shape, cut numbers, air run, cut,
 * finish.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// Where the console is in its eight-step conversation.
/// </summary>
/// <remarks>
/// The step is what the band shows and what "되돌리기" walks back along; the exact question inside a step
/// is <see cref="MillingPrompt"/>. Keeping the two apart is what lets one step — ③ for instance — ask for
/// X/Y, then Z, then say the check result without the band moving.
/// </remarks>
public enum MillingConsoleStep
{
    /// <summary>① The block the part is cut out of.</summary>
    Stock,

    /// <summary>② The cutter in the spindle.</summary>
    Tool,

    /// <summary>③ The work zero: X0 Y0 on the corner, Z0 on the top face.</summary>
    Origin,

    /// <summary>④ What to cut.</summary>
    Shape,

    /// <summary>⑤ Material, depth and feeds — the read-back before anything moves.</summary>
    CutSettings,

    /// <summary>⑥ The same paths, ten millimetres above the stock.</summary>
    AirRun,

    /// <summary>⑦ The cut itself.</summary>
    Cut,

    /// <summary>⑧ Measuring what came out, and what to do next.</summary>
    Finish,
}
