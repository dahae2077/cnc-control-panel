/*
 * MotionMode.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 *
 * Based on original GCode.cs from CNC Controls library
 */

namespace GrblPilot.Core.GCode.Enums;

/// <summary>
/// G-code motion modes. Values encode both the G-code number and group.
/// Canned cycles use the G-code number shifted left by one decimal digit.
/// </summary>
public enum MotionMode
{
    G0 = 0,
    G1 = 10,
    G2 = 20,
    G3 = 30,
    G5 = 50,
    G5_1 = 51,
    G5_2 = 52,
    G33 = 330,
    G33_1 = 332,
    G38_2 = 382,
    G38_3 = 383,
    G38_4 = 384,
    G38_5 = 385,
    G73 = 730,
    G76 = 760,
    G80 = 800,
    None = G80,
    G81 = 810,
    G82 = 820,
    G83 = 830,
    G84 = 840,
    G85 = 850,
    G86 = 860,
    G87 = 870,
    G88 = 880,
    G89 = 890
}
