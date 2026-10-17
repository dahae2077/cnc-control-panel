/*
 * LatheWarningKind.cs - part of ioSender Core library
 *
 * What a sequence does that the operator should hear about before it runs.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// What is wrong with a sequence — not enough to refuse it, enough to say so.
/// </summary>
/// <remarks>
/// A warning is not an error: the program can still be written and run, because the operator may know
/// something the console does not (a short bar held in soft jaws, a rear tool post). It is a sentence
/// the console says before the press, and the wording is the console's (it is localised there) so what
/// travels from Core is the kind and the numbers.
/// </remarks>
public enum LatheWarningKind
{
    /// <summary>No bar has been set up, so nothing can be cut.</summary>
    NoStock,

    /// <summary>A cut or a move reaches deeper than the bar sticks out of the jaws.</summary>
    ChuckCollision,

    /// <summary>A step would take a slide past the stroke the controller reports.</summary>
    StrokeExceeded,

    /// <summary>Constant surface speed with no ceiling: the chuck can be spun past what it is good for.</summary>
    NoSpindleCeiling,
}
