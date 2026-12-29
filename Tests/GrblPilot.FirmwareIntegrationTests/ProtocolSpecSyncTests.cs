using GrblPilot.FirmwareIntegrationTests.Support;
using GrblPilot.Infrastructure.Updates;

namespace GrblPilot.FirmwareIntegrationTests;

/// <summary>Verifies shared protocol specification files remain synchronized across both repositories.</summary>
public sealed class ProtocolSpecSyncTests
{
    [Fact]
    public void OtaProtocolSpec_Sha256_MatchesCanonicalFirmwareRepo()
    {
        string repoRoot = FirmwareSimulatorFixture.FindRepoRoot();
        string mirrorPath = Path.Combine(repoRoot, "agent", "specs", "ota_protocol_spec.md");
        string canonicalPath = Path.GetFullPath(Path.Combine(
            repoRoot, "..", "GrblHAL Board Project", "docs", "firmware", "ota_protocol_spec.md"));

        File.Exists(mirrorPath).Should().BeTrue($"mirror spec missing at {mirrorPath}");
        if (!File.Exists(canonicalPath))
            return; // Standalone clone without sibling firmware repository.

        string mirrorHash = UpdateBackupStore.ComputeSha256(mirrorPath);
        string canonicalHash = UpdateBackupStore.ComputeSha256(canonicalPath);
        mirrorHash.Should().Be(canonicalHash,
            "ota_protocol_spec.md must remain byte-for-byte identical between both repositories");
    }
}
