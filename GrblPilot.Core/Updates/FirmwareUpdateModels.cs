/*
 * FirmwareUpdateModels.cs - part of GrblPilot Core library
 *
 * Fail-safe firmware OTA update models matching agent/specs/ota_protocol_spec.md (v1.1.0).
 */

using System.Globalization;
using System.Text.Json.Serialization;

namespace GrblPilot.Core.Updates;

/// <summary>OTA state machine values reported by <c>$OTA:STATUS</c>.</summary>
public enum FirmwareOtaState
{
    Idle,
    Staged,
    BackingUp,
    Applying,
    TrialBoot,
    RollbackRequested,
    RolledBack,
    Unknown
}

/// <summary>Rollback reason codes reported by <c>$OTA:STATUS</c> (<c>RB_REASON</c>).</summary>
public enum FirmwareRollbackReason
{
    None = 0,
    Manual = 1,
    BootLimit = 2,
    ActiveCorrupt = 3,
    StagingCorrupt = 4
}

/// <summary>3-level runtime compatibility classification based on <c>$I+</c>.</summary>
public enum FirmwareCompatibilityLevel
{
    Compatible,
    Degraded,
    Incompatible
}

/// <summary>Outcome status returned when checking GitHub Releases for firmware.</summary>
public enum FirmwareCheckStatus
{
    UpToDate,
    UpdateAvailable,
    BlockedVersion,
    IncompatibleHardware,
    RequiresAppUpdate,
    NotConnected,
    OtaNotSupported,
    Failed
}

/// <summary>Phases reported during a fail-safe firmware update or rollback sequence.</summary>
public enum FirmwareTransferPhase
{
    PreFlightCheck,
    BackingUpNvs,
    EnteringOta,
    Transferring,
    VerifyingStaging,
    BackingUpActiveAndNvs,
    Applying,
    Rebooting,
    Reconnecting,
    VerifyingTrialBoot,
    Confirming,
    ComparingNvs,
    Completed,
    RollingBack,
    RolledBack,
    Failed
}

/// <summary>
/// Parsed <c>[FW:...|BOARD:...|MCU:...|HW:...|PROTO:...|OTA:...|SLOT:...|CAPS:...]</c> line from <c>$I+</c>.
/// Unknown keys and unknown capability flags are ignored for forward compatibility.
/// </summary>
public sealed record FirmwareBoardIdentity(
    string FirmwareVersion,
    string BoardId,
    string Mcu,
    int HwRevision,
    int ControlProtocolVersion,
    int OtaProtocolVersion,
    int SlotSizeBytes,
    IReadOnlySet<string> Capabilities)
{
    public const int DefaultSlotSizeBytes = 512 * 1024;
    public const string ExpectedBoardId = "cnc-controller-6x";
    public const string ExpectedMcu = "stm32h743";

    public bool HasCapability(string capability) =>
        Capabilities.Contains(capability);

    public static bool TryParse(IEnumerable<string> lines, out FirmwareBoardIdentity? identity)
    {
        identity = null;
        foreach (string raw in lines)
        {
            if (TryParseLine(raw, out identity))
                return true;
        }
        return false;
    }

    public static bool TryParseLine(string? rawLine, out FirmwareBoardIdentity? identity)
    {
        identity = null;
        if (string.IsNullOrWhiteSpace(rawLine))
            return false;

        string line = rawLine.Trim();
        if (!line.StartsWith("[FW:", StringComparison.OrdinalIgnoreCase) || !line.EndsWith(']'))
            return false;

        string inner = line[1..^1];
        string fw = string.Empty;
        string board = string.Empty;
        string mcu = string.Empty;
        int hw = 1;
        int proto = 1;
        int ota = 0;
        int slot = DefaultSlotSizeBytes;
        var caps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string part in inner.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = part.IndexOf(':');
            if (colon <= 0)
                continue;

            string key = part[..colon].Trim().ToUpperInvariant();
            string value = part[(colon + 1)..].Trim();

            switch (key)
            {
                case "FW":
                    fw = value;
                    break;
                case "BOARD":
                    board = value;
                    break;
                case "MCU":
                    mcu = value;
                    break;
                case "HW":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedHw))
                        hw = parsedHw;
                    break;
                case "PROTO":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedProto))
                        proto = parsedProto;
                    break;
                case "OTA":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedOta))
                        ota = parsedOta;
                    break;
                case "SLOT":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedSlot))
                        slot = parsedSlot;
                    break;
                case "CAPS":
                    foreach (string cap in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        caps.Add(cap);
                    break;
                // Unknown keys are intentionally ignored.
            }
        }

        if (string.IsNullOrWhiteSpace(fw) || string.IsNullOrWhiteSpace(board))
            return false;

        identity = new FirmwareBoardIdentity(fw, board, mcu, hw, proto, ota, slot, caps);
        return true;
    }
}

