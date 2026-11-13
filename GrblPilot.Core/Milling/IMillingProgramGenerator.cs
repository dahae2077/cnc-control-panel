/*
 * IMillingProgramGenerator.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// Turns a milling operation's parameters into GCode.
/// </summary>
/// <remarks>
/// Pure: the same parameters always produce the same program, nothing is sent to a controller here,
/// and nothing is remembered between calls. The wizard shows the program and hands it to the job
/// runner, which is the only thing in the app that streams lines — so an operator always reviews and
/// starts a generated program the same way they do a file.
/// </remarks>
public interface IMillingProgramGenerator
{
    /// <summary>Builds the program for one operation.</summary>
    /// <param name="operation">The pattern to cut.</param>
    /// <param name="parameters">The dimensions, tool and feeds to cut it with, in millimetres.</param>
    /// <returns>The program, or an invalid one carrying the reason it cannot be cut.</returns>
    MillingProgram Generate(MillingOperation operation, MillingParameters parameters);

    /// <summary>
    /// Builds one program for every operation of a job, in cutting order.
    /// </summary>
    /// <param name="job">The stock and its ordered operations.</param>
    /// <returns>
    /// The program, or the first operation's reason it cannot be cut. A change of cutter inserts a
    /// program stop (<c>M0</c>) so the console can wait for "바꿨습니다".
    /// </returns>
    MillingProgram Generate(MillingJob job);
}
