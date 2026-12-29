/*
 * UpdatesViewModel.cs - part of GrblPilot UI library
 *
 * Manages GitHub release checks, downloads, mandatory-backup apply, and one-click rollback.
 */

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Updates;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Updates;

/// <summary>ViewModel backing the Updates & Rollback card inside App Settings.</summary>
public partial class UpdatesViewModel : ObservableObject
{
    private readonly IUpdateService _updates;
    private readonly IUpdateGuard _guard;
    private readonly IWindowService? _windows;
    private readonly IMessageBoxService? _messageBox;
    private readonly IDiagnosticsService? _diagnostics;

    private UpdateInfo? _availableRelease;
    private string? _stagedDirectory;
    private BackupEntry? _latestBackup;

    public UpdatesViewModel(
        IUpdateService updates,
        IUpdateGuard guard,
        IWindowService? windows = null,
        IMessageBoxService? messageBox = null,
        IDiagnosticsService? diagnostics = null)
    {
        _updates = updates ?? throw new ArgumentNullException(nameof(updates));
        _guard = guard ?? throw new ArgumentNullException(nameof(guard));
        _windows = windows;
        _messageBox = messageBox;
        _diagnostics = diagnostics;

        CurrentVersion = _updates.CurrentVersion;
        RefreshBackupState();
    }

    [ObservableProperty]
    private string _currentVersion = "0.1.0";

    [ObservableProperty]
    private string _statusMessage = "최신 버전 확인을 눌러 새 릴리즈를 확인하세요.";

    [ObservableProperty]
    private string _releaseNotes = string.Empty;

    [ObservableProperty]
    private string _latestVersionText = string.Empty;

