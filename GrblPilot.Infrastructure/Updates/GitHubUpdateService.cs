/*
 * GitHubUpdateService.cs - part of GrblPilot Infrastructure library
 *
 * Queries GitHub Releases API, downloads self-contained zip packages, verifies SHA-256,
 * stages extracted files, and launches the portable updater helper (apply/rollback).
 */

using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using GrblPilot.Core.Updates;

namespace GrblPilot.Infrastructure.Updates;

/// <summary>Reports the running entry assembly's semantic version.</summary>
public sealed class AssemblyUpdateVersionProvider : IUpdateVersionProvider
{
    public string CurrentVersion { get; }

    public AssemblyUpdateVersionProvider()
    {
        var asm = Assembly.GetEntryAssembly() ?? typeof(AssemblyUpdateVersionProvider).Assembly;
        var infoVer = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(infoVer))
        {
            int plus = infoVer.IndexOf('+');
            CurrentVersion = plus >= 0 ? infoVer[..plus] : infoVer;
        }
        else
        {
            var v = asm.GetName().Version;
            CurrentVersion = v is null ? "0.1.0" : $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        }
    }
}

/// <summary>GitHub Releases backed implementation of <see cref="IUpdateService"/>.</summary>
public sealed class GitHubUpdateService : IUpdateService, IDisposable
{
    public const string HelperExecutableName = "GrblPilot.Updater.exe";

    private readonly UpdaterOptions _options;
    private readonly IUpdateBackupStore _backupStore;
    private readonly IUpdateGuard _guard;
    private readonly IUpdateVersionProvider _versionProvider;
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly string _appRoot;

