using System.Security.Cryptography;
using FluentAssertions;
using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Updates;
using GrblPilot.Infrastructure.Updates;
using GrblPilot.Simulator;
using NSubstitute;

namespace GrblPilot.IntegrationTests;

public class FirmwareOtaIntegrationTests : IDisposable
{
    private readonly string _tempDir;

    public FirmwareOtaIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "GrblPilot_OtaInt_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true); }
        catch { }
    }

    private (GitHubFirmwareUpdateService Service, FirmwareNvsBackupStore Store, OtaSimulator Ota, FirmwareStagedPackage Pkg)
        BuildHarness(byte[] firmwareBytes, string targetVersion)
    {
        var cfg = new SimulatorConfig();
        var machine = new VirtualMachine(cfg);
        var otaRef = new OtaSimulator[1];
        var outBox = new List<string>();
        var responses = new ResponseBuilder(machine, cfg);
        var ota = new OtaSimulator(cfg, machine, outBox.Add);
        otaRef[0] = ota;

        var transport = new DirectSimTransport(ota, machine, cfg, outBox);
        var store = new FirmwareNvsBackupStore(_tempDir);
        var job = Substitute.For<IJobRunner>();
        var mState = Substitute.For<IMachineState>();
        var ver = Substitute.For<IUpdateVersionProvider>();
        job.State.Returns(JobState.Idle);
        mState.SpindleState.Returns(SpindleState.Off);
        mState.CoolantState.Returns(CoolantState.Off);
        ver.CurrentVersion.Returns("0.2.0");

        var opts = new FirmwareUpdaterOptions
        {
            PostBootStabilizeMs = 0,
            ReconnectTimeoutSeconds = 5,
            ChunkSizeBytes = 128
        };
        var guard = new FirmwareUpdateGuard(job, mState, opts, ver);
        var service = new GitHubFirmwareUpdateService(opts, store, transport, guard, ver);

        string binPath = Path.Combine(_tempDir, "firmware-app.bin");
        File.WriteAllBytes(binPath, firmwareBytes);
        string sha = Convert.ToHexString(SHA256.HashData(firmwareBytes)).ToLowerInvariant();
        var manifest = new FirmwareReleaseManifest(
            1, targetVersion, "cnc-controller-6x", "stm32h743", 1, "0.2.0", 1, false,
            new FirmwareReleaseAsset("firmware-app.bin", firmwareBytes.Length, sha));
        var pkg = new FirmwareStagedPackage(manifest, binPath, null, "manifest.json", sha, firmwareBytes.Length, DateTimeOffset.UtcNow);

        return (service, store, ota, pkg);
    }

    private sealed class DirectSimTransport : IFirmwareOtaTransport
    {
        private readonly OtaSimulator _ota;
        private readonly ResponseBuilder _responses;
        private readonly List<string> _out;

        public DirectSimTransport(OtaSimulator ota, VirtualMachine machine, SimulatorConfig cfg, List<string> outBox)
        {
            _ota = ota;
            _out = outBox;
            _responses = new ResponseBuilder(machine, cfg, ota);
        }

        public bool IsConnected => true;
        public Task<IReadOnlyList<string>> QueryIdentityLinesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>(_responses.InfoExtended);
        public Task<FirmwareOtaStatus> QueryOtaStatusAsync(CancellationToken ct = default)
        {
            FirmwareOtaStatus.TryParse([_ota.BuildStatusLine(), "ok"], out var status);
            return Task.FromResult(status!);
        }
        public Task<IReadOnlyList<string>> QuerySettingsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>(_responses.GetSettings().Where(l => l != "ok").ToList());
        public Task<IReadOnlyList<string>> QueryOffsetsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>(_responses.GetNgcParameters().Where(l => l != "ok").ToList());
        public Task<IReadOnlyList<string>> QueryStartupAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<string> QueryStatusReportAsync(CancellationToken ct = default) => Task.FromResult(_responses.BuildStatusReport());
        public Task<(string FinalLine, IReadOnlyList<string> InfoLines)> SendOtaCommandAsync(string command, int timeoutMs, CancellationToken ct = default)
        {
            _out.Clear();
            _ota.Handle(command);
            string final = _out.Count > 0 ? _out[^1] : "error:1";
            var info = _out.Count > 1 ? _out.Take(_out.Count - 1).ToList() : new List<string>();
            return Task.FromResult<(string, IReadOnlyList<string>)>((final, info));
        }
        public Task<string> WriteLineAndWaitAsync(string line, int timeoutMs = 3000, CancellationToken ct = default) => Task.FromResult("ok");
        public Task<bool> WaitForReconnectAsync(TimeSpan timeout, CancellationToken ct = default) => Task.FromResult(true);
    }

    [Fact]
    public async Task FlashWithFailSafe_HappyPath_WithCrcRetry_Confirms()
    {
        byte[] fw = Enumerable.Range(0, 400).Select(i => (byte)(i & 0xFF)).ToArray();
        var (service, _, ota, pkg) = BuildHarness(fw, "1.1.0");
        ota.InjectCrcErrorOnce = true;

        var backup = await service.BackupNvsToLocalAsync("1.1.0");
        var result = await service.FlashWithFailSafeAsync(pkg, backup);

        result.Succeeded.Should().BeTrue();
        result.RolledBack.Should().BeFalse();
        result.Phase.Should().Be(FirmwareTransferPhase.Completed);
        ota.State.Should().Be("IDLE");
        ota.ActiveVersion.Should().Be("1.1.0");
        ota.BackupVersion.Should().Be("1.0.0");
    }

    [Fact]
    public async Task FlashWithFailSafe_TrialBootAlarm_RefusesConfirm_RollsBack_AndBlocksVersion()
    {
        byte[] fw = Enumerable.Range(0, 200).Select(i => (byte)(i & 0xFF)).ToArray();
        var (service, store, ota, pkg) = BuildHarness(fw, "1.9.9");
        ota.InjectTrialBootAlarm = true;

        var backup = await service.BackupNvsToLocalAsync("1.9.9");
        var result = await service.FlashWithFailSafeAsync(pkg, backup);

        result.Succeeded.Should().BeFalse();
        result.RolledBack.Should().BeTrue();
        result.Phase.Should().Be(FirmwareTransferPhase.RolledBack);
        ota.ActiveVersion.Should().Be("1.0.0");
        ota.State.Should().Be("ROLLED_BACK");
        store.LoadState().BlockedVersions.Should().Contain("1.9.9");
    }
}
