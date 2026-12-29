/*
 * UpdateInterfaces.cs - part of GrblPilot Core library
 *
 * Service abstractions for update checking, staging, mandatory backup, rollback, and safety guards.
 */

namespace GrblPilot.Core.Updates;

/// <summary>Reports the running application's version string.</summary>
public interface IUpdateVersionProvider
{
    string CurrentVersion { get; }
}

/// <summary>Evaluates whether it is safe to exit and replace/rollback the application binary.</summary>
public interface IUpdateGuard
{
    UpdateGuardResult EvaluateSafety();
}

/// <summary>Manages portable backup snapshots and <c>updates/state.json</c>.</summary>
public interface IUpdateBackupStore
{
    string UpdatesDirectory { get; }
    string BackupsDirectory { get; }
    string StagingDirectory { get; }
    string DownloadsDirectory { get; }
    string StateFilePath { get; }
    string VerifiedMarkerPath { get; }

    UpdateState LoadState();
    void SaveState(UpdateState state);

    IReadOnlyList<BackupEntry> ListBackups();
    BackupEntry? GetLatestValidBackup();
    bool VerifyBackup(string backupId, out string? error);

    void MarkVersionBlocked(string version);
    void ClearBlockedVersion(string version);
    void MarkStartupVerified(string currentVersion);
}

/// <summary>Checks GitHub Releases, downloads and verifies packages, and launches the updater helper.</summary>
public interface IUpdateService
{
    IUpdateBackupStore BackupStore { get; }
    string CurrentVersion { get; }

    Task<UpdateCheckResult> CheckForUpdatesAsync(bool includeBlocked = false, CancellationToken ct = default);
    Task<string> DownloadAndStageAsync(UpdateInfo release, IProgress<double>? progress = null, CancellationToken ct = default);

    /// <summary>
    /// Validates safety guard and staged package, then starts <c>GrblPilot.Updater.exe --apply</c>.
    /// Caller should shut down the application when this returns <c>true</c>.
    /// </summary>
    bool LaunchApply(UpdateInfo release, string stagingDirectory, out string? error);

    /// <summary>
    /// Validates safety guard and backup integrity, then starts <c>GrblPilot.Updater.exe --rollback</c>.
    /// Caller should shut down the application when this returns <c>true</c>.
    /// </summary>
    bool LaunchRollback(string backupId, bool restoreSettings, out string? error);
}
