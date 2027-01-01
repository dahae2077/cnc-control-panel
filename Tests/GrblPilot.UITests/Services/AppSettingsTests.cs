using GrblPilot.App.Services;
using GrblPilot.Core.Milling;
using GrblPilot.Core.Protocol;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GrblPilot.UITests.Services;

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
        config.GetValue<string>("Simulator:AutoLoadFile").Should().Be("sample_editor_test.nc",
            "a DEBUG run opens the NC editor test sample (syntax highlighting, auto-spacing, block skip, expressions, and diagnostics)");

        config.GetValue<string>("RealMachine:Host").Should().Be(RealMachineEndpoint.Host,
            "the fixed real-machine address lives in code; the deployed setting must not drift from it");
        config.GetValue<int>("RealMachine:Port").Should().Be(RealMachineEndpoint.Port);
    }

    [Fact]
    public void MillingFeeds_Are_Deployed_For_Every_Material()
    {
        using var host = Host.CreateDefaultBuilder([]).Build();
        IConfiguration config = host.Services.GetRequiredService<IConfiguration>();

        string[] materials = config.GetSection(MillingFeeds.Section)
            .GetChildren()
            .Select(row => row["Material"] ?? string.Empty)
            .ToArray();

        materials.Should().HaveCount(MillingLibrary.Shipped.Count,
            "the deployed table is the screen's five materials, so an operator can change every one of them");
        foreach (MillingFeedPreset shipped in MillingLibrary.Shipped)
            materials.Should().Contain(shipped.Material.ToString());
    }

    [Fact]
    public void A_Feeds_Row_Overrides_Only_Its_Own_Material()
    {
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Milling:Feeds:0:Material"] = "Brass",
                ["Milling:Feeds:0:FeedRate"] = "123",
                ["Milling:Feeds:0:StepOverPercent"] = "400",
                ["Milling:Feeds:1:Material"] = "Unobtanium",
                ["Milling:Feeds:1:FeedRate"] = "999",
            })
            .Build();

        IReadOnlyList<MillingFeedPreset> table = MillingFeeds.Read(config);

        table.Should().HaveCount(MillingLibrary.Shipped.Count,
            "a material the file leaves out keeps its shipped row");
        table.First(p => p.Material == MillingMaterial.Brass).FeedRate.Should().Be(123);
        table.First(p => p.Material == MillingMaterial.Brass).StepOverPercent.Should().Be(100,
            "a stepover wider than the tool is brought back to the tool");
        table.Should().NotContain(p => p.FeedRate == 999,
            "a material the screen does not offer has no row to put the number in");
    }

    [Fact]
    public void Simulator_Fixture_Is_Deployed_Next_To_The_App()
    {
        // The file DebugAutoConnect opens, taken from the setting itself: a file that is deployed but
        // never configured — or configured and not deployed — is the failure this catches.
        using var host = Host.CreateDefaultBuilder([]).Build();
        string configured = host.Services.GetRequiredService<IConfiguration>()
            .GetValue<string>("Simulator:AutoLoadFile")!;

        string fixture = Path.Combine(AppContext.BaseDirectory, configured);

        File.Exists(fixture).Should().BeTrue(
            $"'{configured}' must be copied to the output directory (DebugAutoConnect reads it by name)");
    }
}
