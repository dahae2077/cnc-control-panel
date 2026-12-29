using System.Text.RegularExpressions;

namespace GrblPilot.IntegrationTests.Services;

/// <summary>
/// Ensures every ViewModel passed to <c>IWindowService.ShowDialogAsync</c> / <c>Show</c>
/// has a matching <c>case XxxViewModel</c> arm in <c>WindowService.cs</c>, so a missing
/// dialog mapping fails a test instead of silently doing nothing at runtime.
/// </summary>
public class WindowServiceAuditTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "GrblPilot.slnx")))
            dir = dir.Parent;

        dir.Should().NotBeNull("the repository root must be reachable from the test output folder");
        return dir!.FullName;
    }

    [Fact]
    public void Every_Requested_WindowViewModel_Is_Mapped_In_WindowService()
    {
        string root = RepoRoot();
        string uiDir = Path.Combine(root, "GrblPilot.UI");
        string windowServicePath = Path.Combine(root, "GrblPilot.App", "Services", "WindowService.cs");

        string windowServiceSource = File.ReadAllText(windowServicePath);
        var mapped = Regex.Matches(windowServiceSource, @"\bcase\s+([A-Za-z0-9_]+ViewModel)\b")
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

        mapped.Should().NotBeEmpty("WindowService must map dialog ViewModels");

        var requested = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(uiDir, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                continue;

            string source = File.ReadAllText(file);
            foreach (Match match in Regex.Matches(source,
                         @"\.(?:ShowDialogAsync|Show)\s*\([^;]*?\b([A-Za-z0-9_]+ViewModel)\b"))
            {
                requested.Add(match.Groups[1].Value);
            }
        }

        requested.Should().NotBeEmpty("UI ViewModels request dialogs through IWindowService");

        var unmapped = requested.Where(vm => !mapped.Contains(vm)).ToList();
        unmapped.Should().BeEmpty(
            "every ViewModel requested via IWindowService must have a matching view in WindowService.cs");
    }
}
