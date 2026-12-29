using GrblPilot.FirmwareIntegrationTests.Support;

namespace GrblPilot.FirmwareIntegrationTests;

/// <summary>Smoke tests verifying core grblHAL wire-level commands against the real C simulator.</summary>
public sealed class CoreProtocolSmokeTests
{
    [Fact]
    public async Task CoreCommands_Info_Settings_Offsets_Status_ParserState_Succeed()
    {
        using var sim = FirmwareSimulatorFixture.TryStart();
        if (!sim.IsAvailable)
            return;

        var (comms, transport) = await sim.ConnectAsync();
        using var _ = comms;

        var info = await transport.QueryIdentityLinesAsync();
        info.Should().Contain(l => l.StartsWith("[VER:", StringComparison.OrdinalIgnoreCase));
        info.Should().Contain(l => l.StartsWith("[FIRMWARE:", StringComparison.OrdinalIgnoreCase));

        var settings = await transport.QuerySettingsAsync();
        settings.Should().Contain(l => l.StartsWith("$10=", StringComparison.Ordinal));

        var offsets = await transport.QueryOffsetsAsync();
        offsets.Should().Contain(l => l.StartsWith("[G54:", StringComparison.OrdinalIgnoreCase));

        string status = await transport.QueryStatusReportAsync();
        status.Should().StartWith("<").And.EndWith(">");

        var (gFinal, gInfo) = await transport.SendOtaCommandAsync("$G", 3000);
        gFinal.Should().Be("ok");
        gInfo.Should().Contain(l => l.StartsWith("[GC:", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task SimpleMotion_G90_G0_Executes_And_Acknowledges()
    {
        using var sim = FirmwareSimulatorFixture.TryStart();
        if (!sim.IsAvailable)
            return;

        var (comms, transport) = await sim.ConnectAsync();
        using var _ = comms;

        string unlock = await transport.WriteLineAndWaitAsync("$X");
        unlock.Should().Be("ok");

        string move = await transport.WriteLineAndWaitAsync("G90 G0 X10 Y5");
        move.Should().Be("ok");

        string status = await transport.QueryStatusReportAsync();
        status.Should().StartWith("<").And.EndWith(">");
    }
}
