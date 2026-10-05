/*
 * ArtifactUiTests.cs - part of GrblPilot UI tests
 *
 * Tests for the debugging system itself: a failed scenario has to leave a bundle that is enough to
 * diagnose it — the exception, the unified log, the view-model state and a real frame — and the
 * original failure must still come out (docs/wpf-migration-design.md §6.4).
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>The failure bundle, exercised the only way it can be: by failing on purpose.</summary>
[Collection(UiCollection.Name)]
public sealed class ArtifactUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void AFailingScenario_WritesTheWholeBundle_AndRethrowsTheOriginalFailure()
    {
        var thrown = new InvalidOperationException("simulated scenario failure");

        Action failing = () => RunScenario("artifact-failure-path", (session, artifacts) =>
        {
            // A marker only this scenario writes: it has to appear in the bundle's log.
            session.Log.Write("test:artifact-marker-42");
            session.Ui.Capture(artifacts.ScreenPath);

            Application.Current!.ThemeMode.Should().Be(ThemeMode.Dark,
                "the theme inside a failing scenario (measured while chasing a leak)");

            throw thrown;
        });

        Action act = () => failing();

        act.Should().Throw<InvalidOperationException>()
            .Which.Message.Should().Be("simulated scenario failure",
                "the original failure must surface, not a wrapper");

        Application.Current!.ThemeMode.Should().Be(ThemeMode.Dark,
            "a failing scenario must not leave the process theme changed: everything else runs with it");

        string folder = Path.Combine(Path.GetTempPath(), "grblpilot-e2e", "artifact-failure-path");

        string failure = File.ReadAllText(Path.Combine(folder, "failure.txt"));
        failure.Should().Contain("simulated scenario failure", "the report names what went wrong");
        failure.Should().Contain("--- state ---", "and shows the view model as it was");

        File.ReadAllText(Path.Combine(folder, "log.txt")).Should().Contain("artifact-marker-42",
            "the unified log carries what the app and the controller said");
        File.ReadAllText(Path.Combine(folder, "state.txt")).Should().Contain("mainTab",
            "the state dump is the view model snapshot");

        var screen = new FileInfo(Path.Combine(folder, "screen.png"));
        screen.Exists.Should().BeTrue("a real frame must be captured");
        screen.Length.Should().BeGreaterThan(5_000,
            "a blank frame would be a fraction of this — the window really rendered");

        Output.WriteLine($"bundle: {folder} ({screen.Length} bytes of screen)");
    }
}
