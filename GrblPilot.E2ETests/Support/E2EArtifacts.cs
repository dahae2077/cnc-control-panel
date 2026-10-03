namespace GrblPilot.E2ETests.Support;

/// <summary>
/// Writes a debugging bundle for a failed end-to-end scenario. The bundle deliberately
/// carries everything needed to diagnose a failure without re-running it: the exception,
/// the unified log (Avalonia + app diagnostics + simulator), the view-model state and a
/// screenshot of the window as it was left.
/// </summary>
public static class E2EArtifacts
{
    /// <summary>
    /// Where bundles are written. Defaults to a temp folder so the repository stays clean;
    /// set <c>GRBLPILOT_E2E_ARTIFACTS</c> (for example in CI) to collect them elsewhere.
    /// </summary>
    public static string Root =>
        Environment.GetEnvironmentVariable("GRBLPILOT_E2E_ARTIFACTS")
        ?? Path.Combine(Path.GetTempPath(), "grblpilot-e2e");

    /// <summary>Writes the bundle for <paramref name="failure"/> and returns its folder.</summary>
    public static string Write(E2ESession session, string scenario, Exception failure)
    {
        string folder = Path.Combine(Root, $"{Sanitize(scenario)}-{DateTime.Now:yyyyMMdd-HHmmss}");
        Directory.CreateDirectory(folder);

        File.WriteAllText(Path.Combine(folder, "failure.txt"), failure.ToString());
        File.WriteAllText(Path.Combine(folder, "state.txt"), session.DumpState());
        File.WriteAllText(Path.Combine(folder, "log.txt"), session.Log.Text);
        session.TryCaptureScreenshot(Path.Combine(folder, "screen.png"));

        // Index file: makes the newest bundle easy to find from a shell or CI step.
        File.WriteAllText(Path.Combine(Root, "LATEST.txt"), folder);

        return folder;
    }

    /// <summary>Makes a scenario name safe to use as a folder name.</summary>
    private static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
    }
}
