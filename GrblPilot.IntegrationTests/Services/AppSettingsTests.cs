using GrblPilot.Avalonia.App.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GrblPilot.IntegrationTests.Services;

/// <summary>
/// appsettings.json used to sit in the project folder without being copied to the output
/// directory and without any code reading it (the debug auto-connect was hard coded).
/// These tests pin the deployment and the values the app actually consumes.
/// </summary>
public class AppSettingsTests
{
    [Fact]
    public void Appsettings_Is_Deployed_And_Readable_By_The_Host()
    {
        using var host = Host.CreateDefaultBuilder([]).Build();
        var config = host.Services.GetRequiredService<IConfiguration>();

        config.GetValue<string>("App:Locale").Should().Be(LocalizationService.DefaultCulture,
            "the UI language is applied from App:Locale at startup");
        config.GetValue<int>("Simulator:Port").Should().Be(2324,
            "DebugAutoConnect uses Simulator:Host/Port instead of a hard coded value");
        config.GetValue<bool>("Simulator:Enabled").Should().BeTrue();
        config.GetValue<string>("Simulator:AutoLoadFile").Should().Be("test_gcode.nc");
    }

    [Fact]
    public void Simulator_Fixture_Is_Deployed_Next_To_The_App()
    {
        // The fixture path used to be a five-level relative path into the repository.
        string fixture = Path.Combine(AppContext.BaseDirectory, "test_gcode.nc");

        File.Exists(fixture).Should().BeTrue(
            "test_gcode.nc must be copied to the output directory (DebugAutoConnect reads it by name)");
    }
}
