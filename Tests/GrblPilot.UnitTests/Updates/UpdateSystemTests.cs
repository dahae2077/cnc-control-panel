/*
 * UpdateSystemTests.cs - unit tests for portable updater, mandatory backup, rollback, and safety guard.
 */

using System.Text.Json;
using FluentAssertions;
using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Updates;
using GrblPilot.Infrastructure.Updates;
using NSubstitute;

namespace GrblPilot.UnitTests.Updates;

public sealed class UpdateSystemTests : IDisposable
{
    private readonly string _tempRoot;

    public UpdateSystemTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "GrblPilotUpdateTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }

    [Theory]
    [InlineData("v0.2.0", "0.1.0", 1)]
    [InlineData("0.1.0", "0.1.0", 0)]
    [InlineData("v1.0.0-rc.1", "v1.0.0", -1)]
    [InlineData("1.2.3+build.99", "1.2.3", 0)]
    public void SemanticVersion_Compares_Correctly(string leftRaw, string rightRaw, int expectedSign)
    {
        SemanticVersion.TryParse(leftRaw, out var left).Should().BeTrue();
        SemanticVersion.TryParse(rightRaw, out var right).Should().BeTrue();
        Math.Sign(left.CompareTo(right)).Should().Be(expectedSign);
    }

    [Fact]
    public void MachineUpdateGuard_Allows_Idle_And_Blocks_Active_States()
    {
        var job = Substitute.For<IJobRunner>();
        var machine = Substitute.For<IMachineState>();
        job.State.Returns(JobState.Idle);
        machine.FeedHold.Returns(false);
        machine.SpindleState.Returns(SpindleState.Off);

        var guard = new MachineUpdateGuard(job, machine);
        guard.EvaluateSafety().CanProceed.Should().BeTrue();

        job.State.Returns(JobState.Running);
        guard.EvaluateSafety().CanProceed.Should().BeFalse();

        job.State.Returns(JobState.Idle);
        machine.FeedHold.Returns(true);
        guard.EvaluateSafety().CanProceed.Should().BeFalse();

        machine.FeedHold.Returns(false);
        machine.SpindleState.Returns(SpindleState.CW);
        guard.EvaluateSafety().CanProceed.Should().BeFalse();
    }

    [Fact]
    public void UpdateBackupStore_Verifies_Valid_And_Rejects_Tampered_Backup()
    {
        var store = new UpdateBackupStore(_tempRoot);
        string backupId = "0.1.0_20261229-220000";
        string backupDir = Path.Combine(store.BackupsDirectory, backupId);
        string filesDir = Path.Combine(backupDir, UpdateBackupStore.FilesDirectoryName);
        Directory.CreateDirectory(filesDir);

        string exePath = Path.Combine(filesDir, "GrblPilot.App.exe");
        File.WriteAllText(exePath, "fake-exe-content");
        string hash = UpdateBackupStore.ComputeSha256(exePath);
        long size = new FileInfo(exePath).Length;

        var manifest = new BackupManifest(
            backupId,
            "0.1.0",
            DateTimeOffset.UtcNow,
            IncludesSettingsSnapshot: false,
            [new BackupFileEntry("GrblPilot.App.exe", size, hash)]);

        File.WriteAllText(
            Path.Combine(backupDir, UpdateBackupStore.ManifestFileName),
            JsonSerializer.Serialize(manifest));

        store.VerifyBackup(backupId, out string? okError).Should().BeTrue();
        okError.Should().BeNull();
        store.GetLatestValidBackup()?.BackupId.Should().Be(backupId);

        // Tamper file content (same length) -> SHA-256 verification must fail.
        File.WriteAllText(exePath, "XXXX-exe-content");
        store.VerifyBackup(backupId, out string? tamperError).Should().BeFalse();
        tamperError.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void UpdateBackupStore_Tracks_BlockedVersions_And_StartupVerification()
    {
        var store = new UpdateBackupStore(_tempRoot);
        store.MarkVersionBlocked("0.2.0");

        var state = store.LoadState();
        state.BlockedVersions.Should().Contain("0.2.0");
        state.LastRolledBackVersion.Should().Be("0.2.0");

        store.ClearBlockedVersion("0.2.0");
        store.LoadState().BlockedVersions.Should().NotContain("0.2.0");

        store.MarkStartupVerified("0.2.1");
        File.Exists(store.VerifiedMarkerPath).Should().BeTrue();
        store.LoadState().PendingVerification.Should().BeFalse();
        store.LoadState().CurrentVersion.Should().Be("0.2.1");
    }

    [Fact]
    public void ParseSha256Text_Accepts_Standard_Sha256sum_Format()
    {
        string expected = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        GitHubUpdateService.ParseSha256Text($"{expected}  GrblPilot-win-x64-v0.2.0.zip").Should().Be(expected);
        GitHubUpdateService.ParseSha256Text("not-a-hash").Should().BeNull();
    }
}
