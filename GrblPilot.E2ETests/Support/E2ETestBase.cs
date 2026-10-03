using Xunit.Abstractions;

namespace GrblPilot.E2ETests.Support;

/// <summary>
/// Base class for end-to-end scenarios. It provides <see cref="RunScenario"/>, which owns
/// the session lifetime and turns a failure into a debugging bundle.
/// </summary>
/// <param name="output">Injected by xUnit; the artifact path is reported here.</param>
public abstract class E2ETestBase(ITestOutputHelper output)
{
    /// <summary>How long a scenario waits for the controller to answer before failing.</summary>
    protected static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Runs <paramref name="body"/> against a live session (simulator + app host + window).
    /// On failure the debugging bundle is written, its path is reported through the test
    /// output, and the original exception is rethrown so the test still fails.
    /// </summary>
    protected void RunScenario(string name, Action<E2ESession> body)
    {
        using var session = E2ESession.Start();
        try
        {
            body(session);
        }
        catch (Exception failure)
        {
            string folder = E2EArtifacts.Write(session, name, failure);
            output.WriteLine($"E2E artifacts (screenshot/log/state): {folder}");
            throw;
        }
    }
}
