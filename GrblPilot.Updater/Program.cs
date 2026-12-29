/*
 * Program.cs - GrblPilot.Updater (portable self-replace & rollback helper)
 *
 * Modes:
 *   --apply    --pid <id> --app-dir <dir> --staging-dir <dir> --exe <name>
 *              --from-version <v> --to-version <v> [--max-backups 1] [--timeout 15]
 *   --rollback --pid <id> --app-dir <dir> --backup-id <id> --exe <name>
 *              --current-version <v> [--restore-settings]
 */

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GrblPilot.Updater;

internal static class Program
{
    private const string ManifestFileName = "manifest.json";
    private const string FilesDirectoryName = "files";
    private const string SettingsFileName = "appsettings.json";
    private const string SettingsSnapshotFileName = "appsettings.json.bak";
    private const string VerifiedMarkerFileName = "startup.verified";

    private static readonly string[] ProtectedTopLevelNames = ["logs", "updates"];
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static string? _logFile;

    public static int Main(string[] args)
    {
        try
        {
            var opts = ParseArgs(args);
            string appDir = Path.GetFullPath(GetRequired(opts, "--app-dir"));
            _logFile = Path.Combine(appDir, "logs", "updater.log");
            Directory.CreateDirectory(Path.GetDirectoryName(_logFile)!);

            Log($"=== GrblPilot.Updater started: {string.Join(' ', args)} ===");

            int pid = int.TryParse(opts.GetValueOrDefault("--pid"), out int parsedPid) ? parsedPid : -1;
            WaitForProcessExit(pid, TimeSpan.FromSeconds(30));

            if (opts.ContainsKey("--apply"))
                return RunApply(opts, appDir);

            if (opts.ContainsKey("--rollback"))
                return RunRollback(opts, appDir);

            Log("ERROR: Unknown mode. Expected --apply or --rollback.");
            return 2;
        }
        catch (Exception ex)
        {
            Log($"FATAL: {ex}");
            return 1;
        }
    }

    private static int RunApply(Dictionary<string, string> opts, string appDir)
    {
        string stagingDir = Path.GetFullPath(GetRequired(opts, "--staging-dir"));
        string exeName = GetRequired(opts, "--exe");
        string fromVersion = opts.GetValueOrDefault("--from-version", "0.0.0");
        string toVersion = opts.GetValueOrDefault("--to-version", "0.0.0");
        int maxBackups = int.TryParse(opts.GetValueOrDefault("--max-backups"), out int mb) && mb >= 1 ? mb : 1;
        int timeoutSeconds = int.TryParse(opts.GetValueOrDefault("--timeout"), out int ts) && ts >= 5 ? ts : 15;

        string updatesDir = Path.Combine(appDir, "updates");
        string backupsDir = Path.Combine(updatesDir, "backup");
        string verifiedMarker = Path.Combine(updatesDir, VerifiedMarkerFileName);
        Directory.CreateDirectory(backupsDir);

        // 1. MANDATORY BACKUP before touching a single active binary.
        string backupId = $"{SanitizeVersion(fromVersion)}_{DateTime.UtcNow:yyyyMMdd-HHmmss}";
        string backupDir = Path.Combine(backupsDir, backupId);
        Log($"Creating mandatory backup: {backupId}");

        BackupManifest manifest;
        try
        {
            manifest = CreateAndVerifyBackup(appDir, backupDir, backupId, fromVersion);
            Log($"Mandatory backup verified ({manifest.Files.Count} files).");
        }
        catch (Exception ex)
        {
            Log($"ERROR: Mandatory backup failed — aborting update safely: {ex.Message}");
            TryDeleteDirectory(backupDir);
            StartApp(appDir, exeName);
            return 10;
        }

        // 2. Mark pending verification so crash/timeout triggers automatic rollback.
        var state = LoadState(updatesDir);
        state.CurrentVersion = toVersion;
        state.PendingVerification = true;
        state.PendingBackupId = backupId;
        state.PendingFromVersion = fromVersion;
        state.LastUpdatedUtc = DateTimeOffset.UtcNow;
        SaveState(updatesDir, state);
        TryDeleteFile(verifiedMarker);

        // 3. Apply staged files (preserving logs/, updates/, appsettings.json).
        try
        {
            ApplyDirectory(stagingDir, appDir, preserveSettings: true);
            Log($"Applied staged release {toVersion} to {appDir}.");
        }
        catch (Exception ex)
        {
            Log($"ERROR: Apply failed — rolling back immediately to {backupId}: {ex.Message}");
            RestoreBackup(backupDir, appDir, restoreSettings: false);
            MarkRollbackState(updatesDir, fromVersion, toVersion);
            StartApp(appDir, exeName);
            return 11;
        }

        // 4. Launch new version and wait for startup.verified marker.
        var newProcess = StartApp(appDir, exeName);
        bool verified = WaitForStartupVerification(newProcess, verifiedMarker, TimeSpan.FromSeconds(timeoutSeconds));
        if (!verified)
        {
            Log($"ERROR: New version {toVersion} failed startup verification within {timeoutSeconds}s — auto-rolling back to {backupId}.");
            TryKillProcess(newProcess);
            WaitForProcessExit(newProcess?.Id ?? -1, TimeSpan.FromSeconds(10));
            RestoreBackup(backupDir, appDir, restoreSettings: false);
            MarkRollbackState(updatesDir, fromVersion, toVersion);
            StartApp(appDir, exeName);
            return 12;
        }

        Log($"Startup verification succeeded for {toVersion}.");
        state = LoadState(updatesDir);
        state.CurrentVersion = toVersion;
        state.PendingVerification = false;
        state.PendingBackupId = null;
        state.PendingFromVersion = null;
        SaveState(updatesDir, state);

        // 5. Enforce retention (default: keep only 1 previous version).
        PruneOldBackups(backupsDir, maxBackups, keepBackupId: backupId);
        TryDeleteDirectory(stagingDir);
        Log("Update completed cleanly.");
        return 0;
    }

