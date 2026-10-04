using System.Text.RegularExpressions;
using GrblPilot.Avalonia.App.Services;

namespace GrblPilot.IntegrationTests.Services;

/// <summary>
/// Guard against dictionary drift: every <c>{DynamicResource Key}</c> used by a view must
/// exist in every supported language, otherwise the UI silently shows nothing for that
/// element (a missing DynamicResource key is not an error in Avalonia).
/// </summary>
public class LocalizationResourceTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "GrblPilot.Avalonia.App")))
            dir = dir.Parent;

        dir.Should().NotBeNull("the repository root must be reachable from the test output folder");
        return dir!.FullName;
    }

    /// <summary>
    /// Every view XAML in the app head: the shell's own views plus the feature panels, wherever
    /// the feature folders put them (docs/feature-modules-redesign.md §4-3). <c>Locale/</c> and the
    /// converters' resource dictionary are not views and are excluded.
    /// </summary>
    private static IEnumerable<string> ViewFiles(string appDir) =>
        new[] { "Shell", "Features" }
            .Select(sub => Path.Combine(appDir, sub))
            .Where(Directory.Exists)
            .SelectMany(dir => Directory.EnumerateFiles(dir, "*.axaml", SearchOption.AllDirectories))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    [Fact]
    public void Every_View_Key_Exists_In_Every_Culture()
    {
        string appDir = Path.Combine(RepoRoot(), "GrblPilot.Avalonia.App");
        var viewKeys = new SortedSet<string>();

        foreach (var file in ViewFiles(appDir))
        {
            string xaml = StripComments(File.ReadAllText(file));
            // Only text-bearing attributes are localised; theme brushes use DynamicResource too.
            foreach (Match match in Regex.Matches(xaml,
                         @"(?:Text|Header|Content|Watermark|Title|ToolTip\.Tip)=""\{DynamicResource\s+([A-Za-z0-9_]+)\}"""))
                viewKeys.Add(match.Groups[1].Value);
        }

        viewKeys.Should().NotBeEmpty("the views must reference localised strings");

        foreach (var culture in new LocalizationService().SupportedCultures)
        {
            var dictionaryKeys = KeysOf(Path.Combine(appDir, "Locale", $"Strings.{culture}.axaml"));
            var missing = viewKeys.Except(dictionaryKeys).ToList();

            missing.Should().BeEmpty($"every key used by a view must exist in Strings.{culture}.axaml");
        }
    }

    [Fact]
    public void Cultures_Define_The_Same_Keys()
    {
        string appDir = Path.Combine(RepoRoot(), "GrblPilot.Avalonia.App");
        var cultures = new LocalizationService().SupportedCultures;
        var reference = KeysOf(Path.Combine(appDir, "Locale", $"Strings.{cultures[0]}.axaml"));

        foreach (var culture in cultures.Skip(1))
        {
            var keys = KeysOf(Path.Combine(appDir, "Locale", $"Strings.{culture}.axaml"));
            keys.Should().BeEquivalentTo(reference, $"Strings.{culture}.axaml must mirror the default language");
        }
    }

    [Fact]
    public void Views_Do_Not_Contain_Hardcoded_Hangul_Text()
    {
        string appDir = Path.Combine(RepoRoot(), "GrblPilot.Avalonia.App");
        var offenders = new List<string>();

        foreach (var file in ViewFiles(appDir))
        {
            string[] lines = StripComments(File.ReadAllText(file)).Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (Regex.IsMatch(lines[i], @"[\uAC00-\uD7A3]"))
                    offenders.Add($"{Path.GetRelativePath(appDir, file)}:{i + 1}: {lines[i].Trim()}");
            }
        }

        offenders.Should().BeEmpty("user-visible text belongs in Locale/Strings.*.axaml");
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