/// <summary>
/// Parsed <c>[OTA:STATE=...|ACT=...|BKP=...|BKP_OK=...|NVS_BKP_OK=...|RB_REASON=...|ATTEMPTS=...|SLOT=...]</c>
/// line from <c>$OTA:STATUS</c>.
/// </summary>
public sealed record FirmwareOtaStatus(
    FirmwareOtaState State,
    string ActiveVersion,
    string? BackupVersion,
    bool HasValidBackup,
    bool HasValidNvsBackup,
    FirmwareRollbackReason LastRollbackReason,
    int BootAttempts,
    int SlotSizeBytes)
{
    public string LastRollbackReasonDescription => LastRollbackReason switch
    {
        FirmwareRollbackReason.None => "없음",
        FirmwareRollbackReason.Manual => "운용자/제어기 수동 롤백 요청",
        FirmwareRollbackReason.BootLimit => "시험 부팅 3회 초과 (자동 롤백)",
        FirmwareRollbackReason.ActiveCorrupt => "Active 슬롯 손상/해시 불일치",
        FirmwareRollbackReason.StagingCorrupt => "Staging 슬롯 해시 불일치",
        _ => $"알 수 없음 ({(int)LastRollbackReason})"
    };

    public static bool TryParse(IEnumerable<string> lines, out FirmwareOtaStatus? status)
    {
        status = null;
        foreach (string raw in lines)
        {
            if (TryParseLine(raw, out status))
                return true;
        }
        return false;
    }

    public static bool TryParseLine(string? rawLine, out FirmwareOtaStatus? status)
    {
        status = null;
        if (string.IsNullOrWhiteSpace(rawLine))
            return false;

        string line = rawLine.Trim();
        if (!line.StartsWith("[OTA:", StringComparison.OrdinalIgnoreCase) || !line.EndsWith(']'))
            return false;

        string inner = line[5..^1];
        FirmwareOtaState state = FirmwareOtaState.Unknown;
        string activeVersion = string.Empty;
        string? backupVersion = null;
        bool bkpOk = false;
        bool nvsBkpOk = false;
        FirmwareRollbackReason rbReason = FirmwareRollbackReason.None;
        int attempts = 0;
        int slot = FirmwareBoardIdentity.DefaultSlotSizeBytes;

        foreach (string part in inner.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0)
                continue;

            string key = part[..eq].Trim().ToUpperInvariant();
            string value = part[(eq + 1)..].Trim();

            switch (key)
            {
                case "STATE":
                    state = value.ToUpperInvariant() switch
                    {
                        "IDLE" => FirmwareOtaState.Idle,
                        "STAGED" => FirmwareOtaState.Staged,
                        "BACKING_UP" => FirmwareOtaState.BackingUp,
                        "APPLYING" => FirmwareOtaState.Applying,
                        "TRIAL_BOOT" => FirmwareOtaState.TrialBoot,
                        "ROLLBACK_REQUESTED" => FirmwareOtaState.RollbackRequested,
                        "ROLLED_BACK" => FirmwareOtaState.RolledBack,
                        _ => FirmwareOtaState.Unknown
                    };
                    break;
                case "ACT":
                    activeVersion = value;
                    break;
                case "BKP":
                    backupVersion = string.Equals(value, "NONE", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(value)
                        ? null
                        : value;
                    break;
                case "BKP_OK":
                    bkpOk = value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
                    break;
                case "NVS_BKP_OK":
                    nvsBkpOk = value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
                    break;
                case "RB_REASON":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int reasonCode))
                        rbReason = Enum.IsDefined(typeof(FirmwareRollbackReason), reasonCode)
                            ? (FirmwareRollbackReason)reasonCode
                            : FirmwareRollbackReason.None;
                    break;
                case "ATTEMPTS":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedAttempts))
                        attempts = parsedAttempts;
                    break;
                case "SLOT":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedSlot))
                        slot = parsedSlot;
                    break;
            }
        }

        if (state == FirmwareOtaState.Unknown && string.IsNullOrWhiteSpace(activeVersion))
            return false;

        status = new FirmwareOtaStatus(state, activeVersion, backupVersion, bkpOk, nvsBkpOk, rbReason, attempts, slot);
        return true;
    }
}