    private static int RunRollback(Dictionary<string, string> opts, string appDir)
    {
        string backupId = GetRequired(opts, "--backup-id");
        string exeName = GetRequired(opts, "--exe");
        string currentVersion = opts.GetValueOrDefault("--current-version", "0.0.0");
        bool restoreSettings = opts.ContainsKey("--restore-settings");

        string updatesDir = Path.Combine(appDir, "updates");
        string backupDir = Path.Combine(updatesDir, "backup", backupId);
        if (!Directory.Exists(backupDir))
        {
            Log($"ERROR: Backup directory not found: {backupDir}");
            StartApp(appDir, exeName);
            return 20;
        }

        var manifest = LoadAndVerifyManifest(backupDir);
        Log($"Rolling back from {currentVersion} to {manifest.Version} (backup: {backupId}, restoreSettings: {restoreSettings})");

        RestoreBackup(backupDir, appDir, restoreSettings);
        MarkRollbackState(updatesDir, manifest.Version, currentVersion);
        StartApp(appDir, exeName);
        Log("Rollback completed cleanly.");
        return 0;
    }

    private static BackupManifest CreateAndVerifyBackup(string appDir, string backupDir, string backupId, string version)
    {
        string filesRoot = Path.Combine(backupDir, FilesDirectoryName);
        Directory.CreateDirectory(filesRoot);

        bool hasSettings = false;
        string settingsPath = Path.Combine(appDir, SettingsFileName);
        if (File.Exists(settingsPath))
        {
            File.Copy(settingsPath, Path.Combine(backupDir, SettingsSnapshotFileName), overwrite: true);
            hasSettings = true;
        }

        var entries = new List<BackupFileEntry>();
        foreach (string sourceFile in EnumerateAppFiles(appDir))
        {
            string rel = Path.GetRelativePath(appDir, sourceFile);
            string destFile = Path.Combine(filesRoot, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(destFile)!);
            File.Copy(sourceFile, destFile, overwrite: true);

            long size = new FileInfo(destFile).Length;
            string sha = ComputeSha256(destFile);
            string sourceSha = ComputeSha256(sourceFile);
            if (!string.Equals(sha, sourceSha, StringComparison.OrdinalIgnoreCase))
                throw new IOException($"Backup checksum mismatch while copying {rel}.");

            entries.Add(new BackupFileEntry(rel, size, sha));
        }

        if (entries.Count == 0)
            throw new IOException("No application files found to back up.");

        var manifest = new BackupManifest(backupId, version, DateTimeOffset.UtcNow, hasSettings, entries);
        File.WriteAllText(Path.Combine(backupDir, ManifestFileName), JsonSerializer.Serialize(manifest, JsonOptions));
        return manifest;
    }

