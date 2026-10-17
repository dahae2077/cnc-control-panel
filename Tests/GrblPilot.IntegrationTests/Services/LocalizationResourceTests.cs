using System.Text.RegularExpressions;

namespace GrblPilot.IntegrationTests.Services;

/// <summary>
/// Guard against dictionary drift: every <c>{DynamicResource Key}</c> used by a view must
/// exist in every supported language, otherwise the UI silently shows nothing for that
/// element (a missing DynamicResource key is not an error in WPF either).
/// </summary>
/// <remarks>
/// Pure by design: it reads the WPF head's files from the repository, so it needs no window, no
/// application and no UI framework — which is what lets it stay here after the head swap. The set of
/// cultures is <b>discovered</b> from the dictionary files, so adding a language cannot slip past the
/// parity check.
/// </remarks>
public class LocalizationResourceTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        // The marker is the solution file, not the head's folder: build output lives under
        // <repo>/bin/<project>/ (Directory.Build.props), so <repo>/bin/GrblPilot.App also exists and
        // matching on it would stop one level too high, where there is no Locale dictionary
        // (measured: cultures came back empty and both tests failed against the new layout).
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "GrblPilot.slnx")))
            dir = dir.Parent;

        dir.Should().NotBeNull("the repository root must be reachable from the test output folder");
        return dir!.FullName;
    }

    private static string AppDir => Path.Combine(RepoRoot(), "GrblPilot.App");

    private static string LocaleDir => Path.Combine(AppDir, "Locale");

    /// <summary>
    /// Every view XAML in the app head: the shell's own views plus the feature panels, wherever the
    /// feature folders put them. <c>Locale/</c>, the converters' dictionary and control templates are
    /// not views and are excluded.
    /// </summary>
    private static IEnumerable<string> ViewFiles() =>
        new[] { "Shell", "Features", "Controls" }
            .Select(sub => Path.Combine(AppDir, sub))
            .Where(Directory.Exists)
            .SelectMany(dir => Directory.EnumerateFiles(dir, "*.xaml", SearchOption.AllDirectories))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    /// <summary>The cultures the head ships dictionaries for.</summary>
    private static IReadOnlyList<string> Cultures() =>
        Directory.EnumerateFiles(LocaleDir, "Strings.*.xaml")
            .Select(path => Path.GetFileName(path)["Strings.".Length..^".xaml".Length])
            .OrderBy(culture => culture, StringComparer.Ordinal)
            .ToList();

    [Fact]
    public void Every_View_Key_Exists_In_Every_Culture()
    {
        var viewKeys = new SortedSet<string>();

        foreach (var file in ViewFiles())
        {
            string xaml = StripComments(File.ReadAllText(file));
            // Only text-bearing attributes are localised; theme brushes use DynamicResource too.
            foreach (Match match in Regex.Matches(xaml,
                         @"(?:Text|Header|Content|ToolTip|Title|Watermark)=""\{DynamicResource\s+([A-Za-z0-9_]+)\}"""))
                viewKeys.Add(match.Groups[1].Value);
        }

        viewKeys.Should().NotBeEmpty("the views must reference localised strings");

        IReadOnlyList<string> cultures = Cultures();
        cultures.Should().Contain("ko-KR", "the default culture must ship a dictionary");

        foreach (string culture in cultures)
        {
            var dictionaryKeys = KeysOf(Path.Combine(LocaleDir, $"Strings.{culture}.xaml"));
            var missing = viewKeys.Except(dictionaryKeys).ToList();

            missing.Should().BeEmpty($"every key used by a view must exist in Strings.{culture}.xaml " +
                                     $"(missing: {string.Join(", ", missing)})");
        }
    }

    [Fact]
    public void Cultures_Define_The_Same_Keys()
    {
        IReadOnlyList<string> cultures = Cultures();
        cultures.Should().HaveCountGreaterThan(1, "the parity check needs at least two languages");

        var reference = KeysOf(Path.Combine(LocaleDir, $"Strings.{cultures[0]}.xaml"));

        foreach (string culture in cultures.Skip(1))
        {
            var keys = KeysOf(Path.Combine(LocaleDir, $"Strings.{culture}.xaml"));
            keys.Should().BeEquivalentTo(reference,
                $"Strings.{culture}.xaml must mirror the default language");
        }
    }

    [Fact]
    public void Views_Do_Not_Contain_Hardcoded_Hangul_Text()
    {
        var offenders = new List<string>();

        foreach (var file in ViewFiles())
        {
            string[] lines = StripComments(File.ReadAllText(file)).Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (Regex.IsMatch(lines[i], @"[\uAC00-\uD7A3]")
                    && !lines[i].Contains("AutomationId", StringComparison.Ordinal))
                    offenders.Add($"{Path.GetRelativePath(AppDir, file)}:{i + 1}: {lines[i].Trim()}");
            }
        }

        offenders.Should().BeEmpty("user-visible text belongs in Locale/Strings.*.xaml");
    }

    /// <summary>Removes XML comments so documentation inside XAML is not flagged.</summary>
    private static string StripComments(string xaml) =>
        Regex.Replace(xaml, @"<!--.*?-->", string.Empty, RegexOptions.Singleline);

    private static HashSet<string> KeysOf(string path)
    {
        File.Exists(path).Should().BeTrue($"{path} must exist");

        return Regex.Matches(File.ReadAllText(path), @"x:Key=""([^""]+)""")
            .Select(m => m.Groups[1].Value)
            .ToHashSet();
    }
}
