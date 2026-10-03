/*
 * FlowControl.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.GCode;

/// <summary>
/// Flow-control operations for O-word conditionals and loops (NGC).
/// Mirrors the original NGCExpr.FlowControl enum.
/// </summary>
public enum FlowControl
{
    NoOp = 0,
    IF,
    ELSEIF,
    ELSE,
    ENDIF,
    DO,
    CONTINUE,
    BREAK,
    WHILE,
    ENDWHILE,
    REPEAT,
    ENDREPEAT,
    SUB,
    ENDSUB,
    CALL,
    RETURN,
    ALARM,
    ERROR
}
