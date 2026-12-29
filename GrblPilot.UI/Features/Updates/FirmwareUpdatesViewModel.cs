/*
 * FirmwareUpdatesViewModel.cs - part of GrblPilot UI library
 *
 * Manages fail-safe STM32H743 firmware OTA checks, downloads, mandatory PC NVS backups,
 * pre-flight gate checklist, flashing with TRIAL_BOOT verification, rollback, and NVS diff/restore.
 */

using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Updates;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Updates;

/// <summary>ViewModel backing the fail-safe Firmware Updates card in App Settings.</summary>
public partial class FirmwareUpdatesViewModel : ObservableObject
{
    private readonly IFirmwareUpdateService _firmwareUpdates;
    private readonly IFirmwareNvsBackupStore _backupStore;
    private readonly IFirmwareOtaTransport _transport;
    private readonly FirmwareUpdaterOptions _options;
    private readonly IMessageBoxService? _messageBox;
    private readonly IDiagnosticsService? _diagnostics;

    private FirmwareBoardIdentity? _identity;
    private FirmwareOtaStatus? _otaStatus;
    private FirmwareReleaseManifest? _latestManifest;
    private FirmwareStagedPackage? _stagedPackage;
    private FirmwareNvsSnapshot? _currentBackup;

    public FirmwareUpdatesViewModel(
        IFirmwareUpdateService firmwareUpdates,
        IFirmwareNvsBackupStore backupStore,
        IFirmwareOtaTransport transport,
        FirmwareUpdaterOptions options,
        IMessageBoxService? messageBox = null,
        IDiagnosticsService? diagnostics = null)
    {
        _firmwareUpdates = firmwareUpdates ?? throw new ArgumentNullException(nameof(firmwareUpdates));
        _backupStore = backupStore ?? throw new ArgumentNullException(nameof(backupStore));
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _messageBox = messageBox;
        _diagnostics = diagnostics;

        _currentBackup = _backupStore.ListSnapshots().FirstOrDefault(s => s.IsVerified);
        if (_currentBackup is not null)
            BackupSummary = $"PC 백업: {_currentBackup.SnapshotId} ✓";
    }

    public ObservableCollection<FirmwarePreFlightItem> PreFlightItems { get; } = new();
    public ObservableCollection<FirmwareNvsDiffEntry> NvsDiffEntries { get; } = new();

    [ObservableProperty]
    private string _boardId = "미연결";

    [ObservableProperty]
    private string _currentFirmwareVersion = "-";

    [ObservableProperty]
    private string _otaStateText = "Unknown";

    [ObservableProperty]
    private string _controllerBackupSummary = "백업 슬롯: 미조회";

    [ObservableProperty]
    private string _compatibilityBadge = "-";

    [ObservableProperty]
    private string _latestVersionText = string.Empty;

    [ObservableProperty]
    private string _releaseNotes = string.Empty;

    [ObservableProperty]
    private bool _hasBreakingNvsChange;

    [ObservableProperty]
    private string _statusMessage = "컨트롤러 연결 후 상태 조회 또는 최신 펌웨어 확인을 눌러주세요.";

    [ObservableProperty]
    private string _backupSummary = "저장된 PC NVS 백업이 없습니다.";

    [ObservableProperty]
    private double _transferProgress;

