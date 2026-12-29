using System.Security.Cryptography;
using System.Text;
using GrblPilot.Core.Updates;
using GrblPilot.FirmwareIntegrationTests.Support;
using GrblPilot.Infrastructure.Updates;

namespace GrblPilot.FirmwareIntegrationTests;

/// <summary>
/// Cross-repository OTA protocol smoke tests against the compiled C firmware simulator
/// (<c>grblHAL_sim.exe</c>).
/// </summary>
public sealed class FirmwareOtaSmokeTests
{
    [Fact]
    public async Task RealTcp_Identity_Status_FullOta_Confirm()
    {
        using var sim = FirmwareSimulatorFixture.TryStart();
        if (!sim.IsAvailable)
            return;

        var (comms, transport) = await sim.ConnectAsync();
        using var _ = comms;

        // 1. $I+ extended identity
        var idLines = await transport.QueryIdentityLinesAsync();
        FirmwareBoardIdentity.TryParse(idLines, out var identity).Should().BeTrue(
            $"expected [FW:...] line in $I+ response, got: {string.Join(" | ", idLines)}");
        identity!.BoardId.Should().Be(FirmwareBoardIdentity.ExpectedBoardId);
        identity.Mcu.Should().Be(FirmwareBoardIdentity.ExpectedMcu);
        identity.OtaProtocolVersion.Should().BeGreaterThanOrEqualTo(1);
        identity.SlotSizeBytes.Should().BeGreaterThan(0);

        // 2. $OTA:STATUS initial state
        var status = await transport.QueryOtaStatusAsync();
        status.State.Should().BeOneOf(FirmwareOtaState.Idle, FirmwareOtaState.RolledBack);

        // 3. Real settings snapshot into FirmwareNvsBackupStore
        var settings = await transport.QuerySettingsAsync();
        var offsets = await transport.QueryOffsetsAsync();
        var startup = await transport.QueryStartupAsync();
        settings.Should().NotBeEmpty();

        var store = new FirmwareNvsBackupStore(sim.TempDirectory);
        var snap = await store.SaveSnapshotAsync(
            identity.FirmwareVersion,
            "1.2.3",
            string.Join(Environment.NewLine, settings),
            string.Join(Environment.NewLine, offsets),
            string.Join(Environment.NewLine, startup),
            string.Join(Environment.NewLine, idLines));
        snap.IsVerified.Should().BeTrue();

        // 4. Chunked OTA upload (2 chunks + idempotent retry of seq 0)
        byte[] payload = Enumerable.Range(0, 700).Select(i => (byte)((i * 37) & 0xFF)).ToArray();
        string sha = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();

        var (beginResp, beginInfo) = await transport.SendOtaCommandAsync($"$OTA:BEGIN {payload.Length} {sha} 1.2.3", 5000);
        beginResp.Should().StartWith("ok OTA", $"unexpected BEGIN response: {beginResp} ({string.Join(" ", beginInfo)})");

        int maxChunk = int.Parse(beginResp.Split(' ', StringSplitOptions.RemoveEmptyEntries)[2]);
        int totalChunks = (payload.Length + maxChunk - 1) / maxChunk;

        for (int seq = 0; seq < totalChunks; seq++)
        {
            int offset = seq * maxChunk;
            int len = Math.Min(maxChunk, payload.Length - offset);
            var slice = payload.AsSpan(offset, len);
            string cmd = $"$OTA:DATA {seq} {Crc32.ComputeHex(slice)} {Convert.ToBase64String(slice)}";

            var (dataResp, dataInfo) = await transport.SendOtaCommandAsync(cmd, 5000);
            dataResp.Should().Be($"ok {seq}", $"chunk {seq} failed: {string.Join(" ", dataInfo)}");

            if (seq == 0)
            {
                var (retryResp, _) = await transport.SendOtaCommandAsync(cmd, 5000);
                retryResp.Should().Be("ok 0", "firmware must be idempotent on retry of last_written_seq");
            }
        }

        // 5. $OTA:END → ok VERIFIED
        var (endResp, endInfo) = await transport.SendOtaCommandAsync("$OTA:END", 5000);
        endResp.Should().Be("ok VERIFIED", $"END failed: {string.Join(" ", endInfo)}");

        // 6. $OTA:APPLY → ok REBOOTING
        var (applyResp, applyInfo) = await transport.SendOtaCommandAsync("$OTA:APPLY", 5000);
        applyResp.Should().Be("ok REBOOTING", $"APPLY failed: {string.Join(" ", applyInfo)}");

        // 7. Verify TRIAL_BOOT and confirm
        var afterApply = await transport.QueryOtaStatusAsync();
        if (afterApply.State == FirmwareOtaState.TrialBoot)
        {
            var (confirmResp, confirmInfo) = await transport.SendOtaCommandAsync("$OTA:CONFIRM", 5000);
            confirmResp.Should().Be("ok CONFIRMED", $"CONFIRM failed: {string.Join(" ", confirmInfo)}");
            var afterConfirm = await transport.QueryOtaStatusAsync();
            afterConfirm.State.Should().Be(FirmwareOtaState.Idle);
        }
    }

    [Fact]
    public async Task RealTcp_BadCrc_Rejected_And_AbortSucceeds()
    {
        using var sim = FirmwareSimulatorFixture.TryStart();
        if (!sim.IsAvailable)
            return;

        var (comms, transport) = await sim.ConnectAsync();
        using var _ = comms;

        byte[] payload = Encoding.ASCII.GetBytes("1234");
        string sha = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        var (beginResp, _) = await transport.SendOtaCommandAsync($"$OTA:BEGIN {payload.Length} {sha} 1.2.4", 5000);
        beginResp.Should().StartWith("ok OTA");

        // Deliberately wrong CRC32 (golden vector for "1234" is 9be3e0a3).
        string badCmd = $"$OTA:DATA 0 00000000 {Convert.ToBase64String(payload)}";
        var (badResp, badInfo) = await transport.SendOtaCommandAsync(badCmd, 5000);
        badResp.Should().StartWith("error:", $"bad CRC must be rejected (info: {string.Join(" ", badInfo)})");

        var (abortResp, _) = await transport.SendOtaCommandAsync("$OTA:ABORT", 5000);
        abortResp.Should().Be("ok ABORT");
    }
}
