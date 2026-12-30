/*
 * GitHubFirmwareUpdateService.cs - part of GrblPilot Infrastructure library
 *
 * Orchestrates GitHub release checks, SHA-256 package verification, mandatory PC NVS backups,
 * chunked Base64+CRC32 OTA streaming, TRIAL_BOOT verification gate, confirm, and rollback.
 */

using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using GrblPilot.Core.Updates;

namespace GrblPilot.Infrastructure.Updates;

/// <summary>Fail-safe firmware OTA update service backed by GitHub Releases and <see cref="IFirmwareOtaTransport"/>.</summary>
public sealed class GitHubFirmwareUpdateService : IFirmwareUpdateService, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly FirmwareUpdaterOptions _options;
    private readonly IFirmwareNvsBackupStore _backupStore;
    private readonly IFirmwareOtaTransport _transport;
    private readonly FirmwareUpdateGuard _guard;
    private readonly IUpdateVersionProvider _appVersionProvider;
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    public GitHubFirmwareUpdateService(
        FirmwareUpdaterOptions options,
        IFirmwareNvsBackupStore backupStore,
        IFirmwareOtaTransport transport,
        FirmwareUpdateGuard guard,
        IUpdateVersionProvider appVersionProvider,
        HttpClient? httpClient = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _backupStore = backupStore ?? throw new ArgumentNullException(nameof(backupStore));
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _guard = guard ?? throw new ArgumentNullException(nameof(guard));
        _appVersionProvider = appVersionProvider ?? throw new ArgumentNullException(nameof(appVersionProvider));

        if (httpClient is not null)
        {
            _http = httpClient;
            _ownsHttp = false;
        }
        else
        {
            _http = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(Math.Clamp(_options.RequestTimeoutSeconds, 5, 60))
            };
            _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("GrblPilot", _appVersionProvider.CurrentVersion));
            _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            _ownsHttp = true;
        }
    }

    public async Task<FirmwareCheckResult> CheckForUpdatesAsync(bool includeBlocked = false, CancellationToken ct = default)
    {
        if (!_options.Enabled)
            return new FirmwareCheckResult(FirmwareCheckStatus.UpToDate, null, ErrorMessage: "펌웨어 업데이터가 비활성화되어 있습니다.");

        FirmwareBoardIdentity? identity = null;
        FirmwareCompatibilityResult? compat = null;
        if (_transport.IsConnected)
        {
            try
            {
                identity = await QueryIdentityAsync(ct).ConfigureAwait(false);
                if (identity is not null)
                    compat = FirmwareCompatibilityEvaluator.EvaluateController(identity, _options);
            }
            catch
            {
                // Still allow remote manifest check if device did not answer $I+ extended line yet.
            }
        }

        if (!string.IsNullOrWhiteSpace(_options.LocalSourceDirectory))
            return await CheckFromLocalDirectoryAsync(_options.LocalSourceDirectory!, identity, compat, includeBlocked, ct).ConfigureAwait(false);

        string url = $"https://api.github.com/repos/{_options.GitHubOwner}/{_options.GitHubRepo}/releases/latest";
        try
        {
            using var response = await _http.GetAsync(url, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return new FirmwareCheckResult(FirmwareCheckStatus.Failed, identity?.FirmwareVersion, Compatibility: compat, ErrorMessage: $"GitHub 응답 오류: HTTP {(int)response.StatusCode}");

            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            var root = doc.RootElement;

            string? manifestUrl = null;
            string? manifestShaUrl = null;
            string? appBinUrl = null;
            string? factoryBinUrl = null;

            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "" : "";
                    string dl = asset.TryGetProperty("browser_download_url", out var dEl) ? dEl.GetString() ?? "" : "";
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dl))
                        continue;

                    if (string.Equals(name, "manifest.json", StringComparison.OrdinalIgnoreCase))
                        manifestUrl = dl;
                    else if (string.Equals(name, "manifest.json.sha256", StringComparison.OrdinalIgnoreCase))
                        manifestShaUrl = dl;
                    else if (string.Equals(name, "firmware-app.bin", StringComparison.OrdinalIgnoreCase))
                        appBinUrl = dl;
                    else if (string.Equals(name, "firmware-factory.bin", StringComparison.OrdinalIgnoreCase))
                        factoryBinUrl = dl;
                }
            }

            if (string.IsNullOrWhiteSpace(manifestUrl) || string.IsNullOrWhiteSpace(appBinUrl))
                return new FirmwareCheckResult(FirmwareCheckStatus.Failed, identity?.FirmwareVersion, Compatibility: compat, ErrorMessage: "릴리즈에 manifest.json 또는 firmware-app.bin이 없습니다.");

            string manifestJson = await _http.GetStringAsync(manifestUrl, ct).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(manifestShaUrl))
            {
                string shaText = await _http.GetStringAsync(manifestShaUrl, ct).ConfigureAwait(false);
                string? expectedManifestSha = GitHubUpdateService.ParseSha256Text(shaText);
                if (!string.IsNullOrWhiteSpace(expectedManifestSha))
                {
                    string actualManifestSha = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(manifestJson))).ToLowerInvariant();
                    if (!string.Equals(actualManifestSha, expectedManifestSha, StringComparison.OrdinalIgnoreCase))
                        return new FirmwareCheckResult(FirmwareCheckStatus.Failed, identity?.FirmwareVersion, Compatibility: compat, ErrorMessage: "manifest.json SHA-256 검증에 실패했습니다.");
                }
            }

            var parsed = JsonSerializer.Deserialize<FirmwareReleaseManifest>(manifestJson, JsonOptions);
            if (parsed is null)
                return new FirmwareCheckResult(FirmwareCheckStatus.Failed, identity?.FirmwareVersion, Compatibility: compat, ErrorMessage: "manifest.json 파싱에 실패했습니다.");

            var manifest = parsed with
            {
                AppBinDownloadUrl = appBinUrl,
                FactoryBinDownloadUrl = factoryBinUrl,
                ManifestDownloadUrl = manifestUrl,
                ManifestSha256DownloadUrl = manifestShaUrl
            };

            var state = _backupStore.LoadState();
            state.LastCheckedUtc = DateTimeOffset.UtcNow;
            _backupStore.SaveState(state);

            var status = FirmwareCompatibilityEvaluator.EvaluateRelease(
                identity,
                manifest,
                _appVersionProvider.CurrentVersion,
                state.BlockedVersions,
                _options,
                includeBlocked);

            return new FirmwareCheckResult(status, identity?.FirmwareVersion, manifest, compat);
        }
        catch (OperationCanceledException)
        {
            return new FirmwareCheckResult(FirmwareCheckStatus.Failed, identity?.FirmwareVersion, Compatibility: compat, ErrorMessage: "펌웨어 업데이트 확인 시간이 초과되었거나 취소되었습니다.");
        }
        catch (Exception ex)
        {
            return new FirmwareCheckResult(FirmwareCheckStatus.Failed, identity?.FirmwareVersion, Compatibility: compat, ErrorMessage: $"펌웨어 확인 실패: {ex.Message}");
        }
    }

    public async Task<FirmwareStagedPackage> DownloadAndVerifyAsync(
        FirmwareReleaseManifest manifest,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (string.IsNullOrWhiteSpace(manifest.AppBinDownloadUrl))
            throw new InvalidOperationException("firmware-app.bin 다운로드 URL이 없습니다.");

        if (manifest.AppBin.SizeBytes <= 0 || manifest.AppBin.SizeBytes > FirmwareBoardIdentity.DefaultSlotSizeBytes)
            throw new InvalidDataException($"firmware-app.bin 크기가 슬롯 한도를 벗어났습니다 ({manifest.AppBin.SizeBytes} bytes).");

        Directory.CreateDirectory(_backupStore.DownloadsDirectory);

        string appBinPath = Path.Combine(_backupStore.DownloadsDirectory, manifest.AppBin.Name);
        await DownloadFileWithProgressAsync(manifest.AppBinDownloadUrl, appBinPath, progress, ct).ConfigureAwait(false);

        long actualSize = new FileInfo(appBinPath).Length;
        string actualSha = UpdateBackupStore.ComputeSha256(appBinPath);
        if (actualSize != manifest.AppBin.SizeBytes ||
            !string.Equals(actualSha, manifest.AppBin.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            TryDelete(appBinPath);
            throw new InvalidDataException($"firmware-app.bin 무결성 검증 실패 (크기: {actualSize}/{manifest.AppBin.SizeBytes}, 해시: {actualSha[..8]}…/{manifest.AppBin.Sha256[..Math.Min(8, manifest.AppBin.Sha256.Length)]}…).");
        }

        string? factoryBinPath = null;
        if (manifest.FactoryBin is not null && !string.IsNullOrWhiteSpace(manifest.FactoryBinDownloadUrl))
        {
            factoryBinPath = Path.Combine(_backupStore.DownloadsDirectory, manifest.FactoryBin.Name);
            await DownloadFileWithProgressAsync(manifest.FactoryBinDownloadUrl, factoryBinPath, null, ct).ConfigureAwait(false);
            string factorySha = UpdateBackupStore.ComputeSha256(factoryBinPath);
            if (!string.Equals(factorySha, manifest.FactoryBin.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(factoryBinPath);
                factoryBinPath = null;
            }
        }

        string manifestPath = Path.Combine(_backupStore.DownloadsDirectory, "manifest.json");
        await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }), ct)
            .ConfigureAwait(false);

        progress?.Report(1.0);
        return new FirmwareStagedPackage(
            manifest,
            appBinPath,
            factoryBinPath,
            manifestPath,
            actualSha,
            actualSize,
            DateTimeOffset.UtcNow);
    }

    public async Task<FirmwareBoardIdentity?> QueryIdentityAsync(CancellationToken ct = default)
    {
        var lines = await _transport.QueryIdentityLinesAsync(ct).ConfigureAwait(false);
        return FirmwareBoardIdentity.TryParse(lines, out var identity) ? identity : null;
    }

    public Task<FirmwareOtaStatus> QueryOtaStatusAsync(CancellationToken ct = default) =>
        _transport.QueryOtaStatusAsync(ct);

    public async Task<FirmwareNvsSnapshot> BackupNvsToLocalAsync(string targetVersion, CancellationToken ct = default)
    {
        if (!_transport.IsConnected)
            throw new InvalidOperationException("컨트롤러가 연결되어 있지 않습니다.");

        var identityLines = await _transport.QueryIdentityLinesAsync(ct).ConfigureAwait(false);
        string fromVersion = FirmwareBoardIdentity.TryParse(identityLines, out var id) && id is not null
            ? id.FirmwareVersion
            : "unknown";

        var settingsLines = await _transport.QuerySettingsAsync(ct).ConfigureAwait(false);
        var offsetsLines = await _transport.QueryOffsetsAsync(ct).ConfigureAwait(false);
        var startupLines = await _transport.QueryStartupAsync(ct).ConfigureAwait(false);

        var snapshot = await _backupStore.SaveSnapshotAsync(
            fromVersion,
            targetVersion,
            string.Join(Environment.NewLine, settingsLines),
            string.Join(Environment.NewLine, offsetsLines),
            string.Join(Environment.NewLine, startupLines),
            string.Join(Environment.NewLine, identityLines),
            _options.MaxSettingsBackups,
            ct).ConfigureAwait(false);

        if (!snapshot.IsVerified)
            throw new InvalidDataException("PC NVS 백업 매니페스트 무결성 검증에 실패했습니다.");

        return snapshot;
    }

    public FirmwarePreFlightResult EvaluatePreFlight(
        FirmwareBoardIdentity? identity,
        FirmwareOtaStatus? otaStatus,
        string? controllerStateName,
        FirmwareStagedPackage? package,
        FirmwareNvsSnapshot? backup,
        bool isConnected) =>
        _guard.Evaluate(isConnected, controllerStateName, identity, otaStatus, package, backup);

    public async Task<FirmwareFlashResult> FlashWithFailSafeAsync(
        FirmwareStagedPackage package,
        FirmwareNvsSnapshot preFlashBackup,
        IProgress<FirmwareTransferProgress>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(preFlashBackup);

        Report(progress, FirmwareTransferPhase.PreFlightCheck, 0, "사전 안전 가드 및 무결성 검증 중…");

        if (!_backupStore.VerifySnapshot(preFlashBackup, out string? bkpError))
            return Fail(FirmwareTransferPhase.PreFlightCheck, $"PC NVS 백업 검증 실패: {bkpError}", preFlashBackup.DirectoryPath);

        if (!File.Exists(package.AppBinPath))
            return Fail(FirmwareTransferPhase.PreFlightCheck, "스테이징된 firmware-app.bin 파일을 찾을 수 없습니다.", preFlashBackup.DirectoryPath);

        byte[] imageBytes = await File.ReadAllBytesAsync(package.AppBinPath, ct).ConfigureAwait(false);
        string imageSha = Convert.ToHexString(SHA256.HashData(imageBytes)).ToLowerInvariant();
        if (imageBytes.LongLength != package.Manifest.AppBin.SizeBytes ||
            !string.Equals(imageSha, package.Manifest.AppBin.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            return Fail(FirmwareTransferPhase.PreFlightCheck, "firmware-app.bin SHA-256 재검증에 실패했습니다.", preFlashBackup.DirectoryPath);
        }

        FirmwareBoardIdentity? beforeIdentity = await QueryIdentityAsync(ct).ConfigureAwait(false);
        FirmwareOtaStatus beforeStatus = await QueryOtaStatusAsync(ct).ConfigureAwait(false);
        string statusLine = await _transport.QueryStatusReportAsync(ct).ConfigureAwait(false);
        string? machineStateName = ExtractMachineState(statusLine);

        var gate = EvaluatePreFlight(beforeIdentity, beforeStatus, machineStateName, package, preFlashBackup, _transport.IsConnected);
        if (!gate.CanProceed)
            return Fail(FirmwareTransferPhase.PreFlightCheck, $"사전 점검 실패 — {gate.BlockingReason}", preFlashBackup.DirectoryPath);

        // 1. $OTA:BEGIN
        Report(progress, FirmwareTransferPhase.EnteringOta, 5, "OTA 세션 시작 ($OTA:BEGIN)…");
        string beginCmd = $"$OTA:BEGIN {imageBytes.Length} {imageSha} {package.Manifest.Version}";
        var (beginResp, beginInfo) = await _transport.SendOtaCommandAsync(beginCmd, _options.ChunkAckTimeoutMs, ct).ConfigureAwait(false);
        if (!beginResp.StartsWith("ok OTA", StringComparison.OrdinalIgnoreCase))
            return Fail(FirmwareTransferPhase.EnteringOta, $"$OTA:BEGIN 거부됨: {beginResp} {string.Join(" ", beginInfo)}", preFlashBackup.DirectoryPath);

        int maxChunk = Math.Clamp(_options.ChunkSizeBytes, 32, 1024);
        string[] beginParts = beginResp.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (beginParts.Length >= 3 && int.TryParse(beginParts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int negotiatedChunk) && negotiatedChunk >= 32)
            maxChunk = Math.Min(maxChunk, negotiatedChunk);

        // 2. $OTA:DATA chunks with CRC32 + Base64 + retries
        int totalChunks = (imageBytes.Length + maxChunk - 1) / maxChunk;
        for (int seq = 0; seq < totalChunks; seq++)
        {
            int offset = seq * maxChunk;
            int length = Math.Min(maxChunk, imageBytes.Length - offset);
            var slice = imageBytes.AsSpan(offset, length);
            string crcHex = Crc32.ComputeHex(slice);
            string b64 = Convert.ToBase64String(slice);
            string dataCmd = $"$OTA:DATA {seq} {crcHex} {b64}";

            bool chunkAcked = false;
            string lastError = string.Empty;
            for (int attempt = 1; attempt <= Math.Max(1, _options.MaxChunkRetries); attempt++)
            {
                try
                {
                    var (dataResp, dataInfo) = await _transport.SendOtaCommandAsync(dataCmd, _options.ChunkAckTimeoutMs, ct).ConfigureAwait(false);
                    if (string.Equals(dataResp, $"ok {seq}", StringComparison.OrdinalIgnoreCase))
                    {
                        chunkAcked = true;
                        break;
                    }
                    lastError = $"{dataResp} {string.Join(" ", dataInfo)}".Trim();
                }
                catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
                {
                    ct.ThrowIfCancellationRequested();
                    lastError = "ACK 타임아웃";
                }
            }

            if (!chunkAcked)
            {
                try { await _transport.SendOtaCommandAsync("$OTA:ABORT", 2000, ct).ConfigureAwait(false); } catch { }
                return Fail(FirmwareTransferPhase.Transferring, $"청크 {seq}/{totalChunks} 전송 실패 ({lastError}).", preFlashBackup.DirectoryPath);
            }

            double pct = 10.0 + (seq + 1.0) / totalChunks * 60.0;
            Report(progress, FirmwareTransferPhase.Transferring, pct, $"청크 전송 중 ({seq + 1}/{totalChunks})", seq + 1, totalChunks);
        }

        // 3. $OTA:END
        Report(progress, FirmwareTransferPhase.VerifyingStaging, 72, "Staging 슬롯 SHA-256 검증 중 ($OTA:END)…");
        var (endResp, endInfo) = await _transport.SendOtaCommandAsync("$OTA:END", 10000, ct).ConfigureAwait(false);
        if (!endResp.StartsWith("ok VERIFIED", StringComparison.OrdinalIgnoreCase))
        {
            try { await _transport.SendOtaCommandAsync("$OTA:ABORT", 2000, ct).ConfigureAwait(false); } catch { }
            return Fail(FirmwareTransferPhase.VerifyingStaging, $"Staging 해시 검증 실패: {endResp} {string.Join(" ", endInfo)}", preFlashBackup.DirectoryPath);
        }

        // 4. $OTA:APPLY
        Report(progress, FirmwareTransferPhase.Applying, 78, "부트로더 백업/적용 및 재부팅 요청 ($OTA:APPLY)…");
        var (applyResp, applyInfo) = await _transport.SendOtaCommandAsync("$OTA:APPLY", 5000, ct).ConfigureAwait(false);
        if (!applyResp.StartsWith("ok REBOOTING", StringComparison.OrdinalIgnoreCase))
            return Fail(FirmwareTransferPhase.Applying, $"$OTA:APPLY 거부됨: {applyResp} {string.Join(" ", applyInfo)}", preFlashBackup.DirectoryPath);

        // 5. Wait for reconnect
        Report(progress, FirmwareTransferPhase.Reconnecting, 84, $"컨트롤러 재부팅 및 재연결 대기 (최대 {_options.ReconnectTimeoutSeconds}초)…");
        bool reconnected = await _transport.WaitForReconnectAsync(TimeSpan.FromSeconds(_options.ReconnectTimeoutSeconds), ct).ConfigureAwait(false);
        if (!reconnected)
        {
            _backupStore.MarkVersionBlocked(package.Manifest.Version, FirmwareRollbackReason.BootLimit);
            _backupStore.RecordHistory(new FirmwareUpdateHistoryEntry(
                DateTimeOffset.UtcNow, beforeIdentity?.FirmwareVersion, package.Manifest.Version, "AutoRollbackExpected",
                "재연결 타임아웃 — 부트로더 워치독 자동 롤백 예상"));
            return new FirmwareFlashResult(
                Succeeded: false,
                RolledBack: false,
                FirmwareTransferPhase.Failed,
                beforeIdentity?.FirmwareVersion,
                FirmwareNvsDiff.Empty,
                preFlashBackup.DirectoryPath,
                "재부팅 후 재연결 시간이 초과되었습니다. 부트로더 워치독(3회 실패)에 의해 자동 롤백됩니다.",
                FirmwareRollbackReason.BootLimit);
        }

        // 6. Post-boot stabilize delay
        if (_options.PostBootStabilizeMs > 0)
        {
            Report(progress, FirmwareTransferPhase.VerifyingTrialBoot, 88, $"안정화 대기 ({_options.PostBootStabilizeMs} ms)…");
            await Task.Delay(_options.PostBootStabilizeMs, ct).ConfigureAwait(false);
        }

        // 7. TRIAL_BOOT verification gate
        Report(progress, FirmwareTransferPhase.VerifyingTrialBoot, 92, "시험 부팅(TRIAL_BOOT) 검증 게이트 수행 중…");
        string? trialFailReason = null;
        FirmwareBoardIdentity? afterIdentity = null;
        IReadOnlyList<string> afterSettings = [];
        IReadOnlyList<string> afterOffsets = [];
        IReadOnlyList<string> afterStartup = [];

        try
        {
            afterIdentity = await QueryIdentityAsync(ct).ConfigureAwait(false);
            string afterStatusLine = await _transport.QueryStatusReportAsync(ct).ConfigureAwait(false);
            string? afterState = ExtractMachineState(afterStatusLine);
            afterSettings = await _transport.QuerySettingsAsync(ct).ConfigureAwait(false);
            afterOffsets = await _transport.QueryOffsetsAsync(ct).ConfigureAwait(false);
            afterStartup = await _transport.QueryStartupAsync(ct).ConfigureAwait(false);

            if (afterIdentity is null)
                trialFailReason = "재연결 후 $I+ 보드 식별 정보를 읽지 못했습니다.";
            else if (!string.Equals(afterIdentity.BoardId, package.Manifest.BoardId, StringComparison.Ordinal) ||
                     !string.Equals(afterIdentity.Mcu, package.Manifest.Mcu, StringComparison.OrdinalIgnoreCase) ||
                     !string.Equals(afterIdentity.FirmwareVersion, package.Manifest.Version, StringComparison.OrdinalIgnoreCase))
                trialFailReason = $"부팅된 펌웨어 버전/보드 불일치 (기대: v{package.Manifest.Version}, 실제: v{afterIdentity.FirmwareVersion}).";
            else if (!string.Equals(afterState, "Idle", StringComparison.OrdinalIgnoreCase))
                trialFailReason = $"재부팅 후 기계 상태가 Idle이 아닙니다 ({afterState ?? "Unknown"}).";
            else if (afterSettings.Count == 0)
                trialFailReason = "$$ 설정 조회 결과가 비어 있습니다.";
        }
        catch (Exception ex)
        {
            trialFailReason = $"시험 부팅 검증 중 통신 오류: {ex.Message}";
        }

        var diff = FirmwareNvsDiffBuilder.Compute(
            preFlashBackup.SettingsText,
            string.Join(Environment.NewLine, afterSettings),
            preFlashBackup.OffsetsText,
            string.Join(Environment.NewLine, afterOffsets),
            preFlashBackup.StartupText,
            string.Join(Environment.NewLine, afterStartup));

        if (trialFailReason is null && !package.Manifest.BreakingNvsChange && diff.HasSafetyCriticalChanges)
            trialFailReason = $"안전 핵심 파라미터가 예기치 않게 변경되었습니다 ({string.Join(", ", diff.Entries.Where(e => e.IsSafetyCritical).Select(e => e.Key))}).";

        // 8a. Gate FAILED → block version & rollback!
        if (trialFailReason is not null)
        {
            _backupStore.MarkVersionBlocked(package.Manifest.Version, FirmwareRollbackReason.Manual);
            Report(progress, FirmwareTransferPhase.RollingBack, 95, $"검증 실패 — 즉시 롤백 실행 ($OTA:ROLLBACK): {trialFailReason}");

            var rb = await RollbackOnControllerAsync(progress, ct).ConfigureAwait(false);
            _backupStore.RecordHistory(new FirmwareUpdateHistoryEntry(
                DateTimeOffset.UtcNow, beforeIdentity?.FirmwareVersion, package.Manifest.Version, "RolledBack",
                trialFailReason));

            return new FirmwareFlashResult(
                Succeeded: false,
                RolledBack: rb.Succeeded,
                FirmwareTransferPhase.RolledBack,
                rb.RestoredVersion ?? beforeIdentity?.FirmwareVersion,
                diff,
                preFlashBackup.DirectoryPath,
                $"시험 부팅 검증 실패로 롤백되었습니다: {trialFailReason}",
                FirmwareRollbackReason.Manual);
        }

        // 8b. Gate PASSED → send $OTA:CONFIRM
        Report(progress, FirmwareTransferPhase.Confirming, 97, "검증 통과 — 펌웨어 확정 ($OTA:CONFIRM)…");
        var (confirmResp, confirmInfo) = await _transport.SendOtaCommandAsync("$OTA:CONFIRM", 5000, ct).ConfigureAwait(false);
        if (!confirmResp.StartsWith("ok CONFIRMED", StringComparison.OrdinalIgnoreCase))
            return Fail(FirmwareTransferPhase.Confirming, $"$OTA:CONFIRM 실패: {confirmResp} {string.Join(" ", confirmInfo)}", preFlashBackup.DirectoryPath);

        _backupStore.ClearBlockedVersion(package.Manifest.Version);
        _backupStore.RecordHistory(new FirmwareUpdateHistoryEntry(
            DateTimeOffset.UtcNow, beforeIdentity?.FirmwareVersion, package.Manifest.Version, "Completed",
            diff.HasChanges ? $"NVS 변경 {diff.Entries.Count}건" : "NVS 무변경"));

        Report(progress, FirmwareTransferPhase.Completed, 100, $"v{package.Manifest.Version} 업데이트 완료 및 확정!");
        return new FirmwareFlashResult(
            Succeeded: true,
            RolledBack: false,
            FirmwareTransferPhase.Completed,
            package.Manifest.Version,
            diff,
            preFlashBackup.DirectoryPath,
            $"v{package.Manifest.Version} 업데이트가 성공적으로 확정되었습니다.");
    }

    public async Task<FirmwareRollbackResult> RollbackOnControllerAsync(
        IProgress<FirmwareTransferProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (!_transport.IsConnected)
            return new FirmwareRollbackResult(false, null, null, "컨트롤러가 연결되어 있지 않습니다.");

        Report(progress, FirmwareTransferPhase.RollingBack, 20, "직전 펌웨어+NVS 백업으로 롤백 요청 ($OTA:ROLLBACK)…");
        var (resp, info) = await _transport.SendOtaCommandAsync("$OTA:ROLLBACK", 5000, ct).ConfigureAwait(false);
        if (!resp.StartsWith("ok REBOOTING", StringComparison.OrdinalIgnoreCase))
            return new FirmwareRollbackResult(false, null, null, $"$OTA:ROLLBACK 거부됨: {resp} {string.Join(" ", info)}");

        Report(progress, FirmwareTransferPhase.Reconnecting, 60, "롤백 재부팅 및 재연결 대기 중…");
        bool reconnected = await _transport.WaitForReconnectAsync(TimeSpan.FromSeconds(_options.ReconnectTimeoutSeconds), ct).ConfigureAwait(false);
        if (!reconnected)
            return new FirmwareRollbackResult(false, null, null, "롤백 재부팅 후 재연결 시간이 초과되었습니다.");

        var status = await QueryOtaStatusAsync(ct).ConfigureAwait(false);
        Report(progress, FirmwareTransferPhase.RolledBack, 100, $"롤백 완료 (Active: v{status.ActiveVersion})");
        return new FirmwareRollbackResult(true, status.ActiveVersion, status, $"직전 펌웨어 v{status.ActiveVersion}(으)로 복원되었습니다.");
    }

    public async Task<FirmwareNvsRestoreResult> RestoreNvsFromLocalAsync(
        FirmwareNvsSnapshot snapshot,
        bool restoreSettings = true,
        bool restoreOffsets = true,
        bool restoreStartup = true,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!_transport.IsConnected)
            return new FirmwareNvsRestoreResult(false, 0, [], "컨트롤러가 연결되어 있지 않습니다.");

        if (!_backupStore.VerifySnapshot(snapshot, out string? error))
            return new FirmwareNvsRestoreResult(false, 0, [], $"백업 무결성 검증 실패: {error}");

        string statusLine = await _transport.QueryStatusReportAsync(ct).ConfigureAwait(false);
        string? stateName = ExtractMachineState(statusLine);
        if (!string.Equals(stateName, "Idle", StringComparison.OrdinalIgnoreCase))
            return new FirmwareNvsRestoreResult(false, 0, [], $"기계가 Idle 상태일 때만 복원할 수 있습니다 ({stateName ?? "Unknown"}).");

        int restored = 0;
        var failed = new List<string>();

        if (restoreSettings)
        {
            foreach (var (key, val) in FirmwareNvsDiffBuilder.ParseSettings(snapshot.SettingsText))
            {
                string resp = await _transport.WriteLineAndWaitAsync($"{key}={val}", 3000, ct).ConfigureAwait(false);
                if (resp.StartsWith("ok", StringComparison.OrdinalIgnoreCase))
                    restored++;
                else
                    failed.Add(key);
            }
        }

        if (restoreOffsets)
        {
            var offsets = FirmwareNvsDiffBuilder.ParseBracketLines(snapshot.OffsetsText);
            for (int p = 1; p <= 6; p++)
            {
                string key = $"G{53 + p}";
                if (!offsets.TryGetValue(key, out string? rawCoords))
                    continue;
                string[] parts = rawCoords.Split(',', StringSplitOptions.TrimEntries);
                if (parts.Length < 3)
                    continue;
                string cmd = $"G10 L2 P{p} X{parts[0]} Y{parts[1]} Z{parts[2]}";
                string resp = await _transport.WriteLineAndWaitAsync(cmd, 3000, ct).ConfigureAwait(false);
                if (resp.StartsWith("ok", StringComparison.OrdinalIgnoreCase))
                    restored++;
                else
                    failed.Add(key);
            }
        }

        if (restoreStartup)
        {
            foreach (var (key, val) in FirmwareNvsDiffBuilder.ParseSettings(snapshot.StartupText))
            {
                string resp = await _transport.WriteLineAndWaitAsync($"{key}={val}", 3000, ct).ConfigureAwait(false);
                if (resp.StartsWith("ok", StringComparison.OrdinalIgnoreCase))
                    restored++;
                else
                    failed.Add(key);
            }
        }

        bool ok = failed.Count == 0;
        string msg = ok
            ? $"PC 백업에서 {restored}개 항목을 복원했습니다."
            : $"{restored}개 복원 완료, {failed.Count}개 실패 ({string.Join(", ", failed)}).";
        return new FirmwareNvsRestoreResult(ok, restored, failed, msg);
    }

    private async Task<FirmwareCheckResult> CheckFromLocalDirectoryAsync(
        string directory,
        FirmwareBoardIdentity? identity,
        FirmwareCompatibilityResult? compat,
        bool includeBlocked,
        CancellationToken ct)
    {
        try
        {
            if (!Directory.Exists(directory))
                return new FirmwareCheckResult(FirmwareCheckStatus.Failed, identity?.FirmwareVersion, Compatibility: compat, ErrorMessage: $"로컬 펌웨어 폴더를 찾을 수 없습니다: {directory}");

            string manifestPath = Path.Combine(directory, "manifest.json");
            if (!File.Exists(manifestPath))
                return new FirmwareCheckResult(FirmwareCheckStatus.Failed, identity?.FirmwareVersion, Compatibility: compat, ErrorMessage: $"로컬 manifest.json이 없습니다: {manifestPath}");

            string manifestJson = await File.ReadAllTextAsync(manifestPath, ct).ConfigureAwait(false);
            string manifestShaPath = Path.Combine(directory, "manifest.json.sha256");
            if (File.Exists(manifestShaPath))
            {
                string shaText = await File.ReadAllTextAsync(manifestShaPath, ct).ConfigureAwait(false);
                string? expectedManifestSha = GitHubUpdateService.ParseSha256Text(shaText);
                if (!string.IsNullOrWhiteSpace(expectedManifestSha))
                {
                    string actualManifestSha = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(manifestJson))).ToLowerInvariant();
                    if (!string.Equals(actualManifestSha, expectedManifestSha, StringComparison.OrdinalIgnoreCase))
                        return new FirmwareCheckResult(FirmwareCheckStatus.Failed, identity?.FirmwareVersion, Compatibility: compat, ErrorMessage: "로컬 manifest.json SHA-256 검증에 실패했습니다.");
                }
            }

            var parsed = JsonSerializer.Deserialize<FirmwareReleaseManifest>(manifestJson, JsonOptions);
            if (parsed is null)
                return new FirmwareCheckResult(FirmwareCheckStatus.Failed, identity?.FirmwareVersion, Compatibility: compat, ErrorMessage: "로컬 manifest.json 파싱에 실패했습니다.");

            string appBinPath = Path.Combine(directory, parsed.AppBin.Name);
            if (!File.Exists(appBinPath))
                return new FirmwareCheckResult(FirmwareCheckStatus.Failed, identity?.FirmwareVersion, Compatibility: compat, ErrorMessage: $"로컬 펌웨어 바이너리가 없습니다: {appBinPath}");

            string? factoryBinUri = null;
            if (parsed.FactoryBin is not null)
            {
                string factoryBinPath = Path.Combine(directory, parsed.FactoryBin.Name);
                if (File.Exists(factoryBinPath))
                    factoryBinUri = new Uri(Path.GetFullPath(factoryBinPath)).AbsoluteUri;
            }

            var manifest = parsed with
            {
                AppBinDownloadUrl = new Uri(Path.GetFullPath(appBinPath)).AbsoluteUri,
                FactoryBinDownloadUrl = factoryBinUri,
                ManifestDownloadUrl = new Uri(Path.GetFullPath(manifestPath)).AbsoluteUri,
                ManifestSha256DownloadUrl = File.Exists(manifestShaPath) ? new Uri(Path.GetFullPath(manifestShaPath)).AbsoluteUri : null
            };

            var state = _backupStore.LoadState();
            state.LastCheckedUtc = DateTimeOffset.UtcNow;
            _backupStore.SaveState(state);

            var status = FirmwareCompatibilityEvaluator.EvaluateRelease(
                identity,
                manifest,
                _appVersionProvider.CurrentVersion,
                state.BlockedVersions,
                _options,
                includeBlocked);

            return new FirmwareCheckResult(status, identity?.FirmwareVersion, manifest, compat);
        }
        catch (Exception ex)
        {
            return new FirmwareCheckResult(FirmwareCheckStatus.Failed, identity?.FirmwareVersion, Compatibility: compat, ErrorMessage: $"로컬 펌웨어 확인 실패: {ex.Message}");
        }
    }

    private async Task DownloadFileWithProgressAsync(string url, string destinationPath, IProgress<double>? progress, CancellationToken ct)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsFile)
        {
            string sourcePath = uri.LocalPath;
            await using var srcStream = File.OpenRead(sourcePath);
            await using var dstStream = File.Create(destinationPath);
            long totalLen = srcStream.Length;
            byte[] copyBuf = new byte[32768];
            long copied = 0;
            int n;
            while ((n = await srcStream.ReadAsync(copyBuf, ct).ConfigureAwait(false)) > 0)
            {
                await dstStream.WriteAsync(copyBuf.AsMemory(0, n), ct).ConfigureAwait(false);
                copied += n;
                if (totalLen > 0)
                    progress?.Report((double)copied / totalLen);
            }
            return;
        }

        using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        long? totalLength = response.Content.Headers.ContentLength;

        await using var contentStream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var fileStream = File.Create(destinationPath);

        byte[] buffer = new byte[32768];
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

    public static string? ExtractMachineState(string? statusLine)
    {
        if (string.IsNullOrWhiteSpace(statusLine))
            return null;
        string s = statusLine.Trim();
        if (!s.StartsWith('<') || !s.EndsWith('>'))
            return null;
        int pipe = s.IndexOf('|');
        string stateToken = pipe > 1 ? s[1..pipe] : s[1..^1];
        int colon = stateToken.IndexOf(':');
        return colon > 0 ? stateToken[..colon] : stateToken;
    }

    private static void Report(
        IProgress<FirmwareTransferProgress>? progress,
        FirmwareTransferPhase phase,
        double percent,
        string message,
        int currentChunk = 0,
        int totalChunks = 0) =>
        progress?.Report(new FirmwareTransferProgress(phase, percent, message, currentChunk, totalChunks));

    private static FirmwareFlashResult Fail(FirmwareTransferPhase phase, string message, string? backupDir) =>
        new(false, false, phase, null, FirmwareNvsDiff.Empty, backupDir, message);

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { }
    }

    public void Dispose()
    {
        if (_ownsHttp)
            _http.Dispose();
    }
}
