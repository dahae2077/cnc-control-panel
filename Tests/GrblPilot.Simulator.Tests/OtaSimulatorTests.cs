using System.Security.Cryptography;
using System.Text;
using GrblPilot.Simulator;

namespace GrblPilot.Simulator.Tests;

public class OtaSimulatorTests
{
    private static (OtaSimulator Ota, VirtualMachine Machine, List<string> Lines) Create()
    {
        var config = new SimulatorConfig();
        var machine = new VirtualMachine(config);
        var lines = new List<string>();
        var ota = new OtaSimulator(config, machine, lines.Add);
        return (ota, machine, lines);
    }

    [Fact]
    public void HappyPath_FullTransfer_TrialBoot_Confirm()
    {
        var (ota, _, lines) = Create();
        byte[] payload = Encoding.ASCII.GetBytes("123456789");
        string sha = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        string crc = OtaSimulator.ComputeCrc32Hex(payload);
        string b64 = Convert.ToBase64String(payload);

        Assert.Contains("[FW:1.0.0|BOARD:cnc-controller-6x|MCU:stm32h743|", ota.BuildIdentityLine());

        ota.Handle($"$OTA:BEGIN {payload.Length} {sha} 1.1.0");
        Assert.Equal("ok OTA 512 524288", lines[^1]);

        ota.Handle($"$OTA:DATA 0 {crc} {b64}");
        Assert.Equal("ok 0", lines[^1]);

        // Idempotent retry of last seq
        ota.Handle($"$OTA:DATA 0 {crc} {b64}");
        Assert.Equal("ok 0", lines[^1]);

        ota.Handle("$OTA:END");
        Assert.Equal("ok VERIFIED", lines[^1]);

        ota.Handle("$OTA:APPLY");
        Assert.Equal("ok REBOOTING", lines[^1]);
        Assert.Equal("TRIAL_BOOT", ota.State);
        Assert.Equal("1.1.0", ota.ActiveVersion);
        Assert.Equal("1.0.0", ota.BackupVersion);

        ota.Handle("$OTA:CONFIRM");
        Assert.Equal("ok CONFIRMED", lines[^1]);
        Assert.Equal("IDLE", ota.State);
    }

    [Fact]
    public void FaultInjection_CrcErrorOnce_HashMismatch_AndRollback()
    {
        var (ota, _, lines) = Create();
        byte[] payload = Encoding.ASCII.GetBytes("1234");
        string sha = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        string crc = OtaSimulator.ComputeCrc32Hex(payload);
        string b64 = Convert.ToBase64String(payload);

        ota.InjectCrcErrorOnce = true;
        ota.Handle($"$OTA:BEGIN {payload.Length} {sha} 1.2.0");
        ota.Handle($"$OTA:DATA 0 {crc} {b64}");
        Assert.Equal("error:3", lines[^1]);
        Assert.Equal("[MSG:OTA:CRC_MISMATCH]", lines[^2]);

        // Retry succeeds
        ota.Handle($"$OTA:DATA 0 {crc} {b64}");
        Assert.Equal("ok 0", lines[^1]);

        // Hash mismatch on END
        ota.InjectHashMismatch = true;
        ota.Handle("$OTA:END");
        Assert.Equal("error:3", lines[^1]);
        Assert.Equal("[MSG:OTA:HASH_MISMATCH]", lines[^2]);

        // Clean session and apply then rollback
        ota.InjectHashMismatch = false;
        ota.Handle($"$OTA:BEGIN {payload.Length} {sha} 1.2.0");
        ota.Handle($"$OTA:DATA 0 {crc} {b64}");
        ota.Handle("$OTA:END");
        ota.Handle("$OTA:APPLY");
        Assert.Equal("1.2.0", ota.ActiveVersion);

        ota.Handle("$OTA:ROLLBACK");
        Assert.Equal("ok REBOOTING", lines[^1]);
        Assert.Equal("1.0.0", ota.ActiveVersion);
        Assert.Equal("ROLLED_BACK", ota.State);
        Assert.Equal(1, ota.RollbackReason);
    }
}