/// <summary>Binary asset descriptor inside <c>manifest.json</c>.</summary>
public sealed record FirmwareReleaseAsset(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("sizeBytes")] long SizeBytes,
    [property: JsonPropertyName("sha256")] string Sha256);

/// <summary>Release manifest schema matching <c>agent/specs/ota_protocol_spec.md</c> section 4.</summary>
public sealed record FirmwareReleaseManifest(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("boardId")] string BoardId,
    [property: JsonPropertyName("mcu")] string Mcu,
    [property: JsonPropertyName("minHwRevision")] int MinHwRevision,
    [property: JsonPropertyName("minAppVersion")] string MinAppVersion,
    [property: JsonPropertyName("minOtaProtocolVersion")] int MinOtaProtocolVersion,
    [property: JsonPropertyName("breakingNvsChange")] bool BreakingNvsChange,
    [property: JsonPropertyName("appBin")] FirmwareReleaseAsset AppBin,
    [property: JsonPropertyName("factoryBin")] FirmwareReleaseAsset? FactoryBin = null,
    [property: JsonPropertyName("notes")] string Notes = "")
{
    [JsonIgnore]
    public string? AppBinDownloadUrl { get; init; }

    [JsonIgnore]
    public string? FactoryBinDownloadUrl { get; init; }

    [JsonIgnore]
    public string? ManifestDownloadUrl { get; init; }

    [JsonIgnore]
    public string? ManifestSha256DownloadUrl { get; init; }
}

/// <summary>Downloaded and SHA-256 verified firmware package ready to flash.</summary>
public sealed record FirmwareStagedPackage(
    FirmwareReleaseManifest Manifest,
    string AppBinPath,
    string? FactoryBinPath,
    string ManifestPath,
    string AppBinSha256,
    long AppBinSizeBytes,
    DateTimeOffset VerifiedAtUtc);

/// <summary>Integrity-checked local PC snapshot of <c>$$</c>, <c>$#</c>, <c>$N</c>, and <c>$I+</c>.</summary>
public sealed record FirmwareNvsSnapshot(
    string SnapshotId,
    string FromVersion,
    string TargetVersion,
    DateTimeOffset CreatedUtc,
    string DirectoryPath,
    string SettingsText,
    string OffsetsText,
    string StartupText,
    string BuildInfoText,
    IReadOnlyDictionary<string, string> FileHashes,
    bool IsVerified);

/// <summary>Single parameter change between pre-flash PC backup and post-flash controller state.</summary>
public sealed record FirmwareNvsDiffEntry(
    string Key,
    string? PreviousValue,
    string? CurrentValue,
    string Category,
    bool IsSafetyCritical);

/// <summary>Diff result comparing pre-flash and post-flash controller settings.</summary>
public sealed record FirmwareNvsDiff(IReadOnlyList<FirmwareNvsDiffEntry> Entries)
{
    public bool HasChanges => Entries.Count > 0;
    public bool HasSafetyCriticalChanges => Entries.Any(e => e.IsSafetyCritical);
    public static FirmwareNvsDiff Empty { get; } = new([]);
}

/// <summary>3-level compatibility evaluation result.</summary>
public sealed record FirmwareCompatibilityResult(
    FirmwareCompatibilityLevel Level,
    string Summary,
    IReadOnlyList<string> MissingCapabilities,
    string? ActionHint = null,
    bool RequiresFirmwareUpdate = false,
    bool RequiresAppUpdate = false);

/// <summary>Single pre-flight safety gate item.</summary>
public sealed record FirmwarePreFlightItem(
    string Id,
    string Label,
    bool Passed,
    string? Detail = null);

