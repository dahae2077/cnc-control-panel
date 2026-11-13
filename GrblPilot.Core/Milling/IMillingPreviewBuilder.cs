/*
 * IMillingPreviewBuilder.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// Turns a milling operation's parameters into the picture the wizard shows: the block from above, the
/// same block from the front with the cut in it, and the steps between.
/// </summary>
/// <remarks>
/// Pure, like the program generator it stands beside: the same parameters always draw the same picture,
/// and the pass and level schedule is the generator's own (<see cref="MillingGeometry"/>), so the picture
/// cannot promise a cut the program will not make.
/// </remarks>
public interface IMillingPreviewBuilder
{
    /// <summary>Builds the picture for one operation.</summary>
    /// <param name="operation">The pattern to cut.</param>
    /// <param name="parameters">The sizes, tool and feeds to cut it with, in millimetres.</param>
    /// <returns>The picture, or an invalid one when the parameters cannot be cut.</returns>
    MillingPreview Build(MillingOperation operation, MillingParameters parameters);

    /// <summary>Builds the cumulative picture of a job: every operation's steps on one block.</summary>
    /// <param name="job">The stock and its ordered operations.</param>
    /// <returns>The picture, or an invalid one when any operation cannot be cut.</returns>
    MillingPreview Build(MillingJob job);
}
