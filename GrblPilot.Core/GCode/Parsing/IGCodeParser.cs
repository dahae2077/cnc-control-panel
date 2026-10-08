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
    /// Evaluate an expression the program uses outside a block: the condition of an O-word
    /// <c>while</c>/<c>if</c>/<c>elseif</c>, or the count of a <c>repeat</c>.
    /// </summary>
    /// <param name="expression">The text as the program wrote it, brackets and all.</param>
    /// <param name="value">The value it evaluates to.</param>
    /// <returns>True when it evaluated; false when the text is not a value.</returns>
    /// <remarks>
    /// It is the same evaluator the blocks are read by, so the program's own parameters (#1,
    /// #&lt;name&gt;) are the ones it reads — which is what a loop counting a parameter needs.
    /// </remarks>
    bool TryEvaluateExpression(string expression, out double value);

    /// <summary>
    /// True once the program-end command (M2/M30) has been parsed.
    /// </summary>
    /// <remarks>
    /// It stays true until <see cref="Reset"/>, so a consumer that stops at the program end reads it
    /// as it parses the block that ends the program.
    /// </remarks>
    bool ProgramEnd { get; }

    /// <summary>
    /// The value of a numbered parameter (<c>#1</c>, <c>#24</c>) as the program's own store holds it.
    /// </summary>
    /// <param name="number">Parameter number.</param>
    /// <remarks>A parameter no block has set reads as zero, which is how this evaluator has always read one.</remarks>
    double GetParameter(int number);

    /// <summary>
    /// Set a numbered parameter, as a block that assigns one does.
    /// </summary>
    /// <param name="number">Parameter number.</param>
    /// <param name="value">Value to give it.</param>
    void SetParameter(int number, double value);

    /// <summary>
    /// Reset internal state (modal groups, coordinate system, etc.).
    /// </summary>
    void Reset();
}