    [ObservableProperty]
    private string _transferPhaseText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RefreshStatusCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(DownloadAndVerifyCommand))]
    [NotifyCanExecuteChangedFor(nameof(BackupNvsCommand))]
    [NotifyCanExecuteChangedFor(nameof(FlashFirmwareCommand))]
    [NotifyCanExecuteChangedFor(nameof(RollbackCommand))]
    [NotifyCanExecuteChangedFor(nameof(RestoreNvsCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isFlashing;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownloadAndVerifyCommand))]
    private bool _hasUpdateAvailable;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FlashFirmwareCommand))]
    private bool _canFlash;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RollbackCommand))]
    private bool _hasValidControllerBackup;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreNvsCommand))]
    private bool _hasValidLocalBackup;

    [ObservableProperty]
    private bool _hasNvsDiff;

    [ObservableProperty]
    private bool _restoreSettings = true;

    [ObservableProperty]
    private bool _restoreOffsets = true;

    [ObservableProperty]
    private bool _restoreStartup = true;

    [RelayCommand(CanExecute = nameof(CanRunAction))]
    private async Task RefreshStatusAsync()
    {
        if (!_transport.IsConnected)
        {
            StatusMessage = "컨트롤러가 연결되어 있지 않습니다.";
            BoardId = "미연결";
            OtaStateText = "Offline";
            RefreshPreFlight(controllerStateName: null);
            return;
        }

        IsBusy = true;
        try
        {
            _identity = await _firmwareUpdates.QueryIdentityAsync();
            _otaStatus = await _firmwareUpdates.QueryOtaStatusAsync();
            string statusLine = await _transport.QueryStatusReportAsync();
            string? stateName = ExtractState(statusLine);

            if (_identity is not null)
            {
                BoardId = $"{_identity.BoardId} ({_identity.Mcu})";
                CurrentFirmwareVersion = $"v{_identity.FirmwareVersion}";
                var compat = FirmwareCompatibilityEvaluator.EvaluateController(_identity, _options);
                CompatibilityBadge = compat.Level switch
                {
                    FirmwareCompatibilityLevel.Compatible => "완전 호환",
                    FirmwareCompatibilityLevel.Degraded => $"부분 호환 ({string.Join(", ", compat.MissingCapabilities)})",
                    _ => $"비호환: {compat.Summary}"
                };
            }

            OtaStateText = _otaStatus.State.ToString();
            HasValidControllerBackup = _otaStatus.HasValidBackup;
            ControllerBackupSummary = _otaStatus.HasValidBackup
                ? $"컨트롤러 백업: v{_otaStatus.BackupVersion} ✓ · NVS 백업: {(_otaStatus.HasValidNvsBackup ? "✓" : "✗")}"
                : $"컨트롤러 백업: 없음 · NVS 백업: {(_otaStatus.HasValidNvsBackup ? "✓" : "✗")}";

            if (_otaStatus.LastRollbackReason != FirmwareRollbackReason.None)
                StatusMessage = $"직전 롤백 사유: {_otaStatus.LastRollbackReasonDescription}";
            else
                StatusMessage = $"상태 조회 완료 (기계: {stateName ?? "Unknown"}, OTA: {_otaStatus.State})";

            RefreshPreFlight(stateName);
        }
        catch (Exception ex)
        {
            StatusMessage = $"컨트롤러 상태 조회 실패: {ex.Message}";
            _diagnostics?.LogWarning($"Firmware status query failed: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRunAction))]
    private async Task CheckForUpdatesAsync()
    {
        IsBusy = true;
        StatusMessage = "GitHub에서 최신 펌웨어 릴리즈 확인 중…";
        try
        {
            var result = await _firmwareUpdates.CheckForUpdatesAsync(includeBlocked: false);
            if (result.Latest is not null)
            {
                _latestManifest = result.Latest;
                LatestVersionText = $"v{result.Latest.Version}";
                ReleaseNotes = result.Latest.Notes;
                HasBreakingNvsChange = result.Latest.BreakingNvsChange;
            }

            switch (result.Status)
            {
                case FirmwareCheckStatus.UpdateAvailable:
                    HasUpdateAvailable = true;
                    StatusMessage = $"새 펌웨어 v{result.Latest?.Version} 사용 가능.";
                    break;
                case FirmwareCheckStatus.BlockedVersion:
                    HasUpdateAvailable = true;
                    StatusMessage = $"v{result.Latest?.Version} 은(는) 이전에 롤백되어 차단된 버전입니다.";
                    break;
                case FirmwareCheckStatus.UpToDate:
                    HasUpdateAvailable = false;
                    StatusMessage = $"최신 펌웨어(v{result.CurrentVersion})를 사용 중입니다.";
                    break;
                case FirmwareCheckStatus.RequiresAppUpdate:
                    HasUpdateAvailable = false;
                    StatusMessage = $"이 펌웨어는 제어기 앱 v{result.Latest?.MinAppVersion} 이상이 필요합니다.";
                    break;
                case FirmwareCheckStatus.OtaNotSupported:
                    HasUpdateAvailable = false;
                    StatusMessage = "현재 펌웨어는 OTA를 지원하지 않습니다 (USB/SWD 복구 필요).";
                    break;
                case FirmwareCheckStatus.IncompatibleHardware:
                    HasUpdateAvailable = false;
                    StatusMessage = "하드웨어/슬롯 크기와 호환되지 않는 릴리즈입니다.";
                    break;
                default:
                    HasUpdateAvailable = false;
                    StatusMessage = result.ErrorMessage ?? "펌웨어 확인 실패.";
                    break;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanDownload))]
    private async Task DownloadAndVerifyAsync()
    {
        if (_latestManifest is null)
            return;

        IsBusy = true;
        TransferProgress = 0;
        TransferPhaseText = "다운로드 및 SHA-256 검증";
        StatusMessage = $"v{_latestManifest.Version} 다운로드 중…";
        try
        {
            var progress = new Progress<double>(p => TransferProgress = Math.Clamp(p * 100.0, 0, 100));
            _stagedPackage = await _firmwareUpdates.DownloadAndVerifyAsync(_latestManifest, progress);
            TransferProgress = 100;
            StatusMessage = $"v{_latestManifest.Version} 검증 완료 ({_stagedPackage.AppBinSizeBytes:N0} B).";
            RefreshPreFlight(controllerStateName: _transport.IsConnected ? "Idle" : null);
        }
        catch (Exception ex)
        {
            _stagedPackage = null;
            StatusMessage = $"다운로드/검증 실패: {ex.Message}";
            _diagnostics?.LogWarning($"Firmware download failed: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanDownload() => !IsBusy && HasUpdateAvailable && _latestManifest is not null;

    [RelayCommand(CanExecute = nameof(CanRunAction))]
    private async Task BackupNvsAsync()
    {
        IsBusy = true;
        StatusMessage = "PC NVS 백업($$, $#, $N, $I+) 수행 중…";
        try
        {
            string target = _latestManifest?.Version ?? "manual";
            _currentBackup = await _firmwareUpdates.BackupNvsToLocalAsync(target);
            HasValidLocalBackup = _currentBackup.IsVerified;
            BackupSummary = $"PC 백업: {_currentBackup.SnapshotId} ✓";
            StatusMessage = $"PC NVS 백업 및 SHA-256 검증 완료 ({_currentBackup.SnapshotId}).";
            RefreshPreFlight(controllerStateName: _transport.IsConnected ? "Idle" : null);
        }
        catch (Exception ex)
        {
            StatusMessage = $"PC NVS 백업 실패: {ex.Message}";
            _diagnostics?.LogWarning($"Firmware NVS backup failed: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanFlashNow))]
    private async Task FlashFirmwareAsync()
    {
        if (_stagedPackage is null || _currentBackup is null)
            return;

        if (_messageBox is not null)
        {
            string warning = _stagedPackage.Manifest.BreakingNvsChange
                ? "\n\n주의: 이 버전은 NVS 구조 변경(Breaking NVS Change)이 포함되어 있습니다."
                : string.Empty;
            bool ok = await _messageBox.ConfirmAsync(
                "펌웨어 업데이트 적용",
                $"현재 펌웨어({CurrentFirmwareVersion})를 v{_stagedPackage.Manifest.Version}(으)로 업데이트합니다.\n전송 중 전원을 절대 끄지 마세요.{warning}\n계속할까요?");
            if (!ok)
                return;
        }

        IsBusy = true;
        IsFlashing = true;
        TransferProgress = 0;
        try
        {
            var progress = new Progress<FirmwareTransferProgress>(p =>
            {
                TransferProgress = Math.Clamp(p.Percent, 0, 100);
                TransferPhaseText = p.Phase.ToString();
                StatusMessage = p.Message;
            });

            var result = await _firmwareUpdates.FlashWithFailSafeAsync(_stagedPackage, _currentBackup, progress);
            ApplyDiff(result.NvsDiff);
            StatusMessage = result.Message;

            if (result.Succeeded)
                CurrentFirmwareVersion = $"v{result.ActiveVersion}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"펌웨어 업데이트 실패: {ex.Message}";
            _diagnostics?.LogWarning($"Firmware flash failed: {ex.Message}");
        }
        finally
        {
            IsFlashing = false;
            IsBusy = false;
        }
    }

    private bool CanFlashNow() => !IsBusy && CanFlash && _stagedPackage is not null && _currentBackup is not null;

    [RelayCommand(CanExecute = nameof(CanRollbackNow))]
    private async Task RollbackAsync()
    {
        if (_messageBox is not null &&
            !await _messageBox.ConfirmAsync(
                "직전 펌웨어+설정으로 롤백",
                "컨트롤러 내부 Backup 슬롯과 NVS Backup을 복원하고 재부팅합니다.\n계속할까요?"))
        {
            return;
        }

        IsBusy = true;
        IsFlashing = true;
        try
        {
            var progress = new Progress<FirmwareTransferProgress>(p =>
            {
                TransferProgress = Math.Clamp(p.Percent, 0, 100);
                TransferPhaseText = p.Phase.ToString();
                StatusMessage = p.Message;
            });

            var result = await _firmwareUpdates.RollbackOnControllerAsync(progress);
            StatusMessage = result.Message;
            if (result.Status is not null)
            {
                _otaStatus = result.Status;
                OtaStateText = result.Status.State.ToString();
                CurrentFirmwareVersion = $"v{result.Status.ActiveVersion}";
            }
        }
        finally
        {
            IsFlashing = false;
            IsBusy = false;
        }
    }

    private bool CanRollbackNow() => !IsBusy && HasValidControllerBackup;

    [RelayCommand(CanExecute = nameof(CanRestoreLocal))]
    private async Task RestoreNvsAsync()
    {
        if (_currentBackup is null)
            return;

        IsBusy = true;
        try
        {
            var result = await _firmwareUpdates.RestoreNvsFromLocalAsync(
                _currentBackup,
                RestoreSettings,
                RestoreOffsets,
                RestoreStartup);
            StatusMessage = result.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanRestoreLocal() => !IsBusy && HasValidLocalBackup && _currentBackup is not null;

    [RelayCommand]
    private void OpenBackupFolder()
    {
        try
        {
            Directory.CreateDirectory(_backupStore.SettingsBackupDirectory);
            Process.Start(new ProcessStartInfo
            {
                FileName = _backupStore.SettingsBackupDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            StatusMessage = $"백업 폴더 열기 실패: {ex.Message}";
        }
    }

    private bool CanRunAction() => !IsBusy;

    private void RefreshPreFlight(string? controllerStateName)
    {
        var result = _firmwareUpdates.EvaluatePreFlight(
            _identity,
            _otaStatus,
            controllerStateName,
            _stagedPackage,
            _currentBackup,
            _transport.IsConnected);

        PreFlightItems.Clear();
        foreach (var item in result.Items)
            PreFlightItems.Add(item);

        HasValidLocalBackup = _currentBackup is { IsVerified: true };
        CanFlash = result.CanProceed;
    }

    private void ApplyDiff(FirmwareNvsDiff diff)
    {
        NvsDiffEntries.Clear();
        foreach (var entry in diff.Entries)
            NvsDiffEntries.Add(entry);
        HasNvsDiff = diff.HasChanges;
    }

    private static string? ExtractState(string? statusLine)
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
}
