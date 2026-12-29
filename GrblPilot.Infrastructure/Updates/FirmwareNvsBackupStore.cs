/*
 * FirmwareNvsBackupStore.cs - part of GrblPilot Infrastructure library
 *
 * Pure portable store under <appRoot>/updates/firmware/ for mandatory PC NVS backups,
 * downloaded firmware packages, and state.json (history & blockedVersions).
 */

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GrblPilot.Core.Updates;

namespace GrblPilot.Infrastructure.Updates;

/// <summary>File-system backed store kept strictly under <c>&lt;appRoot&gt;/updates/firmware/</c>.</summary>
public sealed class FirmwareNvsBackupStore : IFirmwareNvsBackupStore
{
    public const string SettingsFileName = "settings.txt";
    public const string OffsetsFileName = "offsets.txt";
    public const string StartupFileName = "startup.txt";
    public const string BuildInfoFileName = "build_info.txt";
    public const string ManifestFileName = "manifest.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private sealed record SnapshotManifest(
        string SnapshotId,
        string FromVersion,
        string TargetVersion,
        DateTimeOffset CreatedUtc,
        Dictionary<string, string> Files);

    private readonly string _appRoot;
    private readonly object _stateLock = new();

    public FirmwareNvsBackupStore(string? appRoot = null)
    {
        _appRoot = string.IsNullOrWhiteSpace(appRoot)
            ? AppContext.BaseDirectory
            : Path.GetFullPath(appRoot);
    }

    public string BaseDirectory => Path.Combine(_appRoot, "updates", "firmware");
    public string DownloadsDirectory => Path.Combine(BaseDirectory, "downloads");
    public string SettingsBackupDirectory => Path.Combine(BaseDirectory, "settings-backup");
    public string StateFilePath => Path.Combine(BaseDirectory, "state.json");

    public FirmwareUpdateState LoadState()
    {
        lock (_stateLock)
        {
            if (!File.Exists(StateFilePath))
                return new FirmwareUpdateState();

            try
            {
                string json = File.ReadAllText(StateFilePath);
                return JsonSerializer.Deserialize<FirmwareUpdateState>(json, JsonOptions) ?? new FirmwareUpdateState();
            }
            catch
            {
                return new FirmwareUpdateState();
            }
        }
    }

    public void SaveState(FirmwareUpdateState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        lock (_stateLock)
        {
            Directory.CreateDirectory(BaseDirectory);
            string tempPath = StateFilePath + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(state, JsonOptions));
            File.Move(tempPath, StateFilePath, overwrite: true);
        }
    }

    public void MarkVersionBlocked(string version, FirmwareRollbackReason reason)
    {
        if (string.IsNullOrWhiteSpace(version))
            return;

        lock (_stateLock)
        {
            var state = LoadState();
            if (!state.BlockedVersions.Any(v => string.Equals(v, version, StringComparison.OrdinalIgnoreCase)))
                state.BlockedVersions.Add(version);
            state.LastRolledBackVersion = version;
            state.LastRollbackReason = reason;
            SaveState(state);
        }
    }

    public void ClearBlockedVersion(string version)
    {
        if (string.IsNullOrWhiteSpace(version))
            return;

        lock (_stateLock)
        {
            var state = LoadState();
            state.BlockedVersions.RemoveAll(v => string.Equals(v, version, StringComparison.OrdinalIgnoreCase));
            SaveState(state);
        }
    }

    public void RecordHistory(FirmwareUpdateHistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (_stateLock)
        {
            var state = LoadState();
            state.History.Insert(0, entry);
            if (state.History.Count > 50)
                state.History.RemoveRange(50, state.History.Count - 50);
            if (string.Equals(entry.Outcome, "Completed", StringComparison.OrdinalIgnoreCase))
                state.LastUpdatedUtc = entry.TimestampUtc;
            SaveState(state);
        }
    }

    public async Task<FirmwareNvsSnapshot> SaveSnapshotAsync(
        string fromVersion,
        string targetVersion,
        string settingsText,
        string offsetsText,
        string startupText,
        string buildInfoText,
        int maxBackups = 10,
        CancellationToken ct = default)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        string safeFrom = SanitizeSegment(fromVersion);
        string safeTo = SanitizeSegment(targetVersion);
        string snapshotId = $"{now:yyyyMMdd-HHmmss}_v{safeFrom}_to_v{safeTo}";
        string dir = Path.Combine(SettingsBackupDirectory, snapshotId);

        // Avoid collision if two backups run within the same second.
        if (Directory.Exists(dir))
        {
            snapshotId = $"{now:yyyyMMdd-HHmmss-fff}_v{safeFrom}_to_v{safeTo}";
            dir = Path.Combine(SettingsBackupDirectory, snapshotId);
        }

        Directory.CreateDirectory(dir);

        var fileContents = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [SettingsFileName] = settingsText ?? string.Empty,
            [OffsetsFileName] = offsetsText ?? string.Empty,
            [StartupFileName] = startupText ?? string.Empty,
            [BuildInfoFileName] = buildInfoText ?? string.Empty
        };

        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (fileName, content) in fileContents)
        {
            string fullPath = Path.Combine(dir, fileName);
            byte[] bytes = Encoding.UTF8.GetBytes(content);
            await File.WriteAllBytesAsync(fullPath, bytes, ct).ConfigureAwait(false);
            hashes[fileName] = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        }

        var manifest = new SnapshotManifest(snapshotId, fromVersion, targetVersion, now, hashes);
        string manifestPath = Path.Combine(dir, ManifestFileName);
        await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(manifest, JsonOptions), ct)
            .ConfigureAwait(false);

        PruneOldBackups(Math.Max(1, maxBackups));

        var snapshot = new FirmwareNvsSnapshot(
            snapshotId,
            fromVersion,
            targetVersion,
            now,
            dir,
            fileContents[SettingsFileName],
            fileContents[OffsetsFileName],
            fileContents[StartupFileName],
            fileContents[BuildInfoFileName],
            hashes,
            IsVerified: false);

        bool verified = VerifySnapshot(snapshot, out _);
        return snapshot with { IsVerified = verified };
    }

    public bool VerifySnapshot(FirmwareNvsSnapshot snapshot, out string? error)
    {
        error = null;
        if (snapshot is null)
        {
            error = "스냅샷이 없습니다.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(snapshot.DirectoryPath) || !Directory.Exists(snapshot.DirectoryPath))
        {
            error = "백업 디렉터리가 존재하지 않습니다.";
            return false;
        }

        string manifestPath = Path.Combine(snapshot.DirectoryPath, ManifestFileName);
        if (!File.Exists(manifestPath))
        {
            error = "백업 manifest.json 파일이 없습니다.";
            return false;
        }

        SnapshotManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<SnapshotManifest>(File.ReadAllText(manifestPath), JsonOptions);
        }
        catch (Exception ex)
        {
            error = $"백업 매니페스트 손상: {ex.Message}";
            return false;
        }

        if (manifest is null || manifest.Files.Count < 4)
        {
            error = "백업 매니페스트 파일 항목이 부족합니다.";
            return false;
        }

        foreach (string required in new[] { SettingsFileName, OffsetsFileName, StartupFileName, BuildInfoFileName })
        {
            if (!manifest.Files.ContainsKey(required))
            {
                error = $"필수 백업 항목 누락: {required}";
                return false;
            }
        }

        foreach (var (fileName, expectedHash) in manifest.Files)
        {
            string fullPath = Path.Combine(snapshot.DirectoryPath, fileName);
            if (!File.Exists(fullPath))
            {
                error = $"백업 파일 누락: {fileName}";
                return false;
            }

            string actualHash = UpdateBackupStore.ComputeSha256(fullPath);
            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                error = $"백업 파일 해시 불일치: {fileName}";
                return false;
            }
        }

        return true;
    }

    public IReadOnlyList<FirmwareNvsSnapshot> ListSnapshots()
    {
        if (!Directory.Exists(SettingsBackupDirectory))
            return [];

        var results = new List<FirmwareNvsSnapshot>();
        foreach (string dir in Directory.EnumerateDirectories(SettingsBackupDirectory))
        {
            string manifestPath = Path.Combine(dir, ManifestFileName);
            if (!File.Exists(manifestPath))
                continue;

            try
            {
                var manifest = JsonSerializer.Deserialize<SnapshotManifest>(File.ReadAllText(manifestPath), JsonOptions);
                if (manifest is null)
                    continue;

                string settings = ReadIfExists(Path.Combine(dir, SettingsFileName));
                string offsets = ReadIfExists(Path.Combine(dir, OffsetsFileName));
                string startup = ReadIfExists(Path.Combine(dir, StartupFileName));
                string buildInfo = ReadIfExists(Path.Combine(dir, BuildInfoFileName));

                var snap = new FirmwareNvsSnapshot(
                    manifest.SnapshotId,
                    manifest.FromVersion,
                    manifest.TargetVersion,
                    manifest.CreatedUtc,
                    dir,
                    settings,
                    offsets,
                    startup,
                    buildInfo,
                    manifest.Files,
                    IsVerified: false);

                bool ok = VerifySnapshot(snap, out _);
                results.Add(snap with { IsVerified = ok });
            }
            catch
            {
                // Skip unreadable directory.
            }
        }

        return results.OrderByDescending(s => s.CreatedUtc).ToList();
    }

    private void PruneOldBackups(int maxBackups)
    {
        if (!Directory.Exists(SettingsBackupDirectory))
            return;

        var dirs = new DirectoryInfo(SettingsBackupDirectory)
            .GetDirectories()
            .OrderByDescending(d => d.CreationTimeUtc)
            .ToList();

        for (int i = maxBackups; i < dirs.Count; i++)
        {
            try { dirs[i].Delete(recursive: true); }
            catch { /* ignore cleanup failure */ }
        }
    }

    private static string ReadIfExists(string path) =>
        File.Exists(path) ? File.ReadAllText(path) : string.Empty;

    private static string SanitizeSegment(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "unknown";
        var sb = new StringBuilder(value.Length);
        foreach (char ch in value.Trim())
            sb.Append(char.IsLetterOrDigit(ch) || ch is '.' or '-' ? ch : '_');
        return sb.ToString();
    }
}
