/*
 * ILatheScript.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// Writes a lathe sequence as the operator's own Korean text, and reads it back.
/// </summary>
/// <remarks>
/// <para>
/// The script is the sequence's text form: one line per step, in Korean, meant to be read and edited
/// in a plain text editor. Writing then reading returns the same sequence, so a saved program is a
/// file the operator can keep, share and fix by hand — the "메모장에서 고쳐 저장" the console promises.
/// </para>
/// <para>
/// Pure, like the generator and the transpiler: no file is opened here. The console decides where the
/// text goes (<c>IFileDialogService</c>), which is what keeps this testable without a disk.
/// </para>
/// </remarks>
public interface ILatheScript
{
    /// <summary>Formats a sequence as Korean text.</summary>
    string Write(LatheSequence sequence);

    /// <summary>
    /// The same text, split into lines, with the line each step stands on — what a view needs to put
    /// the script beside the program it describes (<see cref="LatheProgramMap"/>).
    /// </summary>
    LatheScriptOutline Outline(LatheSequence sequence);

    /// <summary>
    /// Reads Korean text back into a sequence, or reports the lines that stopped it.
    /// </summary>
    /// <returns>
    /// The sequence, or — when a line could not be read — no sequence and the line's number and reason.
    /// </returns>
    LatheScriptResult Read(string text);
}