    private static BackupManifest LoadAndVerifyManifest(string backupDir)
    {
        string manifestPath = Path.Combine(backupDir, ManifestFileName);
        var manifest = JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(manifestPath), JsonOptions)
            ?? throw new InvalidDataException("Backup manifest is empty.");

        string filesRoot = Path.Combine(backupDir, FilesDirectoryName);
        foreach (var entry in manifest.Files)
        {
            string path = Path.Combine(filesRoot, entry.RelativePath);
            if (!File.Exists(path))
                throw new FileNotFoundException($"Backup file missing: {entry.RelativePath}", path);
            if (new FileInfo(path).Length != entry.SizeBytes)
                throw new InvalidDataException($"Backup file size mismatch: {entry.RelativePath}");
            if (!string.Equals(ComputeSha256(path), entry.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Backup file hash mismatch: {entry.RelativePath}");
        }
        return manifest;
    }

    private static void ApplyDirectory(string sourceDir, string targetDir, bool preserveSettings)
    {
        foreach (string sourceFile in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(sourceDir, sourceFile);
            if (IsProtectedPath(rel))
                continue;

            string destFile = Path.Combine(targetDir, rel);
            if (preserveSettings &&
                string.Equals(rel, SettingsFileName, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(destFile))
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destFile)!);
            File.Copy(sourceFile, destFile, overwrite: true);
        }
    }

    private static void RestoreBackup(string backupDir, string appDir, bool restoreSettings)
    {
        string filesRoot = Path.Combine(backupDir, FilesDirectoryName);
        var manifest = LoadAndVerifyManifest(backupDir);

        // Remove stale files not present in the backup (excluding logs/, updates/, appsettings.json).
        var keepSet = new HashSet<string>(manifest.Files.Select(f => NormalizeRel(f.RelativePath)), StringComparer.OrdinalIgnoreCase);
        foreach (string existing in EnumerateAppFiles(appDir).ToList())
        {
            string rel = NormalizeRel(Path.GetRelativePath(appDir, existing));
            if (string.Equals(rel, SettingsFileName, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!keepSet.Contains(rel))
                TryDeleteFile(existing);
        }

        // Copy backed-up files back.
        foreach (var entry in manifest.Files)
        {
            string src = Path.Combine(filesRoot, entry.RelativePath);
            string dst = Path.Combine(appDir, entry.RelativePath);
            if (string.Equals(entry.RelativePath, SettingsFileName, StringComparison.OrdinalIgnoreCase) && !restoreSettings && File.Exists(dst))
                continue;

            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            File.Copy(src, dst, overwrite: true);
        }

        if (restoreSettings)
        {
            string settingsBak = Path.Combine(backupDir, SettingsSnapshotFileName);
            if (File.Exists(settingsBak))
                File.Copy(settingsBak, Path.Combine(appDir, SettingsFileName), overwrite: true);
        }
    }

    private static IEnumerable<string> EnumerateAppFiles(string appDir)
    {
        foreach (string file in Directory.EnumerateFiles(appDir, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(appDir, file);
            if (IsProtectedPath(rel))
                continue;
            yield return file;
        }
    }

    private static bool IsProtectedPath(string relativePath)
    {
        string firstSegment = relativePath.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], 2)[0];
        return ProtectedTopLevelNames.Any(p => string.Equals(p, firstSegment, StringComparison.OrdinalIgnoreCase));
    }

    private static void PruneOldBackups(string backupsDir, int maxBackups, string keepBackupId)
    {
        if (!Directory.Exists(backupsDir))
            return;

        var dirs = new DirectoryInfo(backupsDir)
            .GetDirectories()
            .OrderByDescending(d => d.CreationTimeUtc)
            .ToList();

        int kept = 0;
        foreach (var dir in dirs)
        {
            if (string.Equals(dir.Name, keepBackupId, StringComparison.OrdinalIgnoreCase))
            {
                kept++;
                continue;
            }

            if (kept < maxBackups)
            {
                kept++;
                continue;
            }

            Log($"Pruning old backup: {dir.Name}");
            TryDeleteDirectory(dir.FullName);
        }
    }

