using System.IO;
using System.Text;

namespace GrblPilot.UITests.Support;

/// <summary>
/// The debug bundle a failing scenario leaves behind: <c>failure.txt</c>, <c>log.txt</c>,
/// <c>state.txt</c> and <c>screen.png</c> (docs/wpf-migration-design.md §7).
/// </summary>
public sealed class UiArtifacts
{
    /// <summary>Bundle directory for one scenario; the path is printed so it can be opened.</summary>
    public UiArtifacts(string scenario)
    {
        Root = Environment.GetEnvironmentVariable("GRBLPILOT_E2E_ARTIFACTS") is { Length: > 0 } custom
            ? Path.Combine(custom, scenario)
            : Path.Combine(Path.GetTempPath(), "grblpilot-e2e", scenario);

        Directory.CreateDirectory(Root);
    }

    /// <summary>Directory holding this scenario's bundle.</summary>
    public string Root { get; }

    /// <summary>Writes the failure report and returns the path.</summary>
    public string WriteFailure(string report) => Write("failure.txt", report);

    /// <summary>Writes the application log and returns the path.</summary>
    public string WriteLog(IEnumerable<string> lines) =>
        Write("log.txt", string.Join(Environment.NewLine, lines));

    /// <summary>Writes the view-model snapshot and returns the path.</summary>
    public string WriteState(string state) => Write("state.txt", state);

    /// <summary>Path of the screenshot a scenario saves (<see cref="Ui.Capture"/>).</summary>
    public string ScreenPath => Path.Combine(Root, "screen.png");

    private string Write(string name, string content)
    {
        string path = Path.Combine(Root, name);
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return path;
    }
}
