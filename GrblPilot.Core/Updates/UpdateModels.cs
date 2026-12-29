/*
 * UpdateModels.cs - part of GrblPilot Core library
 *
 * Portable GitHub release update, mandatory backup, and rollback contracts.
 */

namespace GrblPilot.Core.Updates;

/// <summary>Result status returned when checking GitHub releases.</summary>
public enum UpdateCheckStatus
{
    UpToDate,
    UpdateAvailable,
    BlockedVersion,
    Failed
}

/// <summary>Metadata describing a published GitHub release asset.</summary>
public sealed record UpdateInfo(
    string TagName,
    string Version,
    string ReleaseNotes,
    string AssetName,
    string DownloadUrl,
    string? Sha256Url,
    DateTimeOffset? PublishedAt,
    string? ExpectedSha256 = null);

/// <summary>Outcome of checking for updates against GitHub Releases.</summary>
public sealed record UpdateCheckResult(
    UpdateCheckStatus Status,
    string CurrentVersion,
    UpdateInfo? Latest = null,
    string? ErrorMessage = null);

/// <summary>Single file entry recorded inside a backup manifest.</summary>
public sealed record BackupFileEntry(
    string RelativePath,
    long SizeBytes,
    string Sha256);

/// <summary>Integrity manifest stored alongside every mandatory backup snapshot.</summary>
public sealed record BackupManifest(
    string BackupId,
    string Version,
    DateTimeOffset CreatedUtc,
    bool IncludesSettingsSnapshot,
    IReadOnlyList<BackupFileEntry> Files);

/// <summary>Summary of an available local backup snapshot.</summary>
public sealed record BackupEntry(
    string BackupId,
    string Version,
    DateTimeOffset CreatedUtc,
    string DirectoryPath,
    int FileCount,
    long TotalBytes,
    bool IsValid,
    bool HasSettingsSnapshot);

/// <summary>Persistent state stored at <c>updates/state.json</c> inside the app folder.</summary>
public sealed class UpdateState
{
    public string CurrentVersion { get; set; } = "0.0.0";
    public bool PendingVerification { get; set; }
    public string? PendingBackupId { get; set; }
    public string? PendingFromVersion { get; set; }
    public DateTimeOffset? LastUpdatedUtc { get; set; }
    public DateTimeOffset? LastCheckedUtc { get; set; }
    public string? LastRolledBackVersion { get; set; }
    public List<string> BlockedVersions { get; set; } = new();
}

/// <summary>Safety check result indicating whether applying or rolling back is allowed right now.</summary>
public sealed record UpdateGuardResult(bool CanProceed, string? Reason = null)
{
    public static UpdateGuardResult Allowed { get; } = new(true);
    public static UpdateGuardResult Blocked(string reason) => new(false, reason);
}

/// <summary>Configuration options for the portable GitHub updater.</summary>
public sealed class UpdaterOptions
{
    public bool Enabled { get; set; } = true;
    public bool CheckOnStartup { get; set; } = true;
    public string GitHubOwner { get; set; } = "dahae2077";
    public string GitHubRepo { get; set; } = "cnc-control-panel";
    public int MaxBackups { get; set; } = 1;
    public int StartupTimeoutSeconds { get; set; } = 15;
    public int RequestTimeoutSeconds { get; set; } = 10;
}
