/*
 * GrblCommandBuilder.cs - part of ioSender Core library
 *
 * Turns the protocol-neutral commands the app asks for into the GCode lines Grbl understands, so
 * that no caller has to build a Grbl string itself.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Globalization;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.Protocol;

namespace GrblPilot.Core.Grbl;

/// <summary>
/// GCode line builders for the commands on <see cref="IControllerProtocol"/>. Every line a caller
/// used to build by hand lives here, in one place, under a test.
/// </summary>
public static class GrblCommandBuilder
{
    /// <summary>Axis letters in the order a <c>G10 L20</c> work-zero word is built from.</summary>
    private static readonly string AxisOrder = "XYZABC";

    /// <summary>
    /// A jog move: <c>$J=G91 X10.000 F1000</c>. A negative distance carries the minus sign.
    /// </summary>
    public static string Jog(JogCommand command)
    {
        string sign = command.Distance < 0d ? "-" : string.Empty;

        return FormattableString.Invariant(
            $"$J=G91 {command.Axis}{sign}{Math.Abs(command.Distance):F3} F{command.FeedRate:F0}");
    }

    /// <summary>
    /// Zero the given axes at the current position: <c>G10 L20 P0 X0 Y0</c>. P0 means the active
    /// work coordinate system, which is the one GCode runs in.
    /// </summary>
    public static string WorkZero(AxisFlags axes)
    {
        var words = new List<string>();

        for (int i = 0; i < AxisOrder.Length; i++)
        {
            if (axes.HasFlag((AxisFlags)(1 << i)))
                words.Add($"{AxisOrder[i]}0");
        }

        return words.Count == 0
            ? string.Empty
            : "G10 L20 P0 " + string.Join(' ', words);
    }

    /// <summary>Spindle speed word: <c>S6000</c>. Modal — starts nothing.</summary>
    public static string SpindleSpeed(double rpm) =>
        FormattableString.Invariant($"S{rpm:F0}");

    /// <summary>Spindle start/stop: <c>M3</c> (CW), <c>M4</c> (CCW), <c>M5</c> (off).</summary>
    public static string Spindle(SpindleDirection direction) => direction switch
    {
        SpindleDirection.Clockwise => "M3",
        SpindleDirection.CounterClockwise => "M4",
        _ => "M5"
    };

    /// <summary>
    /// Write one work-offset system. G54–G59 use <c>G10 L2 P1..6</c>, the predefined positions use
    /// <c>G10 L20</c>, and G92 is written directly.
    /// </summary>
    /// <remarks>
    /// This builder never returns an empty line: a system it does not recognise is a caller error,
    /// and silently sending nothing would turn a typo into a machine that quietly does not move.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="system"/> is not one of G54–G59, G28, G30 or G92.
    /// </exception>
    public static string WorkOffset(string system, Point6D offset)
    {
        string values = FormattableString.Invariant(
            $"X{offset.X:F4} Y{offset.Y:F4} Z{offset.Z:F4} A{offset.A:F4}");

        return system switch
        {
            "G54" or "G55" or "G56" or "G57" or "G58" or "G59" =>
                $"G10 L2 P{int.Parse(system[1..], CultureInfo.InvariantCulture) - 53} {values}",
            "G28" => $"G10 L20 P0 {values}",
            "G30" => $"G10 L20 P1 {values}",
            "G92" => $"G92 {values}",
            _ => throw new ArgumentOutOfRangeException(
                nameof(system), system, "Not a work-offset system this controller writes (G54–G59, G28, G30, G92).")
        };
    }

    /// <summary>
    /// A tool's length offset written into the controller's own tool table:
    /// <c>G10 L1 P7 Z-12.500</c>. The table lives in the controller's non-volatile storage, so this
    /// — and not a line in a program — is what makes a measured length survive a reset.
    /// </summary>
    /// <remarks>
    /// Only the Z word, which is the tool length, is written. The panel that owns the table edits
    /// the length and the diameter, not a tool's X/Y offsets, so writing those would replace what
    /// the controller holds with numbers the operator never entered. A tool number of 0 names no
    /// tool and writes nothing.
    /// </remarks>
    public static string ToolLengthOffset(int toolNumber, double length) =>
        toolNumber <= 0
            ? string.Empty
            : FormattableString.Invariant($"G10 L1 P{toolNumber} Z{length:F3}");

    /// <summary>
    /// Apply the length the table holds for a tool: <c>G43 H7</c>. The tool does not move — the
    /// work position is re-read in the shifted frame.
    /// </summary>
    public static string ToolLengthApply(int toolNumber) =>
        toolNumber <= 0
            ? string.Empty
            : FormattableString.Invariant($"G43 H{toolNumber}");

    /// <summary>Cancel the tool length offset: <c>G49</c>.</summary>
    public const string ToolLengthCancel = "G49";
}
