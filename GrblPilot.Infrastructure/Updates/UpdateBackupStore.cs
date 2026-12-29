/*
 * UpdateBackupStore.cs - part of GrblPilot Infrastructure library
 *
 * Manages portable backup snapshots, manifest SHA-256 verification, and updates/state.json.
 */

using System.Security.Cryptography;
using System.Text.Json;
using GrblPilot.Core.Updates;

namespace GrblPilot.Infrastructure.Updates;

/// <summary>
/// File-system backed store kept strictly under <c>&lt;appRoot&gt;/updates/</c> (pure portable).
/// </summary>
public sealed class UpdateBackupStore : IUpdateBackupStore
{
    public const string ManifestFileName = "manifest.json";
    public const string FilesDirectoryName = "files";
    public const string SettingsSnapshotFileName = "appsettings.json.bak";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _appRoot;
    private readonly object _stateLock = new();

    public UpdateBackupStore(string? appRoot = null)
    {
        _appRoot = string.IsNullOrWhiteSpace(appRoot)
            ? AppContext.BaseDirectory
            : Path.GetFullPath(appRoot);
    }

    public string AppRoot => _appRoot;
    public string UpdatesDirectory => Path.Combine(_appRoot, "updates");
    public string BackupsDirectory => Path.Combine(UpdatesDirectory, "backup");
    public string StagingDirectory => Path.Combine(UpdatesDirectory, "staging");
    public string DownloadsDirectory => Path.Combine(UpdatesDirectory, "downloads");
    public string StateFilePath => Path.Combine(UpdatesDirectory, "state.json");
    public string VerifiedMarkerPath => Path.Combine(UpdatesDirectory, "startup.verified");

    public UpdateState LoadState()
    {
        lock (_stateLock)
        {
            if (!File.Exists(StateFilePath))
                return new UpdateState();

            try
            {
                string json = File.ReadAllText(StateFilePath);
                return JsonSerializer.Deserialize<UpdateState>(json, JsonOptions) ?? new UpdateState();
            }
            catch
            {
                return new UpdateState();
            }
        }
    }

    public void SaveState(UpdateState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        lock (_stateLock)
        {
            Directory.CreateDirectory(UpdatesDirectory);
            string tempPath = StateFilePath + ".tmp";
            string json = JsonSerializer.Serialize(state, JsonOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, StateFilePath, overwrite: true);
        }
    }

    public IReadOnlyList<BackupEntry> ListBackups()
    {
        if (!Directory.Exists(BackupsDirectory))
            return [];

        var list = new List<BackupEntry>();
        foreach (string dir in Directory.EnumerateDirectories(BackupsDirectory))
        {
            string manifestPath = Path.Combine(dir, ManifestFileName);
            if (!File.Exists(manifestPath))
                continue;

            try
            {
                var manifest = JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(manifestPath), JsonOptions);
                if (manifest is null)
                    continue;

                long totalBytes = manifest.Files.Sum(f => f.SizeBytes);
                bool hasSettings = File.Exists(Path.Combine(dir, SettingsSnapshotFileName));
                bool isValid = VerifyManifestQuick(dir, manifest);

                list.Add(new BackupEntry(
                    manifest.BackupId,
                    manifest.Version,
                    manifest.CreatedUtc,
                    dir,
                    manifest.Files.Count,
                    totalBytes,
                    isValid,
                    hasSettings));
            }
            catch
            {
                // Ignore corrupt metadata folder when enumerating.
            }
        }

        return list.OrderByDescending(b => b.CreatedUtc).ToList();
    }

    public BackupEntry? GetLatestValidBackup() =>
        ListBackups().FirstOrDefault(b => b.IsValid);

    public bool VerifyBackup(string backupId, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(backupId))
        {
            error = "Backup ID가 비어 있습니다.";
            return false;
        }

        string backupDir = Path.Combine(BackupsDirectory, backupId);
        string manifestPath = Path.Combine(backupDir, ManifestFileName);
        if (!File.Exists(manifestPath))
        {
            error = $"백업 매니페스트가 없습니다: {backupId}";
            return false;
        }

        BackupManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(manifestPath), JsonOptions);
        }
        catch (Exception ex)
        {
            error = $"백업 매니페스트 손상: {ex.Message}";
            return false;
        }

        if (manifest is null || manifest.Files.Count == 0)
        {
            error = "백업 매니페스트에 파일 목록이 없습니다.";
            return false;
        }

        string filesRoot = Path.Combine(backupDir, FilesDirectoryName);
        foreach (var entry in manifest.Files)
        {
            string fullPath = Path.Combine(filesRoot, entry.RelativePath);
            if (!File.Exists(fullPath))
            {
                error = $"백업 파일 누락: {entry.RelativePath}";
                return false;
            }

            var info = new FileInfo(fullPath);
            if (info.Length != entry.SizeBytes)
            {
                error = $"백업 파일 크기 불일치: {entry.RelativePath}";
                return false;
            }

            string actualHash = ComputeSha256(fullPath);
            if (!string.Equals(actualHash, entry.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                error = $"백업 파일 해시 불일치: {entry.RelativePath}";
                return false;
            }
        }

        return true;
    }

    public void MarkVersionBlocked(string version)
    {
        if (string.IsNullOrWhiteSpace(version))
            return;

        lock (_stateLock)
        {
            var state = LoadState();
            if (!state.BlockedVersions.Any(v => string.Equals(v, version, StringComparison.OrdinalIgnoreCase)))
                state.BlockedVersions.Add(version);
            state.LastRolledBackVersion = version;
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

    public void MarkStartupVerified(string currentVersion)
    {
        Directory.CreateDirectory(UpdatesDirectory);
        File.WriteAllText(VerifiedMarkerPath, $"{currentVersion}|{DateTimeOffset.UtcNow:O}");

        lock (_stateLock)
        {
            var state = LoadState();
            state.CurrentVersion = currentVersion;
            state.PendingVerification = false;
            state.PendingBackupId = null;
            state.PendingFromVersion = null;
            SaveState(state);
        }
    }

    private static bool VerifyManifestQuick(string backupDir, BackupManifest manifest)
    {
        if (manifest.Files.Count == 0)
            return false;

        string filesRoot = Path.Combine(backupDir, FilesDirectoryName);
        foreach (var entry in manifest.Files)
        {
            string fullPath = Path.Combine(filesRoot, entry.RelativePath);
            if (!File.Exists(fullPath))
                return false;
            if (new FileInfo(fullPath).Length != entry.SizeBytes)
                return false;
        }
        return true;
    }

    public static string ComputeSha256(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        byte[] hash = SHA256.HashData(stream);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
