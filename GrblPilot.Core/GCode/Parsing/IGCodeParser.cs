/*
 * IGCodeParser.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Tokens;

namespace GrblPilot.Core.GCode.Parsing;

/// <summary>
/// Result of parsing a single GCode block.
/// </summary>
public class ParseResult
{
    public bool Success { get; init; }
    public IReadOnlyList<GCodeToken> Tokens { get; init; } = Array.Empty<GCodeToken>();
    public bool IsComment { get; init; }
    public string? ErrorMessage { get; init; }
}

/// <summary>
/// Interface for GCode block parsing.
/// </summary>
public interface IGCodeParser
{
    /// <summary>
    /// Parse a single GCode line into tokens.
    /// </summary>
    ParseResult ParseBlock(string line);

    /// <summary>
    /// Reset internal state (modal groups, coordinate system, etc.).
    /// </summary>
    void Reset();
}
