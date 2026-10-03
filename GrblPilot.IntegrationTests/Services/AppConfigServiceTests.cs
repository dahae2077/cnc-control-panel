using GrblPilot.Avalonia.App.Services;
using GrblPilot.Core.Diagnostics;

namespace GrblPilot.IntegrationTests.Services;

/// <summary>
/// Configuration persistence: a save/load round trip, graceful handling of a corrupt file
/// (kept for inspection instead of silently discarded) and a failed write that is reported
/// rather than thrown.
/// </summary>
public class AppConfigServiceTests
{
    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), $"grblpilot-cfg-{Guid.NewGuid():N}.json");

    [Fact]
    public void Save_Then_Load_RoundTrips_Values()
    {
        var path = TempPath();
        try
        {
            var service = new AppConfigService(Substitute.For<IDiagnosticsService>(), path);
            service.SetString("App", "Locale", "en-US");
            service.SetInt("Connection", "DefaultBaudRate", 38400);
            service.SetBool("Simulator", "Enabled", true);
            service.Save();

            var reloaded = new AppConfigService(Substitute.For<IDiagnosticsService>(), path);

            reloaded.GetString("App", "Locale").Should().Be("en-US");
            reloaded.GetInt("Connection", "DefaultBaudRate").Should().Be(38400);
            reloaded.GetBool("Simulator", "Enabled").Should().BeTrue();
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Corrupt_File_Is_Moved_Aside_And_Reported()
    {
        var path = TempPath();
        File.WriteAllText(path, "{ this is not json");
        var diagnostics = Substitute.For<IDiagnosticsService>();

        try
        {
            var service = new AppConfigService(diagnostics, path);

            service.GetString("App", "Locale", "ko-KR").Should().Be("ko-KR",
                "a corrupt file must not stop the app from starting");
            File.Exists(path + ".invalid").Should().BeTrue(
                "the unreadable file is kept so the user's settings can be recovered");
            diagnostics.Received(1).LogWarning(Arg.Any<string>());
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".invalid")) File.Delete(path + ".invalid");
        }
    }

    [Fact]
    public void Save_Failure_Is_Reported_Not_Thrown()
    {
        // A regular file in place of the parent directory makes directory creation fail.
        var blocker = Path.Combine(Path.GetTempPath(), $"grblpilot-cfg-blocker-{Guid.NewGuid():N}");
        File.WriteAllText(blocker, "not a directory");
        var diagnostics = Substitute.For<IDiagnosticsService>();

        try
        {
            var service = new AppConfigService(diagnostics, Path.Combine(blocker, "appconfig.json"));
            service.SetString("App", "Locale", "en-US");

            var act = () => service.Save();

            act.Should().NotThrow("configuration problems must never take the app down");
            diagnostics.Received(1).LogWarning(Arg.Any<string>());
        }
        finally
        {
            if (File.Exists(blocker)) File.Delete(blocker);
        }
    }
}
