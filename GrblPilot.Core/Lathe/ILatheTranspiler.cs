/*
 * ILatheTranspiler.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// Turns a lathe sequence — the steps the operator built with the buttons — into GCode.
/// </summary>
/// <remarks>
/// <para>
/// This is the transpiler the console is built on: the operator never types a G-word, they press
/// buttons and the steps they add up to are translated here. Pure, like the generator it stands on:
/// the same sequence always produces the same program, and nothing is sent to a controller.
/// </para>
/// <para>
/// The frame (units, plane, diameter mode) is stated once and each cut contributes only its own
/// motion (<see cref="ILatheProgramGenerator.Body"/>), so a sequence of cuts is one program and not a
/// stack of programs. The spindle is started by a <see cref="LatheStepType.SpindleOn"/> step or, when
/// a cut needs one, by the cut itself — a threading step holds the spindle at one speed, which is why
/// the two cannot share a single opening spindle block.
/// </para>
/// </remarks>
public interface ILatheTranspiler
{
    /// <summary>Builds the program a sequence stands for.</summary>
    /// <param name="sequence">The steps to take, and the settings they share.</param>
    /// <param name="name">A name for the program's opening comment, or <c>null</c> for a generic one.</param>
    /// <returns>
    /// The program, or one with no lines when the sequence is empty. A sequence with a step that
    /// cannot be cut comes back <b>invalid</b> with the reason, the same reason the wizard gives, so a
    /// mistyped size is refused rather than half-written into a program.
    /// </returns>
    LatheProgram Transpile(LatheSequence sequence, string? name = null);
}
