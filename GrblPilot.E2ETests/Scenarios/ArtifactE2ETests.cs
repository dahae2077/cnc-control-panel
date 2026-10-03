using Avalonia.Headless.XUnit;
using GrblPilot.E2ETests.Support;
using Xunit.Abstractions;

namespace GrblPilot.E2ETests.Scenarios;

/// <summary>
/// Tests for the debugging system itself: a failed scenario must leave a bundle that is
/// enough to diagnose it (exception + unified log + view-model state + screenshot), and the
/// original failure must still surface.
/// </summary>
[Collection(E2ECollection.Name)]
public class ArtifactE2ETests(ITestOutputHelper output) : E2ETestBase(output)
{
    [AvaloniaFact]
    public void Bundle_ContainsFailureStateLog_AndScreenshot()
    {
        RunScenario("artifact-bundle-contents", session =>
        {
            session.Log.Write("test:", "artifact-marker-42");

            string folder = E2EArtifacts.Write(
                session, "artifact-bundle-contents", new InvalidOperationException("simulated failure"));

            File.Exists(Path.Combine(folder, "failure.txt")).Should().BeTrue();
            File.ReadAllText(Path.Combine(folder, "failure.txt")).Should().Contain("simulated failure");
            File.ReadAllText(Path.Combine(folder, "log.txt")).Should().Contain("artifact-marker-42");
            File.ReadAllText(Path.Combine(folder, "state.txt")).Should().Contain("grbl state");
            File.Exists(Path.Combine(folder, "screen.png")).Should().BeTrue(
                "a real frame must be captured — headless drawing is disabled so Skia renders it");

            File.ReadAllText(Path.Combine(E2EArtifacts.Root, "LATEST.txt")).Should().Be(folder);
        });
    }

    [AvaloniaFact]
    public void FailingScenario_WritesBundle_AndRethrowsTheOriginalFailure()
    {
        Action failing = () => RunScenario("artifact-failure-path", _ =>
            throw new InvalidOperationException("simulated scenario failure"));

        failing.Should().Throw<InvalidOperationException>().WithMessage("simulated scenario failure");

        string latest = File.ReadAllText(Path.Combine(E2EArtifacts.Root, "LATEST.txt"));
        latest.Should().Contain("artifact-failure-path");
        File.ReadAllText(Path.Combine(latest, "failure.txt")).Should().Contain("simulated scenario failure");
    }
}
