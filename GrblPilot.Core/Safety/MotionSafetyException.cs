/*
 * MotionSafetyException.cs - part of ioSender Core library
 *
 * Thrown when a motion command would leave the safeguarded envelope of a real machine. It is a
 * refusal, not a fault: the command is never sent, so the machine does not move.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Safety;

/// <summary>
/// A motion command was refused by <see cref="IMotionSafetyGuard"/> before it reached the wire.
/// </summary>
/// <remarks>
/// The type exists so real-hardware tests can tell "the guard stopped this" apart from a
/// communication failure: nothing moved when this is thrown.
/// </remarks>
public sealed class MotionSafetyException : InvalidOperationException
{
    public MotionSafetyException(string message) : base(message)
    {
    }
}