    [ObservableProperty]
    private double _downloadProgress;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(DownloadUpdateCommand))]
    [NotifyCanExecuteChangedFor(nameof(ApplyUpdateCommand))]
    [NotifyCanExecuteChangedFor(nameof(RollbackCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownloadUpdateCommand))]
    [NotifyCanExecuteChangedFor(nameof(ApplyUpdateCommand))]
    private bool _hasUpdateAvailable;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyUpdateCommand))]
    private bool _isUpdateStaged;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RollbackCommand))]
    private bool _hasValidBackup;

    [ObservableProperty]
    private string _backupSummary = "저장된 이전 버전 백업이 없습니다.";

    [ObservableProperty]
    private bool _restoreSettingsOnRollback;

    public bool IsBlockedVersion { get; private set; }

    public void RefreshBackupState()
    {
        _latestBackup = _updates.BackupStore.GetLatestValidBackup();
        if (_latestBackup is not null)
        {
            HasValidBackup = true;
            double mb = _latestBackup.TotalBytes / (1024.0 * 1024.0);
            BackupSummary = $"직전 백업: v{_latestBackup.Version} ({_latestBackup.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm}, {mb:F1} MB)";
        }
        else
        {
            HasValidBackup = false;
            BackupSummary = "저장된 이전 버전 백업이 없습니다.";
        }
    }

    [RelayCommand(CanExecute = nameof(CanCheckForUpdates))]
    private async Task CheckForUpdatesAsync()
    {
        IsBusy = true;
        StatusMessage = "GitHub 릴리즈를 확인하는 중…";
        try
        {
            var result = await _updates.CheckForUpdatesAsync(includeBlocked: false);
            CurrentVersion = result.CurrentVersion;
            IsBlockedVersion = false;

            switch (result.Status)
            {
                case UpdateCheckStatus.UpdateAvailable when result.Latest is not null:
                    _availableRelease = result.Latest;
                    _stagedDirectory = null;
                    IsUpdateStaged = false;
                    HasUpdateAvailable = true;
                    LatestVersionText = $"v{result.Latest.Version}";
                    ReleaseNotes = result.Latest.ReleaseNotes;
                    StatusMessage = $"새 버전 v{result.Latest.Version} 을(를) 사용할 수 있습니다.";
                    break;

                case UpdateCheckStatus.BlockedVersion when result.Latest is not null:
                    _availableRelease = result.Latest;
                    HasUpdateAvailable = true;
                    IsBlockedVersion = true;
                    LatestVersionText = $"v{result.Latest.Version} (롤백됨)";
                    ReleaseNotes = result.Latest.ReleaseNotes;
                    StatusMessage = $"v{result.Latest.Version} 은(는) 이전에 롤백된 버전입니다. 다시 적용하려면 다운로드 후 직접 적용하세요.";
                    break;

                case UpdateCheckStatus.UpToDate:
                    _availableRelease = null;
                    HasUpdateAvailable = false;
                    IsUpdateStaged = false;
                    LatestVersionText = string.Empty;
                    ReleaseNotes = string.Empty;
                    StatusMessage = $"최신 버전(v{result.CurrentVersion})을 사용 중입니다.";
                    break;

                default:
                    HasUpdateAvailable = false;
                    StatusMessage = result.ErrorMessage ?? "업데이트 확인에 실패했습니다.";
                    _diagnostics?.LogWarning($"Update check failed: {result.ErrorMessage}");
                    break;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanCheckForUpdates() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanDownloadUpdate))]
    private async Task DownloadUpdateAsync()
    {
        if (_availableRelease is null)
            return;

        IsBusy = true;
        DownloadProgress = 0;
        StatusMessage = $"v{_availableRelease.Version} 다운로드 및 무결성 검증 중…";
        try
        {
            var progress = new Progress<double>(p => DownloadProgress = Math.Clamp(p * 100.0, 0, 100));
            _stagedDirectory = await _updates.DownloadAndStageAsync(_availableRelease, progress);
            IsUpdateStaged = true;
            DownloadProgress = 100;
            StatusMessage = $"v{_availableRelease.Version} 준비 완료. 적용 버튼을 누르면 현재 버전을 의무 백업한 뒤 교체합니다.";
        }
        catch (Exception ex)
        {
            _stagedDirectory = null;
            IsUpdateStaged = false;
            StatusMessage = $"다운로드/검증 실패: {ex.Message}";
            _diagnostics?.LogWarning($"Update download failed: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanDownloadUpdate() => !IsBusy && HasUpdateAvailable && _availableRelease is not null;

    [RelayCommand(CanExecute = nameof(CanApplyUpdate))]
    private async Task ApplyUpdateAsync()
    {
        if (_availableRelease is null || string.IsNullOrWhiteSpace(_stagedDirectory))
            return;

        var safety = _guard.EvaluateSafety();
        if (!safety.CanProceed)
        {
            StatusMessage = safety.Reason ?? "현재 상태에서는 업데이트할 수 없습니다.";
            _messageBox?.ShowError("업데이트 차단", StatusMessage);
            return;
        }

        if (_messageBox is not null &&
            !await _messageBox.ConfirmAsync(
                "업데이트 적용",
                $"현재 버전(v{CurrentVersion})을 자동으로 백업한 뒤 v{_availableRelease.Version}(으)로 교체하고 재시작합니다.\n기동 실패 시 이전 버전으로 자동 롤백됩니다.\n계속할까요?"))
        {
            return;
        }

        if (IsBlockedVersion)
            _updates.BackupStore.ClearBlockedVersion(_availableRelease.Version);

        if (!_updates.LaunchApply(_availableRelease, _stagedDirectory, out string? error))
        {
            StatusMessage = error ?? "업데이터 실행에 실패했습니다.";
            _messageBox?.ShowError("업데이트 실패", StatusMessage);
            return;
        }

        _windows?.Shutdown();
    }

    private bool CanApplyUpdate() => !IsBusy && IsUpdateStaged && _availableRelease is not null;

    [RelayCommand(CanExecute = nameof(CanRollback))]
    private async Task RollbackAsync()
    {
        RefreshBackupState();
        if (_latestBackup is null)
        {
            StatusMessage = "롤백할 수 있는 유효한 백업이 없습니다.";
            return;
        }

        var safety = _guard.EvaluateSafety();
        if (!safety.CanProceed)
        {
            StatusMessage = safety.Reason ?? "현재 상태에서는 롤백할 수 없습니다.";
            _messageBox?.ShowError("롤백 차단", StatusMessage);
            return;
        }

        if (_messageBox is not null &&
            !await _messageBox.ConfirmAsync(
                "이전 버전으로 롤백",
                $"현재 버전(v{CurrentVersion})을 중단하고 백업된 v{_latestBackup.Version} 빌드로 되돌립니다.\n계속할까요?"))
        {
            return;
        }

        if (!_updates.LaunchRollback(_latestBackup.BackupId, RestoreSettingsOnRollback, out string? error))
        {
            StatusMessage = error ?? "롤백 실행에 실패했습니다.";
            _messageBox?.ShowError("롤백 실패", StatusMessage);
            return;
        }

        _windows?.Shutdown();
    }

    private bool CanRollback() => !IsBusy && HasValidBackup && _latestBackup is not null;
}