    public GitHubUpdateService(
        UpdaterOptions options,
        IUpdateBackupStore backupStore,
        IUpdateGuard guard,
        IUpdateVersionProvider versionProvider,
        HttpClient? httpClient = null,
        string? appRoot = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _backupStore = backupStore ?? throw new ArgumentNullException(nameof(backupStore));
        _guard = guard ?? throw new ArgumentNullException(nameof(guard));
        _versionProvider = versionProvider ?? throw new ArgumentNullException(nameof(versionProvider));
        _appRoot = string.IsNullOrWhiteSpace(appRoot) ? AppContext.BaseDirectory : Path.GetFullPath(appRoot);

        if (httpClient is not null)
        {
            _http = httpClient;
            _ownsHttp = false;
        }
        else
        {
            _http = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(Math.Clamp(_options.RequestTimeoutSeconds, 3, 60))
            };
            _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("GrblPilot", CurrentVersion));
            _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            _ownsHttp = true;
        }
    }

    public IUpdateBackupStore BackupStore => _backupStore;
    public string CurrentVersion => _versionProvider.CurrentVersion;

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(bool includeBlocked = false, CancellationToken ct = default)
    {
        if (!_options.Enabled)
            return new UpdateCheckResult(UpdateCheckStatus.UpToDate, CurrentVersion, null, "업데이터가 비활성화되어 있습니다.");

        string url = $"https://api.github.com/repos/{_options.GitHubOwner}/{_options.GitHubRepo}/releases/latest";
        try
        {
            using var response = await _http.GetAsync(url, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return new UpdateCheckResult(UpdateCheckStatus.Failed, CurrentVersion, null, $"GitHub 응답 오류: HTTP {(int)response.StatusCode}");

            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            var root = doc.RootElement;

            string tagName = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? "" : "";
            string body = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() ?? "" : "";
            DateTimeOffset? publishedAt = root.TryGetProperty("published_at", out var pubEl) &&
                                          DateTimeOffset.TryParse(pubEl.GetString(), out var parsedDate)
                ? parsedDate
                : null;

            string? zipUrl = null;
            string? zipName = null;
            string? shaUrl = null;

            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "" : "";
                    string dl = asset.TryGetProperty("browser_download_url", out var dEl) ? dEl.GetString() ?? "" : "";
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dl))
                        continue;

                    if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                        name.Contains("win-x64", StringComparison.OrdinalIgnoreCase))
                    {
                        zipName = name;
                        zipUrl = dl;
                    }
                    else if (name.EndsWith(".zip.sha256", StringComparison.OrdinalIgnoreCase) &&
                             name.Contains("win-x64", StringComparison.OrdinalIgnoreCase))
                    {
                        shaUrl = dl;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(zipUrl) || string.IsNullOrWhiteSpace(zipName))
                return new UpdateCheckResult(UpdateCheckStatus.Failed, CurrentVersion, null, "릴리즈에 win-x64 self-contained zip 파일이 없습니다.");

            string normalizedVersion = SemanticVersion.TryParse(tagName, out var remoteSemVer)
                ? remoteSemVer.ToString()
                : tagName.TrimStart('v', 'V');

            var info = new UpdateInfo(tagName, normalizedVersion, body, zipName, zipUrl, shaUrl, publishedAt);

            var state = _backupStore.LoadState();
            state.LastCheckedUtc = DateTimeOffset.UtcNow;
            state.CurrentVersion = CurrentVersion;
            _backupStore.SaveState(state);

            bool hasCurrent = SemanticVersion.TryParse(CurrentVersion, out var localSemVer);
            bool isNewer = hasCurrent && SemanticVersion.TryParse(normalizedVersion, out var rVer)
                ? rVer > localSemVer
                : !string.Equals(normalizedVersion, CurrentVersion, StringComparison.OrdinalIgnoreCase);

            if (!isNewer)
                return new UpdateCheckResult(UpdateCheckStatus.UpToDate, CurrentVersion, info);

            bool isBlocked = state.BlockedVersions.Any(v =>
                string.Equals(v, normalizedVersion, StringComparison.OrdinalIgnoreCase));
            if (isBlocked && !includeBlocked)
                return new UpdateCheckResult(UpdateCheckStatus.BlockedVersion, CurrentVersion, info);

            return new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, CurrentVersion, info);
        }
        catch (OperationCanceledException)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, CurrentVersion, null, "업데이트 확인 시간이 초과되었거나 취소되었습니다.");
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, CurrentVersion, null, $"업데이트 확인 실패: {ex.Message}");
        }
    }

    public async Task<string> DownloadAndStageAsync(UpdateInfo release, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(release);

        Directory.CreateDirectory(_backupStore.DownloadsDirectory);
        string zipPath = Path.Combine(_backupStore.DownloadsDirectory, release.AssetName);

        // 1. Fetch expected SHA-256 if provided.
        string? expectedSha = release.ExpectedSha256;
        if (string.IsNullOrWhiteSpace(expectedSha) && !string.IsNullOrWhiteSpace(release.Sha256Url))
        {
            string shaText = await _http.GetStringAsync(release.Sha256Url, ct).ConfigureAwait(false);
            expectedSha = ParseSha256Text(shaText);
            if (string.IsNullOrWhiteSpace(expectedSha))
                throw new InvalidDataException("SHA-256 체크섬 파일 형식이 올바르지 않습니다.");
        }

        // 2. Download zip with progress.
        using (var response = await _http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            long? totalLength = response.Content.Headers.ContentLength;

            await using var contentStream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var fileStream = File.Create(zipPath);

            byte[] buffer = new byte[81920];
            long totalRead = 0;
            int read;
            while ((read = await contentStream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                totalRead += read;
                if (totalLength is > 0)
                    progress?.Report((double)totalRead / totalLength.Value);
            }
        }

        // 3. Verify SHA-256 (delete immediately on mismatch).
        if (!string.IsNullOrWhiteSpace(expectedSha))
        {
            string actualSha = await ComputeSha256Async(zipPath, ct).ConfigureAwait(false);
            if (!string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase))
            {
                TryDeleteFile(zipPath);
                throw new InvalidDataException($"다운로드 파일 무결성 검증 실패 (기대: {expectedSha[..8]}…, 실제: {actualSha[..8]}…).");
            }
        }

        // 4. Extract cleanly into updates/staging/
        string stagingDir = _backupStore.StagingDirectory;
        if (Directory.Exists(stagingDir))
            Directory.Delete(stagingDir, recursive: true);
        Directory.CreateDirectory(stagingDir);

        ZipFile.ExtractToDirectory(zipPath, stagingDir, overwriteFiles: true);
        progress?.Report(1.0);
        return stagingDir;
    }

    public bool LaunchApply(UpdateInfo release, string stagingDirectory, out string? error)
    {
        error = null;
        var guardResult = _guard.EvaluateSafety();
        if (!guardResult.CanProceed)
        {
            error = guardResult.Reason;
            return false;
        }

        if (string.IsNullOrWhiteSpace(stagingDirectory) || !Directory.Exists(stagingDirectory))
        {
            error = "스테이징 폴더가 존재하지 않습니다.";
            return false;
        }

        string helperPath = ResolveHelperExecutablePath();
        if (!File.Exists(helperPath))
        {
            error = $"업데이터 헬퍼 실행 파일을 찾을 수 없습니다: {helperPath}";
            return false;
        }

        string executableName = Path.GetFileName(Environment.ProcessPath ?? "GrblPilot.App.exe");
        int pid = Environment.ProcessId;

        var psi = new ProcessStartInfo
        {
            FileName = helperPath,
            WorkingDirectory = Path.GetDirectoryName(helperPath) ?? _appRoot,
            UseShellExecute = false,
            CreateNoWindow = false
        };
        psi.ArgumentList.Add("--apply");
        psi.ArgumentList.Add("--pid"); psi.ArgumentList.Add(pid.ToString());
        psi.ArgumentList.Add("--app-dir"); psi.ArgumentList.Add(_appRoot);
        psi.ArgumentList.Add("--staging-dir"); psi.ArgumentList.Add(stagingDirectory);
        psi.ArgumentList.Add("--exe"); psi.ArgumentList.Add(executableName);
        psi.ArgumentList.Add("--from-version"); psi.ArgumentList.Add(CurrentVersion);
        psi.ArgumentList.Add("--to-version"); psi.ArgumentList.Add(release.Version);
        psi.ArgumentList.Add("--max-backups"); psi.ArgumentList.Add(Math.Max(1, _options.MaxBackups).ToString());
        psi.ArgumentList.Add("--timeout"); psi.ArgumentList.Add(Math.Clamp(_options.StartupTimeoutSeconds, 5, 120).ToString());

        Process.Start(psi);
        return true;
    }

    public bool LaunchRollback(string backupId, bool restoreSettings, out string? error)
    {
        error = null;
        var guardResult = _guard.EvaluateSafety();
        if (!guardResult.CanProceed)
        {
            error = guardResult.Reason;
            return false;
        }

        if (!_backupStore.VerifyBackup(backupId, out string? verifyError))
        {
            error = verifyError ?? "백업 무결성 검증에 실패했습니다.";
            return false;
        }

        string helperPath = ResolveHelperExecutablePath();
        if (!File.Exists(helperPath))
        {
            error = $"업데이터 헬퍼 실행 파일을 찾을 수 없습니다: {helperPath}";
            return false;
        }

        string executableName = Path.GetFileName(Environment.ProcessPath ?? "GrblPilot.App.exe");
        int pid = Environment.ProcessId;

        var psi = new ProcessStartInfo
        {
            FileName = helperPath,
            WorkingDirectory = Path.GetDirectoryName(helperPath) ?? _appRoot,
            UseShellExecute = false,
            CreateNoWindow = false
        };
        psi.ArgumentList.Add("--rollback");
        psi.ArgumentList.Add("--pid"); psi.ArgumentList.Add(pid.ToString());
        psi.ArgumentList.Add("--app-dir"); psi.ArgumentList.Add(_appRoot);
        psi.ArgumentList.Add("--backup-id"); psi.ArgumentList.Add(backupId);
        psi.ArgumentList.Add("--exe"); psi.ArgumentList.Add(executableName);
        psi.ArgumentList.Add("--current-version"); psi.ArgumentList.Add(CurrentVersion);
        if (restoreSettings)
            psi.ArgumentList.Add("--restore-settings");

        Process.Start(psi);
        return true;
    }

    private string ResolveHelperExecutablePath()
    {
        // Copy helper out of the app directory into updates/helper/ before launching,
        // so the updater itself can be updated cleanly without file-locking conflicts.
        string sourceHelper = Path.Combine(_appRoot, HelperExecutableName);
        if (!File.Exists(sourceHelper))
            return sourceHelper;

        string shadowDir = Path.Combine(_backupStore.UpdatesDirectory, "helper");
        Directory.CreateDirectory(shadowDir);
        string shadowHelper = Path.Combine(shadowDir, HelperExecutableName);
        File.Copy(sourceHelper, shadowHelper, overwrite: true);
        return shadowHelper;
    }

    public static string? ParseSha256Text(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        string token = raw.Trim().Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)[0];
        if (token.Length != 64 || !token.All(Uri.IsHexDigit))
            return null;

        return token.ToLowerInvariant();
    }

    private static async Task<string> ComputeSha256Async(string filePath, CancellationToken ct)
    {
        await using var stream = File.OpenRead(filePath);
        byte[] hash = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* ignore cleanup error */ }
    }

    public void Dispose()
    {
        if (_ownsHttp)
            _http.Dispose();
    }
}
