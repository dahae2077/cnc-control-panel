/*
 * ILatheProgramGenerator.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// Turns a lathe operation's parameters into GCode.
/// </summary>
/// <remarks>
/// <para>
/// Pure: the same parameters always produce the same program, nothing is sent to a controller here,
/// and nothing is remembered between calls. The wizard shows the program and hands it to the job
/// runner, which is the only thing in the app that streams lines — so an operator always reviews and
/// starts a generated program the same way they do a file.
/// </para>
/// <para>
/// A program is written in three parts and the interface exposes all three: a
/// <see cref="Prologue"/> that states the units, plane and diameter mode, a <see cref="Body"/> that
/// takes one cut, and an <see cref="Epilogue"/> that parks the tool and ends the program — plus the
/// spindle block, which a <see cref="LatheStepType.Threading"/> cut has to hold at one speed. A whole
/// program is <see cref="Generate"/>; a sequence of cuts (<see cref="LatheTranspiler"/>) appends one
/// body per step to a single frame, which is why the parts are separate.
/// </para>
/// </remarks>
public interface ILatheProgramGenerator
{
    /// <summary>Builds the whole program for one operation: frame, cut and end.</summary>
    /// <param name="operation">The cut to make.</param>
    /// <param name="parameters">The sizes, tool and feeds to make it with, in millimetres.</param>
    /// <returns>The program, or an invalid one carrying the reason it cannot be cut.</returns>
    LatheProgram Generate(LatheOperation operation, LatheParameters parameters);

    /// <summary>
    /// The motion of one cut, without the frame or the end: what a sequence appends once it has
    /// stated its own frame. <b>Invalid</b> — carrying the reason — when the parameters cannot be
    /// cut, so a caller never has to guess why the lines are empty.
    /// </summary>
    /// <param name="operation">The cut to make.</param>
    /// <param name="parameters">The sizes, tool and feeds to make it with, in millimetres.</param>
    LatheProgram Body(LatheOperation operation, LatheParameters parameters);

    /// <summary>
    /// The block a program opens with: its opening comments and the units, absolute moves, plane and
    /// diameter mode every number in it is read in. The spindle is <b>not</b> started here — that is
    /// <see cref="SpindleStart"/>, so a sequence that holds its own spindle is not started twice.
    /// </summary>
    /// <param name="comments">
    /// The program's opening comments, brackets and all. A sequence hands in the whole preface
    /// (<see cref="LathePreface"/>) so the program and the operator's script line up.
    /// </param>
    /// <param name="parameters">The parameters whose clearance and spindle the frame follows.</param>
    IReadOnlyList<string> Prologue(IReadOnlyList<string> comments, LatheParameters parameters);

    /// <summary>
    /// The block that starts the spindle, or empty when no speed was asked for. A threading cut holds
    /// the spindle at one speed whatever the parameters say, which is what <paramref name="fixedSpeed"/>
    /// forces.
    /// </summary>
    IReadOnlyList<string> SpindleStart(LatheParameters parameters, bool fixedSpeed = false);

    /// <summary>
    /// The block a program ends with: the tool parked clear of the work at
    /// <paramref name="safeX"/>, the spindle stopped when <paramref name="stopSpindle"/> says the
    /// program started it, and the program over.
    /// </summary>
    IReadOnlyList<string> Epilogue(LatheParameters parameters, double safeX, bool stopSpindle = false);
}
