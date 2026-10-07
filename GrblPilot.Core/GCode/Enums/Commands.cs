/*
 * Commands.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.GCode.Enums;

/// <summary>
/// All recognized G-code and M-code command identifiers.
/// </summary>
public enum Commands
{
    // G-codes
    G0, G1, G2, G3, G4, G5, G5_1, G7, G8, G10,
    G17, G18, G19, G20, G21,
    G28, G28_1, G30, G30_1,
    G33, G33_1,
    G38_2, G38_3, G38_4, G38_5,
    G40,
    G43, G43_1, G43_2,
    G49, G50, G51, G53, G54, G55, G56, G57, G58, G59,
    G59_1, G59_2, G59_3,
    G61, G61_1, G64, G65, G66, G67, G68, G69,
    G73, G76, G80, G81, G82, G83, G84, G85, G86, G89,
    G90, G90_1, G91, G91_1,
    G92, G92_1, G92_2, G92_3,
    G93, G94, G95, G96, G97, G98, G99,

    // M-codes
    M0, M1, M2, M3, M4, M5, M6, M7, M8, M9,
    M30,
    M48, M49, M50, M51, M52, M53,
    M56,
    M61, M62, M63, M64, M65, M66, M67, M68,

    // Non-letter words
    Feedrate,
    SpindleRPM,
    ToolSelect,
    Comment,
    UserMCommand,
    FlowControl,
    Parameter,
    Undefined
}