/// <summary>Aggregate pre-flight hard gate result.</summary>
public sealed record FirmwarePreFlightResult(
    bool CanProceed,
    IReadOnlyList<FirmwarePreFlightItem> Items,
    string? BlockingReason = null);

/// <summary>Progress report emitted during firmware transfer/apply/rollback.</summary>
public sealed record FirmwareTransferProgress(
    FirmwareTransferPhase Phase,
    double Percent,
    string Message,
    int CurrentChunk = 0,
    int TotalChunks = 0);

/// <summary>Outcome of checking GitHub Releases for firmware.</summary>
public sealed record FirmwareCheckResult(
    FirmwareCheckStatus Status,
    string? CurrentVersion,
    FirmwareReleaseManifest? Latest = null,
    FirmwareCompatibilityResult? Compatibility = null,
    string? ErrorMessage = null);

/// <summary>Outcome of <see cref="IFirmwareUpdateService.FlashWithFailSafeAsync"/>.</summary>
public sealed record FirmwareFlashResult(
    bool Succeeded,
    bool RolledBack,
    FirmwareTransferPhase Phase,
    string? ActiveVersion,
    FirmwareNvsDiff NvsDiff,
    string? BackupDirectory,
    string Message,
    FirmwareRollbackReason RollbackReason = FirmwareRollbackReason.None);

/// <summary>Outcome of <see cref="IFirmwareUpdateService.RollbackOnControllerAsync"/>.</summary>
public sealed record FirmwareRollbackResult(
    bool Succeeded,
    string? RestoredVersion,
    FirmwareOtaStatus? Status,
    string Message);

/// <summary>Outcome of restoring settings from a local PC backup snapshot.</summary>
public sealed record FirmwareNvsRestoreResult(
    bool Succeeded,
    int RestoredCount,
    IReadOnlyList<string> FailedKeys,
    string Message);

/// <summary>History record stored inside <c>updates/firmware/state.json</c>.</summary>
public sealed record FirmwareUpdateHistoryEntry(
    DateTimeOffset TimestampUtc,
    string? FromVersion,
    string TargetVersion,
    string Outcome,
    string? Note = null);

/// <summary>Persistent firmware updater state at <c>updates/firmware/state.json</c>.</summary>
public sealed class FirmwareUpdateState
{
    public DateTimeOffset? LastCheckedUtc { get; set; }
    public DateTimeOffset? LastUpdatedUtc { get; set; }
    public string? LastRolledBackVersion { get; set; }
    public FirmwareRollbackReason LastRollbackReason { get; set; }
    public List<string> BlockedVersions { get; set; } = new();
    public List<FirmwareUpdateHistoryEntry> History { get; set; } = new();
}

/// <summary>Configuration options bound from <c>appsettings.json</c> <c>FirmwareUpdates</c> section.</summary>
public sealed class FirmwareUpdaterOptions
{
    public bool Enabled { get; set; } = true;
    public bool CheckOnStartup { get; set; }
    public string GitHubOwner { get; set; } = "dahae2077";
    public string GitHubRepo { get; set; } = "cnc-controller-6x";
    /// <summary>When set, loads <c>manifest.json</c> and firmware binaries from this local directory instead of GitHub Releases.</summary>
    public string? LocalSourceDirectory { get; set; }
    public string ExpectedBoardId { get; set; } = FirmwareBoardIdentity.ExpectedBoardId;
    public string ExpectedMcu { get; set; } = FirmwareBoardIdentity.ExpectedMcu;
    public int MinSupportedProto { get; set; } = 1;
    public int MaxSupportedProto { get; set; } = 1;
    public int RequestTimeoutSeconds { get; set; } = 15;
    public int ChunkSizeBytes { get; set; } = 512;
    public int MaxChunkRetries { get; set; } = 5;
    public int ChunkAckTimeoutMs { get; set; } = 3000;
    public int ReconnectTimeoutSeconds { get; set; } = 25;
    public int PostBootStabilizeMs { get; set; } = 2000;
    public bool RequireExplicitNvsMigrationApproval { get; set; } = true;
    public int MaxSettingsBackups { get; set; } = 10;
}
