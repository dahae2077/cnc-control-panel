using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Updates;
using GrblPilot.Infrastructure.Updates;
using NSubstitute;

namespace GrblPilot.UnitTests.Updates;

public class FirmwareUpdateUnitTests : IDisposable
{
    private readonly string _tempDir;

    public FirmwareUpdateUnitTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "GrblPilot_FwTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true); }
        catch { }
    }

    [Fact]
    public void GoldenVectors_Crc32_Base64_Sha256_MatchSpecSection6()
    {
        byte[] vec4 = Encoding.ASCII.GetBytes("1234");
        Convert.ToBase64String(vec4).Should().Be("MTIzNA==");
        Crc32.ComputeHex(vec4).Should().Be("9be3e0a3");
        $"$OTA:DATA 0 {Crc32.ComputeHex(vec4)} {Convert.ToBase64String(vec4)}"
            .Should().Be("$OTA:DATA 0 9be3e0a3 MTIzNA==");

        byte[] vec9 = Encoding.ASCII.GetBytes("123456789");
        Crc32.ComputeHex(vec9).Should().Be("cbf43926");
        Convert.ToHexString(SHA256.HashData(vec9)).ToLowerInvariant()
            .Should().Be("15e2b0d3c33891ebb0f1ef609ec419420c20e320ce94c65fbc8c3312448eb225");
    }

    [Fact]
    public void IdentityParser_ParsesValidLineAndIgnoresUnknownKeysAndCaps()
    {
        string[] lines =
        [
            "[VER:1.1f.20230401:grblHAL]",
            "[FW:1.0.0|BOARD:cnc-controller-6x|MCU:stm32h743|HW:1|PROTO:1|OTA:1|SLOT:524288|CAPS:OTA,NVS_BKP,FUTURE_CAP|EXTRA:foo]",
            "ok"
        ];

        FirmwareBoardIdentity.TryParse(lines, out var id).Should().BeTrue();
        id!.FirmwareVersion.Should().Be("1.0.0");
        id.BoardId.Should().Be("cnc-controller-6x");
        id.Mcu.Should().Be("stm32h743");
        id.HwRevision.Should().Be(1);
        id.ControlProtocolVersion.Should().Be(1);
        id.OtaProtocolVersion.Should().Be(1);
        id.SlotSizeBytes.Should().Be(524288);
        id.HasCapability("OTA").Should().BeTrue();
        id.HasCapability("NVS_BKP").Should().BeTrue();
    }

    [Fact]
    public void OtaStatusParser_ParsesSpecLine()
    {
        string[] lines =
        [
            "[OTA:STATE=TRIAL_BOOT|ACT=1.1.0|BKP=1.0.0|BKP_OK=1|NVS_BKP_OK=1|RB_REASON=2|ATTEMPTS=1|SLOT=524288]",
            "ok"
        ];

        FirmwareOtaStatus.TryParse(lines, out var status).Should().BeTrue();
        status!.State.Should().Be(FirmwareOtaState.TrialBoot);
        status.ActiveVersion.Should().Be("1.1.0");
        status.BackupVersion.Should().Be("1.0.0");
        status.HasValidBackup.Should().BeTrue();
        status.HasValidNvsBackup.Should().BeTrue();
        status.LastRollbackReason.Should().Be(FirmwareRollbackReason.BootLimit);
        status.BootAttempts.Should().Be(1);
        status.SlotSizeBytes.Should().Be(524288);
    }

    [Fact]
    public void CompatibilityEvaluator_ClassifiesAllThreeLevels()
    {
        var opts = new FirmwareUpdaterOptions();

        var ok = new FirmwareBoardIdentity("1.0.0", "cnc-controller-6x", "stm32h743", 1, 1, 1, 524288,
            new HashSet<string>(["OTA", "NVS_BKP"]));
        FirmwareCompatibilityEvaluator.EvaluateController(ok, opts).Level
            .Should().Be(FirmwareCompatibilityLevel.Compatible);

        var degraded = ok with { Capabilities = new HashSet<string>(["OTA"]) };
        var degResult = FirmwareCompatibilityEvaluator.EvaluateController(degraded, opts);
        degResult.Level.Should().Be(FirmwareCompatibilityLevel.Degraded);
        degResult.MissingCapabilities.Should().Contain("NVS_BKP");
        degResult.RequiresFirmwareUpdate.Should().BeTrue();

        var oldProto = ok with { ControlProtocolVersion = 0 };
        FirmwareCompatibilityEvaluator.EvaluateController(oldProto, opts).RequiresFirmwareUpdate.Should().BeTrue();
        FirmwareCompatibilityEvaluator.EvaluateController(oldProto, opts).Level.Should().Be(FirmwareCompatibilityLevel.Incompatible);

        var newProto = ok with { ControlProtocolVersion = 2 };
        FirmwareCompatibilityEvaluator.EvaluateController(newProto, opts).RequiresAppUpdate.Should().BeTrue();
        FirmwareCompatibilityEvaluator.EvaluateController(newProto, opts).Level.Should().Be(FirmwareCompatibilityLevel.Incompatible);
    }

    [Fact]
    public void CompatibilityEvaluator_ReleaseCheckHandlesBlockedAndAppVersion()
    {
        var opts = new FirmwareUpdaterOptions();
        var device = new FirmwareBoardIdentity("1.0.0", "cnc-controller-6x", "stm32h743", 1, 1, 1, 524288,
            new HashSet<string>(["OTA", "NVS_BKP"]));
        var manifest = new FirmwareReleaseManifest(
            1, "1.1.0", "cnc-controller-6x", "stm32h743", 1, "0.2.0", 1, false,
            new FirmwareReleaseAsset("firmware-app.bin", 1024, new string('a', 64)));

        FirmwareCompatibilityEvaluator.EvaluateRelease(device, manifest, "0.2.0", [], opts)
            .Should().Be(FirmwareCheckStatus.UpdateAvailable);

        FirmwareCompatibilityEvaluator.EvaluateRelease(device, manifest, "0.2.0", ["1.1.0"], opts)
            .Should().Be(FirmwareCheckStatus.BlockedVersion);

        FirmwareCompatibilityEvaluator.EvaluateRelease(device, manifest, "0.1.0", [], opts)
            .Should().Be(FirmwareCheckStatus.RequiresAppUpdate);

        var noOta = device with { OtaProtocolVersion = 0 };
        FirmwareCompatibilityEvaluator.EvaluateRelease(noOta, manifest, "0.2.0", [], opts)
            .Should().Be(FirmwareCheckStatus.OtaNotSupported);
    }

    [Fact]
    public void NvsDiff_FlagsSafetyCriticalChanges()
    {
        var diff = FirmwareNvsDiffBuilder.Compute(
            "$10=1\n$100=80.000\n$110=5000.000",
            "$10=3\n$100=160.000\n$110=5000.000",
            "[G54:0.000,0.000,0.000]",
            "[G54:1.000,0.000,0.000]");

        diff.HasChanges.Should().BeTrue();
        diff.HasSafetyCriticalChanges.Should().BeTrue();
        diff.Entries.Should().Contain(e => e.Key == "$100" && e.IsSafetyCritical);
        diff.Entries.Should().Contain(e => e.Key == "$10" && !e.IsSafetyCritical);
        diff.Entries.Should().Contain(e => e.Key == "G54" && e.Category == "$#");
    }

    [Fact]
    public async Task BackupStore_SavesVerifiesAndDetectsTampering()
    {
        var store = new FirmwareNvsBackupStore(_tempDir);
        var snap = await store.SaveSnapshotAsync("1.0.0", "1.1.0", "$100=80\n", "[G54:0,0,0]\n", "", "[FW:1.0.0|BOARD:cnc-controller-6x]\n");

        snap.IsVerified.Should().BeTrue();
        store.VerifySnapshot(snap, out _).Should().BeTrue();

        await File.WriteAllTextAsync(Path.Combine(snap.DirectoryPath, FirmwareNvsBackupStore.SettingsFileName), "$100=999\n");
        store.VerifySnapshot(snap, out string? error).Should().BeFalse();
        error.Should().NotBeNullOrEmpty();

        store.MarkVersionBlocked("1.1.0", FirmwareRollbackReason.BootLimit);
        store.LoadState().BlockedVersions.Should().Contain("1.1.0");
    }

    [Fact]
    public void UpdateGuard_BlocksUnsafeStates()
    {
        var job = Substitute.For<IJobRunner>();
        var machine = Substitute.For<IMachineState>();
        var ver = Substitute.For<IUpdateVersionProvider>();
        ver.CurrentVersion.Returns("0.2.0");
        job.State.Returns(JobState.Idle);
        machine.SpindleState.Returns(SpindleState.Off);
        machine.CoolantState.Returns(CoolantState.Off);

        var guard = new FirmwareUpdateGuard(job, machine, new FirmwareUpdaterOptions(), ver);
        var id = new FirmwareBoardIdentity("1.0.0", "cnc-controller-6x", "stm32h743", 1, 1, 1, 524288,
            new HashSet<string>(["OTA", "NVS_BKP"]));
        var ota = new FirmwareOtaStatus(FirmwareOtaState.Idle, "1.0.0", "0.9.5", true, true, FirmwareRollbackReason.None, 0, 524288);
        var sha = new string('a', 64);
        var pkg = new FirmwareStagedPackage(
            new FirmwareReleaseManifest(1, "1.1.0", "cnc-controller-6x", "stm32h743", 1, "0.2.0", 1, false,
                new FirmwareReleaseAsset("firmware-app.bin", 128, sha)),
            "dummy.bin", null, "manifest.json", sha, 128, DateTimeOffset.UtcNow);
        var bkp = new FirmwareNvsSnapshot("id", "1.0.0", "1.1.0", DateTimeOffset.UtcNow, _tempDir, "", "", "", "",
            new Dictionary<string, string> { ["a"] = "1", ["b"] = "2", ["c"] = "3", ["d"] = "4" }, true);

        guard.Evaluate(true, "Idle", id, ota, pkg, bkp).CanProceed.Should().BeTrue();
        guard.Evaluate(true, "Run", id, ota, pkg, bkp).CanProceed.Should().BeFalse();

        machine.SpindleState.Returns(SpindleState.CW);
        guard.Evaluate(true, "Idle", id, ota, pkg, bkp).CanProceed.Should().BeFalse();
        machine.SpindleState.Returns(SpindleState.Off);

        guard.Evaluate(true, "Idle", id, ota with { State = FirmwareOtaState.TrialBoot }, pkg, bkp).CanProceed.Should().BeFalse();
        guard.Evaluate(true, "Idle", id, ota, pkg, null).CanProceed.Should().BeFalse();
    }

    [Fact]
    public async Task LocalSourceDirectory_CheckAndStage_VerifiesManifestAndBinary()
    {
        string localDir = Path.Combine(_tempDir, "local-fw-pkg");
        Directory.CreateDirectory(localDir);
        byte[] binData = System.Text.Encoding.ASCII.GetBytes("123456789");
        string appPath = Path.Combine(localDir, "firmware-app.bin");
        await File.WriteAllBytesAsync(appPath, binData);
        string appSha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(binData)).ToLowerInvariant();

        string manifestJson = $$"""
            {
              "schemaVersion": 1,
              "version": "1.0.1",
              "boardId": "cnc-controller-6x",
              "mcu": "stm32h743",
              "minHwRevision": 1,
              "minAppVersion": "0.2.0",
              "minOtaProtocolVersion": 1,
              "breakingNvsChange": false,
              "appBin": {
                "name": "firmware-app.bin",
                "sizeBytes": {{binData.Length}},
                "sha256": "{{appSha}}"
              },
              "notes": "local test"
            }
            """;
        string manifestPath = Path.Combine(localDir, "manifest.json");
        await File.WriteAllTextAsync(manifestPath, manifestJson);
        string manifestSha = Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(manifestJson))).ToLowerInvariant();
        await File.WriteAllTextAsync(Path.Combine(localDir, "manifest.json.sha256"), $"{manifestSha}  manifest.json\n");

        var opts = new FirmwareUpdaterOptions { LocalSourceDirectory = localDir };
        var backupStore = Substitute.For<IFirmwareNvsBackupStore>();
        backupStore.DownloadsDirectory.Returns(Path.Combine(_tempDir, "downloads"));
        backupStore.LoadState().Returns(new FirmwareUpdateState());

        var transport = Substitute.For<IFirmwareOtaTransport>();
        transport.IsConnected.Returns(true);
        transport.QueryIdentityLinesAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<string>>(
                ["[FW:1.0.0|BOARD:cnc-controller-6x|MCU:stm32h743|HW:1|PROTO:1|OTA:1|SLOT:524288|CAPS:OTA,NVS_BKP]"]));

        var job = Substitute.For<IJobRunner>();
        var machine = Substitute.For<IMachineState>();
        var ver = Substitute.For<IUpdateVersionProvider>();
        ver.CurrentVersion.Returns("0.2.0");
        var guard = new FirmwareUpdateGuard(job, machine, opts, ver);

        using var svc = new GrblPilot.Infrastructure.Updates.GitHubFirmwareUpdateService(opts, backupStore, transport, guard, ver);

        var check = await svc.CheckForUpdatesAsync();
        check.Status.Should().Be(FirmwareCheckStatus.UpdateAvailable);
        check.Latest.Should().NotBeNull();
        check.Latest!.Version.Should().Be("1.0.1");
        check.Latest.AppBinDownloadUrl.Should().StartWith("file:///");

        var staged = await svc.DownloadAndVerifyAsync(check.Latest);
        staged.AppBinSha256.Should().Be(appSha);
        staged.AppBinSizeBytes.Should().Be(binData.Length);
        File.Exists(staged.AppBinPath).Should().BeTrue();
    }
}
