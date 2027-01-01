/*
 * GrblAlarmPolicy.cs - part of GrblPilot Core library
 *
 * Defines operator-facing alarm titles and recommended recovery action visibility
 * according to the Aurora Focus alarm overlay specification (Section 6.3).
 */

namespace GrblPilot.Core.Grbl;

/// <summary>Recovery actions offered by the alarm overlay modal.</summary>
public enum AlarmRecoveryAction
{
    None = 0,
    SoftReset,
    Unlock,
    Home,
}

/// <summary>Button visibility and hierarchy for a single Grbl/grblHAL alarm code.</summary>
public sealed record AlarmOverlaySpec(
    int Code,
    string Title,
    string Description,
    AlarmRecoveryAction PrimaryAction,
    bool ShowSoftReset,
    bool ShowUnlock,
    bool ShowHome,
    bool RequiresEStopRelease = false,
    bool MentionsDoorOpen = false);

/// <summary>Maps alarm codes to Aurora Focus overlay specs (Section 6.3).</summary>
public static class GrblAlarmPolicy
{
    public static AlarmOverlaySpec GetSpec(int code) => code switch
    {
        1 => new(1, "하드 리미트 감지", "축이 리미트 스위치에 닿았습니다.\n잠금해제 후 반대 방향으로 이동하거나 호밍하세요.",
            AlarmRecoveryAction.Unlock, ShowSoftReset: true, ShowUnlock: true, ShowHome: true),

        2 => new(2, "작업 범위 초과", "이동 목표가 설정된 소프트 리미트 범위를 벗어났습니다.\n잠금해제 후 위치를 확인하세요.",
            AlarmRecoveryAction.Unlock, ShowSoftReset: false, ShowUnlock: true, ShowHome: false),

        3 => new(3, "이동 중 강제 중단", "이동 중 리셋되어 현재 위치를 신뢰할 수 없습니다.\n호밍을 실행하여 원점을 다시 맞추세요.",
            AlarmRecoveryAction.Home, ShowSoftReset: false, ShowUnlock: true, ShowHome: true),

        4 => new(4, "프로브 초기 접촉", "프로브 이동을 시작하기 전에 이미 접촉 상태였습니다.\n프로브 접촉을 해제한 뒤 잠금해제하세요.",
            AlarmRecoveryAction.Unlock, ShowSoftReset: false, ShowUnlock: true, ShowHome: false),

        5 => new(5, "프로브 미감지", "지정된 이동 거리 안에서 프로브가 닿지 않았습니다.\n잠금해제 후 수동으로 위치를 조정하세요.",
            AlarmRecoveryAction.Unlock, ShowSoftReset: false, ShowUnlock: true, ShowHome: false),

        6 => new(6, "호밍 중단됨", "호밍 진행 중 명령이 중단되었습니다.\n주변을 확인한 뒤 다시 호밍하세요.",
            AlarmRecoveryAction.Home, ShowSoftReset: false, ShowUnlock: true, ShowHome: true),

        7 => new(7, "도어 열림", "안전 도어가 열려 있습니다.\n도어를 닫은 뒤 다시 호밍하세요.",
            AlarmRecoveryAction.Home, ShowSoftReset: false, ShowUnlock: true, ShowHome: true, MentionsDoorOpen: true),

        8 => new(8, "호밍 스위치 미해제", "스위치에서 충분히 물러나지 못했습니다.\n끼임이나 배선을 확인한 뒤 다시 호밍하세요.",
            AlarmRecoveryAction.Home, ShowSoftReset: true, ShowUnlock: true, ShowHome: true),

        9 => new(9, "리미트 스위치 미감지", "호밍 중 리미트 스위치를 찾지 못했습니다.\n스위치 상태를 확인한 뒤 다시 호밍하세요.",
            AlarmRecoveryAction.Home, ShowSoftReset: false, ShowUnlock: true, ShowHome: true),

        10 => new(10, "비상 정지", "비상 정지 스위치가 눌려 있습니다.\n물리 스위치를 해제한 뒤 잠금해제하세요.",
            AlarmRecoveryAction.Unlock, ShowSoftReset: true, ShowUnlock: true, ShowHome: true, RequiresEStopRelease: true),

        11 => new(11, "호밍 필요", "장비 시작 후 원점 복귀가 필요합니다.\n호밍을 실행해 주세요.",
            AlarmRecoveryAction.Home, ShowSoftReset: false, ShowUnlock: true, ShowHome: true),

        12 => new(12, "리미트 스위치 눌림", "리미트 스위치가 눌려 있는 상태입니다.\n잠금해제 후 반대 방향으로 이탈하세요.",
            AlarmRecoveryAction.Unlock, ShowSoftReset: true, ShowUnlock: true, ShowHome: true),

        13 => new(13, "프로브 보호 작동", "프로브 보호 기능이 작동했습니다.\n접촉을 해제한 뒤 잠금해제하세요.",
            AlarmRecoveryAction.Unlock, ShowSoftReset: false, ShowUnlock: true, ShowHome: false),

        14 => new(14, "스핀들 속도 이상", "스핀들이 목표 속도에 도달하지 못했습니다.\n인버터 및 과부하 상태를 확인하세요.",
            AlarmRecoveryAction.SoftReset, ShowSoftReset: true, ShowUnlock: true, ShowHome: false),

        _ => new(code, "알 수 없는 알람", "장비 알람이 발생했습니다.\n주변을 확인한 뒤 복구 동작을 선택하세요.",
            AlarmRecoveryAction.SoftReset, ShowSoftReset: true, ShowUnlock: true, ShowHome: true),
    };
}
