/*
 * FirmwareUpdateGuard.cs - part of GrblPilot Core library
 *
 * Pre-flight hard gate (docs/firmware-update-design.md section 5). Every item must pass
 * before flashing is permitted.
 */

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;

namespace GrblPilot.Core.Updates;

/// <summary>Evaluates all mandatory safety gates before flashing controller firmware.</summary>
public sealed class FirmwareUpdateGuard
{
    private readonly IJobRunner _jobRunner;
    private readonly IMachineState _machineState;
    private readonly FirmwareUpdaterOptions _options;
    private readonly string _appVersion;

    public FirmwareUpdateGuard(
        IJobRunner jobRunner,
        IMachineState machineState,
        FirmwareUpdaterOptions options,
        IUpdateVersionProvider versionProvider)
    {
        _jobRunner = jobRunner ?? throw new ArgumentNullException(nameof(jobRunner));
        _machineState = machineState ?? throw new ArgumentNullException(nameof(machineState));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _appVersion = versionProvider?.CurrentVersion ?? "0.0.0";
    }

    public FirmwarePreFlightResult Evaluate(
        bool isConnected,
        string? controllerStateName,
        FirmwareBoardIdentity? identity,
        FirmwareOtaStatus? otaStatus,
        FirmwareStagedPackage? package,
        FirmwareNvsSnapshot? backup)
    {
        var items = new List<FirmwarePreFlightItem>();

        // 1. Connected
        items.Add(new FirmwarePreFlightItem(
            "connected",
            "컨트롤러 연결",
            isConnected,
            isConnected ? "연결됨" : "컨트롤러에 연결되어 있지 않습니다."));

        // 2. Job state
        bool jobIdle = _jobRunner.State is not (JobState.Running or JobState.Paused or JobState.AwaitingToolChange);
        items.Add(new FirmwarePreFlightItem(
            "job",
            "작업 상태",
            jobIdle,
            jobIdle ? "대기" : $"작업 진행 중 ({_jobRunner.State})"));

        // 3. Machine state must be Idle
        bool machineIdle = string.Equals(controllerStateName, "Idle", StringComparison.OrdinalIgnoreCase)
                           && !_machineState.FeedHold;
        items.Add(new FirmwarePreFlightItem(
            "machine_idle",
            "기계 상태 (Idle)",
            machineIdle,
            machineIdle ? "Idle" : $"Idle 상태가 아닙니다 ({controllerStateName ?? "Unknown"})"));

        // 4. Spindle off
        bool spindleOff = _machineState.SpindleState == SpindleState.Off;
        items.Add(new FirmwarePreFlightItem(
            "spindle",
            "스핀들 정지",
            spindleOff,
            spindleOff ? "Off" : $"스핀들 회전 중 ({_machineState.SpindleState})"));

        // 5. Coolant off
        bool coolantOff = _machineState.CoolantState == CoolantState.Off;
        items.Add(new FirmwarePreFlightItem(
            "coolant",
            "쿨런트 정지",
            coolantOff,
            coolantOff ? "Off" : $"쿨런트 활성 ({_machineState.CoolantState})"));

        // 6. Controller OTA status Idle (or RolledBack)
        bool otaIdle = otaStatus is not null &&
                       otaStatus.State is FirmwareOtaState.Idle or FirmwareOtaState.RolledBack;
        items.Add(new FirmwarePreFlightItem(
            "ota_state",
            "컨트롤러 OTA 상태",
            otaIdle,
            otaStatus is null
                ? "OTA 상태 미조회"
                : otaIdle ? otaStatus.State.ToString() : $"진행 불가 상태 ({otaStatus.State})"));

        // 7. Package integrity
        bool pkgOk = package is not null &&
                     package.AppBinSizeBytes > 0 &&
                     package.AppBinSizeBytes == package.Manifest.AppBin.SizeBytes &&
                     string.Equals(package.AppBinSha256, package.Manifest.AppBin.Sha256, StringComparison.OrdinalIgnoreCase);
        items.Add(new FirmwarePreFlightItem(
            "package",
            "패키지 무결성 (SHA-256)",
            pkgOk,
            pkgOk ? $"v{package!.Manifest.Version} 검증 완료" : "검증된 펌웨어 패키지가 없습니다."));

        // 8. Hardware / version compatibility
        bool compatOk = false;
        string compatDetail = "식별 정보 또는 패키지 없음";
        if (identity is not null && package is not null)
        {
            var status = FirmwareCompatibilityEvaluator.EvaluateRelease(
                identity,
                package.Manifest,
                _appVersion,
                [],
                _options,
                includeBlocked: true);
            compatOk = status is FirmwareCheckStatus.UpdateAvailable or FirmwareCheckStatus.UpToDate;
            compatDetail = compatOk
                ? $"{identity.BoardId} / {identity.Mcu} (SLOT {identity.SlotSizeBytes:N0} B)"
                : status switch
                {
                    FirmwareCheckStatus.OtaNotSupported => "OTA 미지원 펌웨어 (USB/SWD 복구 필요)",
                    FirmwareCheckStatus.RequiresAppUpdate => $"제어기 앱 v{package.Manifest.MinAppVersion} 이상 필요",
                    _ => "하드웨어/슬롯 크기 호환성 불일치"
                };
        }
        items.Add(new FirmwarePreFlightItem("compatibility", "하드웨어 호환성", compatOk, compatDetail));

        // 9. Local PC NVS backup verified
        bool backupOk = backup is not null && backup.IsVerified && backup.FileHashes.Count >= 4;
        items.Add(new FirmwarePreFlightItem(
            "nvs_backup",
            "PC NVS 백업 완료",
            backupOk,
            backupOk ? backup!.SnapshotId : "플래싱 전 PC NVS 백업($$, $#, $N, $I+)이 필수입니다."));

        var firstFail = items.FirstOrDefault(i => !i.Passed);
        return new FirmwarePreFlightResult(
            firstFail is null,
            items,
            firstFail is null ? null : $"{firstFail.Label}: {firstFail.Detail}");
    }
}
