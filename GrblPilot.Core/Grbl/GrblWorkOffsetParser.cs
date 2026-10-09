/*
 * GrblWorkOffsetParser.cs - part of ioSender Core library
 *
 * Parses Grbl's $# response line into the work-offset table. The bracket format ([G54:1,2,3,4])
 * is Grbl's own, so it stays here behind the neutral LoadWorkOffsetsAsync.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Globalization;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Grbl;

/// <summary>
/// Reads a Grbl <c>$#</c> response into a per-system offset table.
/// </summary>
/// <remarks>
/// Example lines:
/// <code>
/// [G54:10.000,20.000,-5.000,0.000]
/// [G28:0.000,0.000,0.000,0.000]
/// [G92:0.000,0.000,0.000,0.000]
/// </code>
/// </remarks>
public static class GrblWorkOffsetParser
{
    /// <summary>Parse a whole <c>$#</c> response into offsets keyed by system code.</summary>
    public static Dictionary<string, Point6D> Parse(string response)
    {
        var offsets = new Dictionary<string, Point6D>();

        if (string.IsNullOrWhiteSpace(response))
            return offsets;

        foreach (string line in response.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries))
        {
            string trimmed = line.Trim();
            if (!trimmed.StartsWith('[') || !trimmed.EndsWith(']'))
                continue;

            string inner = trimmed[1..^1]; // Remove [ ]
            int colon = inner.IndexOf(':');
            if (colon < 0)
                continue;

            string code = inner[..colon];

            // A coordinate system's code is a G-code ("G54", "G92"). The same response also carries
            // the controller's tool table ([TLB:…]), which names a tool rather than a system.
            if (!code.StartsWith('G'))
                continue;

            string[] parts = inner[(colon + 1)..].Split(',');

            var point = new Point6D();
            if (parts.Length >= 1)
                double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out point.X);
            if (parts.Length >= 2)
                double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out point.Y);
            if (parts.Length >= 3)
                double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out point.Z);
            if (parts.Length >= 4)
                double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out point.A);

            offsets[code] = point;
        }

        return offsets;
    }
}