    private static bool WaitForStartupVerification(Process? process, string verifiedMarker, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            if (File.Exists(verifiedMarker))
                return true;

            if (process is not null)
            {
                try
                {
                    if (process.HasExited)
                    {
                        Log($"New process exited prematurely with code {process.ExitCode}.");
                        return false;
                    }
                }
                catch
                {
                    return false;
                }
            }

            Thread.Sleep(250);
        }

        return File.Exists(verifiedMarker);
    }

    private static Process? StartApp(string appDir, string exeName)
    {
        string exePath = Path.Combine(appDir, exeName);
        if (!File.Exists(exePath))
        {
            Log($"ERROR: Executable not found: {exePath}");
            return null;
        }

        Log($"Launching {exePath}");
        return Process.Start(new ProcessStartInfo
        {
            FileName = exePath,
            WorkingDirectory = appDir,
            UseShellExecute = true
        });
    }

    private static void WaitForProcessExit(int pid, TimeSpan timeout)
    {
        if (pid <= 0)
            return;

        try
        {
            using var proc = Process.GetProcessById(pid);
            if (!proc.HasExited)
            {
                Log($"Waiting for PID {pid} to exit...");
                proc.WaitForExit((int)timeout.TotalMilliseconds);
            }
        }
        catch (ArgumentException)
        {
            // Already exited.
        }
    }

    private static void MarkRollbackState(string updatesDir, string restoredVersion, string badVersion)
    {
        var state = LoadState(updatesDir);
        state.CurrentVersion = restoredVersion;
        state.PendingVerification = false;
        state.PendingBackupId = null;
        state.PendingFromVersion = null;
        state.LastRolledBackVersion = badVersion;
        if (!string.IsNullOrWhiteSpace(badVersion) &&
            !state.BlockedVersions.Any(v => string.Equals(v, badVersion, StringComparison.OrdinalIgnoreCase)))
        {
            state.BlockedVersions.Add(badVersion);
        }
        SaveState(updatesDir, state);
    }

    private static UpdateState LoadState(string updatesDir)
    {
        string path = Path.Combine(updatesDir, "state.json");
        if (!File.Exists(path))
            return new UpdateState();

        try
        {
            return JsonSerializer.Deserialize<UpdateState>(File.ReadAllText(path), JsonOptions) ?? new UpdateState();
        }
        catch
        {
            return new UpdateState();
        }
    }

    private static void SaveState(string updatesDir, UpdateState state)
    {
        Directory.CreateDirectory(updatesDir);
        string path = Path.Combine(updatesDir, "state.json");
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(state, JsonOptions));
        File.Move(tmp, path, overwrite: true);
    }

    private static Dictionary<string, string> ParseArgs(string[] args)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
                continue;

            if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                map[arg] = args[i + 1];
                i++;
            }
            else
            {
                map[arg] = "true";
            }
        }
        return map;
    }

    private static string GetRequired(Dictionary<string, string> opts, string key) =>
        opts.TryGetValue(key, out string? value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new ArgumentException($"Missing required argument: {key}");

    private static string SanitizeVersion(string version)
    {
        var sb = new StringBuilder(version.Length);
        foreach (char c in version)
            sb.Append(char.IsLetterOrDigit(c) || c is '.' or '-' ? c : '_');
        return sb.Length > 0 ? sb.ToString() : "unknown";
    }

    private static string NormalizeRel(string rel) => rel.Replace('/', Path.DirectorySeparatorChar);

    private static string ComputeSha256(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static void TryKillProcess(Process? process)
    {
        try { if (process is not null && !process.HasExited) process.Kill(entireProcessTree: true); }
        catch { /* ignore */ }
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* ignore */ }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch { /* ignore */ }
    }

    private static void Log(string message)
    {
        string line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} {message}";
        try
        {
            if (_logFile is not null)
                File.AppendAllText(_logFile, line + Environment.NewLine, Encoding.UTF8);
        }
        catch
        {
            // Ignore logging failures in helper.
        }
    }

    private sealed record BackupFileEntry(string RelativePath, long SizeBytes, string Sha256);

    private sealed record BackupManifest(
        string BackupId,
        string Version,
        DateTimeOffset CreatedUtc,
        bool IncludesSettingsSnapshot,
        List<BackupFileEntry> Files);

    private sealed class UpdateState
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
}
