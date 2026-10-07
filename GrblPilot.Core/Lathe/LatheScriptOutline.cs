/*
 * LatheScriptOutline.cs - part of ioSender Core library
 *
 * A lathe script split up: its lines, and the line each step stands on.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// A sequence written as the operator's own Korean text, split up so a view can line it up with the
/// program it describes.
/// </summary>
/// <remarks>
/// The text is the same one <see cref="ILatheScript.Write"/> returns — <see cref="Text"/> is it joined
/// back together — but the lines and the step positions travel with it, so the console can put the
/// script and the GCode side by side and know which line of one belongs to which lines of the other
/// (<see cref="LatheProgramMap"/>).
/// </remarks>
public sealed record LatheScriptOutline
{
    /// <summary>The script's lines, without their line endings.</summary>
    public required IReadOnlyList<string> Lines { get; init; }

    /// <summary>The line each step stands on, counted from zero, in step order.</summary>
    public required IReadOnlyList<int> StepLines { get; init; }

    /// <summary>The script as one text, ready to edit and save.</summary>
    public string Text => string.Join(Environment.NewLine, Lines);

    /// <summary>The lines before the first step: the preface, the settings and the section heading.</summary>
    public int Header => StepLines.Count > 0 ? StepLines[0] : Lines.Count;
}
