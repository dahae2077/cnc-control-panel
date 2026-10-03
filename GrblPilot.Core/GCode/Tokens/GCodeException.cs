/*
 * GCodeException.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using System;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Exception thrown for GCode parse / semantic errors.
/// </summary>
[Serializable]
public class GCodeException : Exception
{
    public GCodeException()
    { }

    public GCodeException(string message) : base(message)
    { }

    public GCodeException(string message, Exception innerException)
        : base(message, innerException)
    { }
}
