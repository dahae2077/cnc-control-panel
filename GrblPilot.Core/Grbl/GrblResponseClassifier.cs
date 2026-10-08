/*
 * GrblResponseClassifier.cs - part of ioSender Core library
 *
 * What a Grbl response line means to a sender's flow control. Kept apart from GrblProtocol so the
 * rules can be read and tested on their own.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Protocol;

namespace GrblPilot.Core.Grbl;

/// <summary>
/// Classifies a Grbl response line for the stop-and-wait flow control: <c>ok</c> acknowledges the
/// line that was sent, <c>error:N</c> / <c>ALARM:N</c> refuse it, and everything else ([MSG:…],
/// [GC:…], a status report) is chatter that answers nothing.
/// </summary>
public static class GrblResponseClassifier
{
    /// <summary>The meaning of <paramref name="line"/>.</summary>
    public static ResponseKind Classify(string line)
    {
        string text = line.Trim();

        if (text.Equals("ok", StringComparison.OrdinalIgnoreCase))
            return ResponseKind.Acknowledgement;

        if (text.StartsWith("error:", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("ALARM:", StringComparison.OrdinalIgnoreCase))
            return ResponseKind.Rejection;

        return ResponseKind.Other;
    }
}
