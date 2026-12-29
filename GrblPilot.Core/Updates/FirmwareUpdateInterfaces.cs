/*
 * FirmwareUpdateInterfaces.cs - part of GrblPilot Core library
 *
 * Service contracts for fail-safe firmware OTA updates, NVS backups, and transport.
 */

namespace GrblPilot.Core.Updates;

/// <summary>Line-oriented transport abstraction over <c>hal.stream</c> for OTA commands.</summary>
public interface IFirmwareOtaTransport
{
    /// <summary>Whether the underlying controller link is currently open.</summary>
    bool IsConnected { get; }

    /// <summary>Sends <c>$I+</c> and collects all response lines up to <c>ok</c>.</summary>
    Task<IReadOnlyList<string>> QueryIdentityLinesAsync(CancellationToken ct = default);

    /// <summary>Sends <c>$OTA:STATUS</c> and parses the response.</summary>
    Task<FirmwareOtaStatus> QueryOtaStatusAsync(CancellationToken ct = default);

    /// <summary>Sends <c>$$</c> and returns the response lines (excluding trailing <c>ok</c>).</summary>
    Task<IReadOnlyList<string>> QuerySettingsAsync(CancellationToken ct = default);

    /// <summary>Sends <c>$#</c> and returns the response lines (excluding trailing <c>ok</c>).</summary>
    Task<IReadOnlyList<string>> QueryOffsetsAsync(CancellationToken ct = default);

    /// <summary>Sends <c>$N</c> and returns the response lines (excluding trailing <c>ok</c>).</summary>
    Task<IReadOnlyList<string>> QueryStartupAsync(CancellationToken ct = default);

    /// <summary>Requests a real-time <c>?</c> status report and returns the raw <c>&lt;...&gt;</c> line.</summary>
    Task<string> QueryStatusReportAsync(CancellationToken ct = default);

    /// <summary>
    /// Sends one <c>$OTA:*</c> command and returns the final acknowledgement/error line plus any
    /// preceding informational lines (such as <c>[MSG:OTA:...]</c>).
    /// </summary>
    Task<(string FinalLine, IReadOnlyList<string> InfoLines)> SendOtaCommandAsync(
        string command,
        int timeoutMs,
        CancellationToken ct = default);

    /// <summary>Writes a single setting/offset/startup line (e.g. <c>$100=80.0</c>) and returns ok/error.</summary>
    Task<string> WriteLineAndWaitAsync(string line, int timeoutMs = 3000, CancellationToken ct = default);

    /// <summary>Waits for the controller to reboot and reconnect within <paramref name="timeout"/>.</summary>
    Task<bool> WaitForReconnectAsync(TimeSpan timeout, CancellationToken ct = default);
}

/// <summary>Manages portable PC-side NVS backups and <c>updates/firmware/state.json</c>.</summary>
public interface IFirmwareNvsBackupStore
{
    string BaseDirectory { get; }
    string DownloadsDirectory { get; }
    string SettingsBackupDirectory { get; }
    string StateFilePath { get; }

    FirmwareUpdateState LoadState();
    void SaveState(FirmwareUpdateState state);

    void MarkVersionBlocked(string version, FirmwareRollbackReason reason);
    void ClearBlockedVersion(string version);
    void RecordHistory(FirmwareUpdateHistoryEntry entry);

    Task<FirmwareNvsSnapshot> SaveSnapshotAsync(
        string fromVersion,
        string targetVersion,
        string settingsText,
        string offsetsText,
        string startupText,
        string buildInfoText,
        int maxBackups = 10,
        CancellationToken ct = default);

    bool VerifySnapshot(FirmwareNvsSnapshot snapshot, out string? error);
    IReadOnlyList<FirmwareNvsSnapshot> ListSnapshots();
}

/// <summary>High-level fail-safe firmware OTA update orchestration contract.</summary>
public interface IFirmwareUpdateService
{
    Task<FirmwareCheckResult> CheckForUpdatesAsync(bool includeBlocked = false, CancellationToken ct = default);

    Task<FirmwareStagedPackage> DownloadAndVerifyAsync(
        FirmwareReleaseManifest manifest,
        IProgress<double>? progress = null,
        CancellationToken ct = default);

    /// <summary>Queries the controller's current <c>$I+</c> identity.</summary>
    Task<FirmwareBoardIdentity?> QueryIdentityAsync(CancellationToken ct = default);

    /// <summary>Queries the controller's current OTA state, backup validity, and rollback history.</summary>
    Task<FirmwareOtaStatus> QueryOtaStatusAsync(CancellationToken ct = default);

    /// <summary>Mandatory PC-side NVS backup (<c>$$</c>, <c>$#</c>, <c>$N</c>, <c>$I+</c>) with SHA-256 manifest.</summary>
    Task<FirmwareNvsSnapshot> BackupNvsToLocalAsync(string targetVersion, CancellationToken ct = default);

    /// <summary>Evaluates all pre-flight hard gates before allowing a flash.</summary>
    FirmwarePreFlightResult EvaluatePreFlight(
        FirmwareBoardIdentity? identity,
        FirmwareOtaStatus? otaStatus,
        string? controllerStateName,
        FirmwareStagedPackage? package,
        FirmwareNvsSnapshot? backup,
        bool isConnected);

    /// <summary>Transfers chunks, triggers bootloader backup/apply, verifies trial boot, and confirms or rolls back.</summary>
    Task<FirmwareFlashResult> FlashWithFailSafeAsync(
        FirmwareStagedPackage package,
        FirmwareNvsSnapshot preFlashBackup,
        IProgress<FirmwareTransferProgress>? progress = null,
        CancellationToken ct = default);

    /// <summary>Requests <c>$OTA:ROLLBACK</c> on the controller to restore Backup + NVS Backup slots.</summary>
    Task<FirmwareRollbackResult> RollbackOnControllerAsync(
        IProgress<FirmwareTransferProgress>? progress = null,
        CancellationToken ct = default);

    /// <summary>Selectively restores <c>$$</c>, <c>$#</c>, and/or <c>$N</c> from a local PC backup snapshot.</summary>
    Task<FirmwareNvsRestoreResult> RestoreNvsFromLocalAsync(
        FirmwareNvsSnapshot snapshot,
        bool restoreSettings = true,
        bool restoreOffsets = true,
        bool restoreStartup = true,
        CancellationToken ct = default);
}
