/*
 * FirmwareNvsDiff.cs - part of GrblPilot Core library
 *
 * Parses $$, $#, $N responses and computes diffs between pre-flash PC backups and post-flash state.
 */

namespace GrblPilot.Core.Updates;

/// <summary>Compares controller settings snapshots and flags safety-critical parameter changes.</summary>
public static class FirmwareNvsDiffBuilder
{
    private static readonly HashSet<string> SafetyCriticalKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "$20", "$21", "$22",
        "$100", "$101", "$102", "$103", "$104", "$105",
        "$110", "$111", "$112", "$113", "$114", "$115",
        "$120", "$121", "$122", "$123", "$124", "$125",
        "$130", "$131", "$132", "$133", "$134", "$135"
    };

    /// <summary>Compute diffs across <c>$$</c>, <c>$#</c>, and <c>$N</c> text blocks.</summary>
    public static FirmwareNvsDiff Compute(
        string previousSettings,
        string currentSettings,
        string? previousOffsets = null,
        string? currentOffsets = null,
        string? previousStartup = null,
        string? currentStartup = null)
    {
        var entries = new List<FirmwareNvsDiffEntry>();

        DiffDictionary(ParseSettings(previousSettings), ParseSettings(currentSettings), "$$", checkSafety: true, entries);

        if (previousOffsets is not null || currentOffsets is not null)
            DiffDictionary(ParseBracketLines(previousOffsets ?? ""), ParseBracketLines(currentOffsets ?? ""), "$#", checkSafety: false, entries);

        if (previousStartup is not null || currentStartup is not null)
            DiffDictionary(ParseSettings(previousStartup ?? ""), ParseSettings(currentStartup ?? ""), "$N", checkSafety: false, entries);

        return new FirmwareNvsDiff(entries);
    }

    /// <summary>Parse <c>$num=value</c> lines (works for both <c>$$</c> and <c>$N</c>).</summary>
    public static Dictionary<string, string> ParseSettings(string text)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(text))
            return map;

        foreach (string raw in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = raw.Trim();
            if (!line.StartsWith('$') || line.Equals("ok", StringComparison.OrdinalIgnoreCase))
                continue;

            int eq = line.IndexOf('=');
            if (eq <= 1)
                continue;

            string key = line[..eq].Trim();
            string value = line[(eq + 1)..].Trim();
            map[key] = value;
        }
        return map;
    }

    /// <summary>Parse <c>[G54:0.000,0.000,0.000]</c> style lines from <c>$#</c>.</summary>
    public static Dictionary<string, string> ParseBracketLines(string text)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(text))
            return map;

        foreach (string raw in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = raw.Trim();
            if (!line.StartsWith('[') || !line.EndsWith(']'))
                continue;

            string inner = line[1..^1];
            int colon = inner.IndexOf(':');
            if (colon <= 0)
                continue;

            string key = inner[..colon].Trim();
            string value = inner[(colon + 1)..].Trim();
            map[key] = value;
        }
        return map;
    }

    private static void DiffDictionary(
        Dictionary<string, string> previous,
        Dictionary<string, string> current,
        string category,
        bool checkSafety,
        List<FirmwareNvsDiffEntry> entries)
    {
        var allKeys = new SortedSet<string>(previous.Keys, StringComparer.OrdinalIgnoreCase);
        allKeys.UnionWith(current.Keys);

        foreach (string key in allKeys)
        {
            previous.TryGetValue(key, out string? prevVal);
            current.TryGetValue(key, out string? currVal);

            if (!string.Equals(prevVal, currVal, StringComparison.Ordinal))
            {
                bool isSafety = checkSafety && SafetyCriticalKeys.Contains(key);
                entries.Add(new FirmwareNvsDiffEntry(key, prevVal, currVal, category, isSafety));
            }
        }
    }
}
