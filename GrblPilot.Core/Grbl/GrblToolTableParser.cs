/*
 * GrblToolTableParser.cs - part of ioSender Core library
 *
 * Reads the tool table a controller reports on its $# response. The [TLB:…] format is grblHAL's
 * own, so it stays here behind the neutral LoadToolTableAsync.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Globalization;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Protocol;

namespace GrblPilot.Core.Grbl;

/// <summary>
/// Reads the <c>[TLB:…]</c> lines of a grblHAL <c>$#</c> response into the controller's tool table.
/// </summary>
/// <remarks>
/// Example lines (<c>agent/specs/grblhal-protocol.md</c> §6.6):
/// <code>
/// [TLB:1:0.000,0.000,5.000:6.0:Drill 6mm]
/// [TLB:2:0.000,0.000,12.500:3.175:End mill 1/8"]
/// </code>
/// The same response carries the work offsets; those lines name systems, not tools, and are read by
/// <see cref="GrblWorkOffsetParser"/>.
/// </remarks>
public static class GrblToolTableParser
{
    /// <summary>Tag a tool table line carries, before the tool number.</summary>
    private const string Tag = "TLB";

    /// <summary>Fields a line holds before its description: tag, number, offsets, diameter.</summary>
    private const int FieldCount = 5;

    /// <summary>Parse the tool table out of a whole <c>$#</c> response.</summary>
    /// <returns>The tools the controller listed, in the order it listed them.</returns>
    public static IReadOnlyList<ControllerToolEntry> Parse(string response)
    {
        var tools = new List<ControllerToolEntry>();

        if (string.IsNullOrWhiteSpace(response))
            return tools;

        foreach (string line in response.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries))
        {
            ControllerToolEntry? entry = ParseLine(line.Trim());

            if (entry is not null)
                tools.Add(entry);
        }

        return tools;
    }

    /// <summary>One line read as a tool, or null when it is not one this parser can read.</summary>
    private static ControllerToolEntry? ParseLine(string line)
    {
        if (!line.StartsWith('[') || !line.EndsWith(']'))
            return null;

        // A description is free text and may hold a colon of its own, so the line is cut into the
        // fields before it and what is left stays whole.
        string[] fields = line[1..^1].Split(':', FieldCount);

        if (fields.Length < FieldCount || fields[0] != Tag)
            return null;

        if (!int.TryParse(fields[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)
            || number <= 0)
            return null;

        return new ControllerToolEntry
        {
            ToolNumber = number,
            Offset = ParseOffset(fields[2]),
            Diameter = ParseNumber(fields[3]),
            Description = fields[4]
        };
    }

    /// <summary>An "X,Y,Z" field as a point; a value the controller mangled stays zero.</summary>
    private static Point3D ParseOffset(string field)
    {
        string[] parts = field.Split(',');

        return new Point3D(At(parts, 0), At(parts, 1), At(parts, 2));
    }

    /// <summary>One comma-separated value, zero when it is missing or not a number.</summary>
    private static double At(string[] parts, int index) =>
        index < parts.Length ? ParseNumber(parts[index]) : 0d;

    /// <summary>A field as a number, zero when it is not one.</summary>
    private static double ParseNumber(string field) =>
        double.TryParse(field, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
            ? parsed
            : 0d;
}
