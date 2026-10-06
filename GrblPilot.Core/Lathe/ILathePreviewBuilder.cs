/*
 * ILathePreviewBuilder.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// Turns a lathe operation's parameters into the picture the wizard shows: the material, the finished
/// part, and the steps between.
/// </summary>
/// <remarks>
/// Pure, like the program generator it stands beside: the same parameters always draw the same
/// picture, and the pass schedule is the generator's own (<see cref="LatheGeometry"/>), so the picture
/// cannot promise a cut the program will not make.
/// </remarks>
public interface ILathePreviewBuilder
{
    /// <summary>Builds the picture for one operation.</summary>
    /// <param name="operation">The cut to make.</param>
    /// <param name="parameters">The sizes, tool and feeds to make it with, in millimetres.</param>
    /// <returns>The picture, or an invalid one when the parameters cannot be cut.</returns>
    LathePreview Build(LatheOperation operation, LatheParameters parameters);
}
