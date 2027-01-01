# 조작반(GrblPilot) 펌웨어 업데이트 설계서 (Fail-Safe)

> 대상 저장소: `GrblPilot` (`cnc-control-panel`)  
> 연계 문서(펌웨어 측): [`firmware-ota-update-design.md`](file:///C:/Work/%5BCNC_Project%5D/GrblHAL%20Board%20Project/docs/firmware/firmware-ota-update-design.md)  
> 작성일: 2026-12-29

---

## 1. 설계 원칙 — 조작반 앱보다 훨씬 보수적인 Fail-Safe 구조

펌웨어 오류는 조작반 앱 재시작과 달리 **기계 정지·파손·설정 유실·보드 벽돌**로 직결된다. 따라서 조작반 측 펌웨어 업데이터는 다음 5대 불변 원칙을 강제한다.

1. **이중 NVS 백업 (PC + 컨트롤러 플래시)**: 플래싱 전 `$$`·`$#`·`$N`·`$I+` 스냅샷을 PC에 의무 저장·검증하고, 컨트롤러 내부에서도 부트로더가 전환 직전 NVS 32 KB 전체를 별도 백업 슬롯에 복제·해시 검증한다.
2. **검증 전 확정 금지 (`TRIAL_BOOT` 게이트)**: 재연결만 되었다고 `$OTA:CONFIRM`을 보내지 않는다. 버전 일치·보드 ID·`Idle` 상태·설정 무결성 점검을 모두 통과한 뒤에만 확정한다.
3. **자동 + 수동 롤백 동시 보장**: 검증 실패·재부팅 실패 시 부트로더가 **직전 펌웨어 + 직전 NVS를 함께** 자동 복원하며, 운용자도 UI에서 언제든 `$OTA:ROLLBACK`으로 되돌릴 수 있다.
4. **불량 버전 재시도 차단 (`blockedVersions`)**: 롤백된 펌웨어 버전은 로컬 상태 파일에 차단 기록해, 동일한 불량 빌드가 반복 적용되지 않도록 경고한다.
5. **순수 포터블 유지**: 레지스트리·`%APPDATA%`·관리자 권한 없이 앱 폴더 내부(`updates/firmware/`)만 사용한다.

---

## 2. 현황 요약 (기존 조작반 앱 업데이터 재사용 범위)

| 계층 | 기존 구성요소 | 펌웨어 업데이트 시 방침 |
|------|---------------|-------------------------|
| `GrblPilot.Core/Updates` | `UpdateModels.cs`, `UpdateInterfaces.cs`, `MachineUpdateGuard.cs` | 그대로 유지, 옆에 `FirmwareUpdateModels.cs` 등 신규 추가 |
| `GrblPilot.Infrastructure/Updates` | `GitHubUpdateService.cs`, `UpdateBackupStore.cs` | 앱 전용 유지, SHA-256/HTTP/백업 유틸만 공유 |
| `GrblPilot.UI/Features/Updates` | `UpdatesViewModel.cs` | 앱 카드 유지, `FirmwareUpdatesViewModel` 추가 |
| `GrblPilot.App/Features/Updates` | `UpdatesView.xaml` | 앱/펌웨어 2개 독립 카드로 분리 |
| `GrblPilot.Updater` | `Program.cs` | 앱 바이너리 교체 전용으로 무변경 |

---

## 3. 설정 및 포터블 저장 구조

### 3.1 `appsettings.json` (`FirmwareUpdates` 절 신설)

```json
{
  "FirmwareUpdates": {
    "Enabled": true,
    "CheckOnStartup": false,
    "GitHubOwner": "dahae2077",
    "GitHubRepo": "cnc-controller-6x",
    "ExpectedBoardId": "cnc-controller-6x",
    "ExpectedMcu": "stm32h743",
    "RequestTimeoutSeconds": 15,
    "ChunkSizeBytes": 512,
    "MaxChunkRetries": 5,
    "ChunkAckTimeoutMs": 3000,
    "ReconnectTimeoutSeconds": 25,
    "PostBootStabilizeMs": 2000,
    "RequireExplicitNvsMigrationApproval": true,
    "MaxSettingsBackups": 10
  }
}
```

### 3.2 로컬 디렉터리 배치 (`<앱 루트>/updates/firmware/`)

```text
<앱 루트>/updates/firmware/
├── downloads/                          # 검증 완료 전/후 릴리즈 에셋
│   ├── manifest.json
│   ├── firmware-app.bin                # OTA용 (0x08020000 링크, <= 512 KB)
│   ├── firmware-factory.bin            # SWD/공장 초기 복구용 통합 이미지
│   └── *.sha256
├── settings-backup/                    # [의무] 플래싱 전 PC 백업 스냅샷
│   └── 20261229-231500_v1.0.0_to_v1.1.0/
│       ├── settings.txt                # $$ 전체 파라미터
│       ├── offsets.txt                 # $# (G54~G59, G28, G30, G92, TLO)
│       ├── startup.txt                 # $N 시작 블록
│       ├── build_info.txt              # $I+ 식별 정보
│       ├── nvs_raw.bin                 # (선택) $OTA:NVS_DUMP 원본 32 KB 바이너리
│       └── manifest.json               # 각 파일 SHA-256 + 버전 메타데이터
└── state.json                          # 마지막 확인, 이력, blockedVersions
```

---

## 4. Core 계층 설계 (`GrblPilot.Core/Updates/`)

### 4.1 핵심 모델 (`FirmwareUpdateModels.cs`)

- **`FirmwareBoardIdentity`** (`$I+` 파싱)
  - `BoardName`, `BoardId`, `Mcu`, `HwRevision`, `FirmwareVersion`, `GrblBuild`, `OtaProtocolVersion`, `SlotSizeBytes`
- **`FirmwareOtaStatus`** (`$OTA:STATUS` 파싱)
  - `State`: `Idle` / `Staged` / `BackingUp` / `Applying` / `TrialBoot` / `RolledBack`
  - `ActiveVersion`, `ActiveSha256`
  - `BackupVersion`, `BackupSha256`, `HasValidBackup`
  - `HasValidNvsBackup`
  - `LastRollbackReason` (코드 + 설명)
  - `BootAttemptsRemaining`
- **`FirmwareReleaseManifest`** (`manifest.json`)
  - `Version`, `BoardId`, `Mcu`, `MinHwRevision`, `MinAppVersion`, `MinOtaProtocolVersion`
  - `AppBin`: `{ Name, SizeBytes, Sha256 }`
  - `Uf2`: `{ Name, SizeBytes, Sha256 }`
  - `BreakingNvsChange` (`bool`), `Notes`
- **`FirmwareNvsSnapshot`**: PC에 저장된 `$$`/`$#`/`$N`/`$I+`(+ 선택 `nvs_raw.bin`) 및 무결성 해시
- **`FirmwareNvsDiff`**: 업데이트 전/후 변경·누락·초기화된 파라미터 목록
- **`FirmwareCheckStatus`**: `UpToDate`, `UpdateAvailable`, `BlockedVersion`, `IncompatibleHardware`, `RequiresAppUpdate`, `NotConnected`, `OtaNotSupported`, `Failed`
- **`FirmwareTransferPhase`**: `PreFlightCheck` → `BackingUpNvs` → `EnteringOta` → `Transferring` → `VerifyingStaging` → `BackingUpActiveAndNvs` → `Applying` → `Rebooting` → `Reconnecting` → `VerifyingTrialBoot` → `Confirming` → `ComparingNvs` → `Completed` / `RollingBack` / `RolledBack` / `Failed`

### 4.2 서비스 계약

```csharp
public interface IFirmwareUpdateService
{
    Task<FirmwareCheckResult> CheckForUpdatesAsync(bool includeBlocked = false, CancellationToken ct = default);
    Task<FirmwareStagedPackage> DownloadAndVerifyAsync(
        FirmwareReleaseManifest manifest,
        IProgress<double>? progress = null,
        CancellationToken ct = default);

    /// <summary>컨트롤러의 현재 OTA 상태, 백업 슬롯 유효성, 직전 롤백 이력 조회.</summary>
    Task<FirmwareOtaStatus> QueryOtaStatusAsync(CancellationToken ct = default);

    /// <summary>PC 측 의무 NVS 백업($$, $#, $N, $I+, 선택 Raw NVS) + SHA-256 매니페스트 저장.</summary>
    Task<FirmwareNvsSnapshot> BackupNvsToLocalAsync(string targetVersion, CancellationToken ct = default);

    /// <summary>전송 → 부트로더 백업/적용 → 시험 부팅 검증 → 확정(실패 시 롤백).</summary>
    Task<FirmwareFlashResult> FlashWithFailSafeAsync(
        FirmwareStagedPackage package,
        FirmwareNvsSnapshot preFlashBackup,
        IProgress<FirmwareTransferProgress>? progress = null,
        CancellationToken ct = default);

    /// <summary>컨트롤러 내부 Backup 슬롯 + NVS Backup을 복원하도록 $OTA:ROLLBACK 실행.</summary>
    Task<FirmwareRollbackResult> RollbackOnControllerAsync(
        IProgress<FirmwareTransferProgress>? progress = null,
        CancellationToken ct = default);

    /// <summary>PC 백업에서 선택적으로 $$, $#, $N 파라미터 복원.</summary>
    Task<FirmwareNvsRestoreResult> RestoreNvsFromLocalAsync(
        FirmwareNvsSnapshot snapshot,
        bool restoreSettings = true,
        bool restoreOffsets = true,
        bool restoreStartup = true,
        CancellationToken ct = default);
}
```

### 4.3 호환성 3단계 판정 (`Compatible` / `Degraded` / `Incompatible`)

단순히 버전 숫자와 "일부 기능 불가" 문구로 때우지 않고, `$I+`의 `PROTO`/`OTA`/`CAPS`를 기준으로 **3단계 + 즉각적인 행동 버튼**으로 분류한다.

1. **`Incompatible` (비호환 — 모션/가공 전면 차단, 유지보수 모드)**:
   - `BOARD`/`MCU` 불일치, `PROTO`가 앱의 지원 범위(`minSupportedProto`..`maxSupportedProto`) 밖, 또는 슬롯 크기 초과.
   - 펌웨어가 구형이면 `[지금 펌웨어 업데이트]`, 앱이 구형이면 `[조작반 업데이트]` 단일 버튼을 노출.
2. **`Degraded` (부분 호환 — 기본 가공 허용, 미지원 기능만 개별 잠금)**:
   - `PROTO`는 호환되지만 선택 `CAPS` 플래그가 없거나 `OTA` 버전이 낮음.
   - 상단 배너에 `[지금 펌웨어 업데이트]` 버튼을 두고, 잠긴 기능 버튼 자체에 자물쇠 아이콘 + *"펌웨어 vX.Y 이상 필요 — 업데이트하면 열림"* 툴팁/클릭 이동을 제공.
3. **`Compatible` (완전 호환)**: 모든 기능 정상 활성, 경고 없음.

**업데이트 시 사전 경고**: 조작반 앱 업데이트 적용 전에, 새 앱의 `minCompatibleFirmwareVersion`이 현재 연결된 펌웨어보다 높으면 *"앱 업데이트 후 펌웨어도 함께 올려야 합니다"* 경고를 먼저 표시한다.

**OTA 업데이트 가능 여부 추가 규칙**:
- `OtaProtocolVersion == 0` → `OtaNotSupported` (USB/SWD 복구 안내)
- `appVersion < manifest.MinAppVersion` → `RequiresAppUpdate`
- `state.BlockedVersions`에 포함 → `BlockedVersion` (경고 후 수동 재시도만 허용)
- `manifest.Version > device.FirmwareVersion` → `UpdateAvailable`, 그 외 `UpToDate`

---

## 5. 사전 안전 가드 (Pre-Flight Hard Gate)

하나라도 실패하면 `적용` 버튼은 비활성화되며 코드 계층에서도 실행을 거부한다.

| 점검 항목 | 차단 조건 |
|-----------|-----------|
| 연결 상태 | 컨트롤러 미연결 또는 통신 불안정 |
| 작업 상태 | `JobState`가 `Running` / `Paused` / `AwaitingToolChange` |
| 기계 상태 | `Idle` 외 모든 상태(`Run`/`Hold`/`Jog`/`Home`/`Alarm`/`Door`) |
| 스핀들 | `SpindleState != Off` |
| 쿨런트 | Flood/Mist 활성 |
| PC NVS 백업 | `$$`, `$#`, `$N`, `$I+` 저장 또는 매니페스트 해시 검증 실패 |
| 컨트롤러 상태 | `$OTA:STATUS`가 `Idle`이 아님(`TrialBoot` 미확정 상태 포함) |
| 패키지 무결성 | `firmware-app.bin` 크기/SHA-256 검증 실패 |
| 호환성 | `BoardId`/`Mcu`/`SlotSize`/`MinAppVersion` 불일치 |

---

## 6. Fail-Safe 업데이트 실행 시퀀스

```mermaid
sequenceDiagram
    participant U as 운용자/UI
    participant App as GrblPilot
    participant FW as grblHAL (Active)
    participant BL as Bootloader (64KB)

    U->>App: 펌웨어 업데이트 적용 확인
    App->>App: Pre-Flight 가드 + 패키지 SHA-256 재검증
    App->>FW: $I+ / $OTA:STATUS
    FW-->>App: 보드/버전/슬롯/Idle 확인
    App->>FW: $$, $#, $N, ($OTA:NVS_DUMP)
    FW-->>App: 현재 설정 전체 응답
    App->>App: PC 백업 저장 및 SHA-256 검증 (실패 시 중단)

    App->>FW: $OTA:BEGIN <size> <sha256> <ver>
    FW-->>App: ok OTA <max_chunk> <slot_size>
    loop 청크 단위 (Base64 + CRC32, 최대 5회 재시도)
        App->>FW: $OTA:DATA <seq> <crc32> <base64>
        FW-->>App: ok <seq>
    end
    App->>FW: $OTA:END
    FW-->>App: ok VERIFIED (Staging SHA-256 통과)

    App->>FW: $OTA:APPLY
    FW-->>App: ok REBOOTING
    FW->>BL: 리셋 (state = BACKING_UP_AND_APPLY)
    Note over BL: 1) Active → Backup 복사 & SHA-256 검증<br/>2) NVS Primary → NVS Backup 복사 & SHA-256 검증<br/>3) Staging → Active 복사 & SHA-256 검증<br/>4) state = TRIAL_BOOT, watchdog(8s) 시작

    BL-->>App: 신규 펌웨어 부팅 → 재연결 (최대 25초)
    App->>App: 2초 안정화 대기
    App->>FW: $I+, ?, $$, $#, $N, $OTA:STATUS
    alt 모든 검증 통과
        App->>FW: $OTA:CONFIRM
        FW-->>App: ok CONFIRMED (state = IDLE)
        App-->>U: 업데이트 성공 + NVS Diff 요약
    else 버전/보드/상태 불일치 또는 알람 루프
        App->>FW: $OTA:ROLLBACK (미연결 시 부트로더 워치독이 자동 롤백)
        Note over BL: Backup → Active & NVS Backup → NVS Primary 복원
        App->>App: blockedVersions에 불량 버전 기록
        App-->>U: 자동 롤백 완료 보고 + PC 백업 경로 안내
    end
```

### 6.1 시험 부팅(`TRIAL_BOOT`) 확정 게이트 기준

재연결 후 아래 **모든 항목**을 통과해야만 `$OTA:CONFIRM`을 전송한다.

1. `$I+` 응답의 `BoardId`·`Mcu`·`FirmwareVersion`이 목표 릴리즈와 정확히 일치
2. `2초` 안정화 대기 동안 크래시·재부팅·통신 끊김 없음
3. `?` 상태가 `Idle` (예상치 못한 `Alarm` 지속 없음)
4. `$$` 설정 조회가 정상 완료됨
5. `breakingNvsChange == false`인 경우 핵심 안전 파라미터(축 스텝/mm, 최대 속도, 가속도, 소프트 리밋)가 사전 백업과 일치하거나 변경 시 운용자 명시 승인 완료

### 6.2 `TRIAL_BOOT` 실패 시 동작

- **즉시 `$OTA:CONFIRM` 거부** → 불량 버전을 `state.json`의 `blockedVersions`에 추가.
- 통신 가능 시 **`$OTA:ROLLBACK` 즉시 전송** → 부트로더가 `Backup` + `NVS Backup` 복원.
- 통신 불가/크래시 시 **부트로더 워치독 + 3회 부팅 실패 카운터**가 PC 개입 없이 자동 롤백.
- 롤백 후 재연결되면 `$OTA:STATUS`에서 `RolledBack` 사유를 읽어 UI에 표시하고, 이전 버전과 설정이 복원됐는지 검증한다.

---

## 7. NVS Diff 및 수동 복원 UX

업데이트 성공(또는 롤백) 직후 조작반은 PC 백업(`settings.txt`, `offsets.txt`, `startup.txt`)과 현재 제어기(컨트롤러) 값을 비교한다.

- 변경된 파라미터가 있으면 **`NVS Diff` 표**(`파라미터 | 이전 값 | 현재 값`)로 강조 표시한다.
- **`PC 백업에서 선택 복원`** 기능을 제공해 `$$`(기계 설정), `$#`(좌표계/오프셋), `$N`(시작 블록)을 개별 체크해 복원할 수 있게 한다.
- 복원 전에는 반드시 `Idle`·스핀들 정지 상태를 재확인하고, 복원 후 재조회해 적용 여부를 검증한다.

---

## 8. UI 설계 (`UpdatesView.xaml` — 펌웨어 카드)

`AutomationId` 접두사: `FirmwareUpdates_*`

- **현재 상태 요약**: 보드 ID, 현재 펌웨어 버전, `OTA Status` 배지(`Idle` / `TrialBoot` / `RolledBack`), 컨트롤러 내부 백업 슬롯 상태(`백업: v1.0.0 ✓`, `NVS 백업: ✓`)
- **최신 릴리즈 영역**: 최신 버전, 호환성 배지, `Breaking NVS Change` 경고 배지, 릴리즈 노트
- **사전 점검 체크리스트**: 연결됨 / Idle / 스핀들 Off / 패키지 검증 / PC NVS 백업 완료
- **버튼**:
  - `최신 펌웨어 확인`
  - `다운로드 및 검증`
  - `NVS 백업만 실행`
  - `펌웨어 업데이트 적용` (체크리스트 전체 통과 시만 활성)
  - `직전 펌웨어+설정으로 롤백` (`HasValidBackup == true`일 때 활성)
  - `PC 설정 백업 폴더 열기`
  - `USB UF2 긴급 복구 안내`
- **전송 중 잠금**: 단계 텍스트 + 진행률 바 + 전원 차단 금지 경고 배너 + **앱 종료/창 닫기 확인 차단**

---

## 9. 구현 단계 및 테스트 계획

| 단계 | 내용 | 검증 |
|------|------|------|
| 1 | Core 모델/계약 + `FirmwareUpdateGuard` + `FirmwareNvsDiff` | UnitTests (호환성 매트릭스, 차단 버전, 가드) |
| 2 | `GitHubFirmwareUpdateService` + `FirmwareNvsBackupStore` | UnitTests (해시 불일치 삭제, 백업 실패 시 플래싱 하드 차단) |
| 3 | `StreamOtaFirmwareTransport` + Simulator 3슬롯/NVS/롤백 모사 | IntegrationTests (정상 확정, 청크 재시도, 해시 오류, `TRIAL_BOOT` 실패 시 자동 롤백, 수동 `$OTA:ROLLBACK`) |
| 4 | `FirmwareUpdatesViewModel` + `UpdatesView.xaml` + Diff/복원 UI | UITests (시뮬레이터 실통신 E2E, `AutomationId` 감사) |
| 5 | 실기 STM32H743 (`weact_mini_h743_6axis`) 검증 (의도적 불량 이미지·전원 차단·NVS 손상 후 자동 롤백 확인) | RealMachineTests (승인 하에 실행) |

---

## 10. 교차 호환성 자동 감지 (저장소 2개 유지 전제)

저장소는 라이선스(`GPLv3` vs `BSD-3`)·빌드 도구체인·릴리즈 주기 분리를 위해 **2개(`cnc-controller-6x`, `cnc-control-panel`)로 유지**하고, 프로토콜 깨짐은 아래 4중 장치로 자동 감지한다.

1. **단일 원본 명세서 SHA-256 대조**: `cnc-controller-6x/docs/firmware/ota_protocol_spec.md`를 원본으로 두고 `GrblPilot/agent/specs/ota_protocol_spec.md`와 해시 일치 확인.
2. **공통 골든 계약 테스트**: `ota_protocol_spec.md` 6절의 골든 벡터(`"1234"` CRC32 `9be3e0a3`, `"123456789"` CRC32/SHA-256, `$I+`, `$OTA:STATUS`, `manifest.json`)를 양쪽 단위 테스트(`ctest` / `xUnit`)에 고정.
3. **시뮬레이터 역할 분리 + 교차 스모크 테스트**: 평소 UI/E2E/장애 주입은 `GrblPilot.Simulator`, 릴리즈 전 프로토콜 계약 확인은 `cnc-controller-6x/simulator` 실제 바이너리(TCP `:8887`) 연동.
4. **런타임·CI 하드 게이트**: 펌웨어 `release.yml`(512 KB 크기·`manifest.json` 검증) + 조작반 `$I+` `PROTO`/`OTA`/`CAPS` 3단계 판정(`Compatible` / `Degraded` / `Incompatible`).

---

## 11. 다음 세션 구현 착수 체크리스트 (조작반 측)

다음 세션 시작 시 아래 파일만 읽고 바로 **1단계부터** 구현한다.

- 계약 명세: [`agent/specs/ota_protocol_spec.md`](file:///C:/Work/%5BCNC_Project%5D/GrblHAL%20Pilot/agent/specs/ota_protocol_spec.md) (`spec_version: 1.1.0`)
- 구현 순서:
  1. `GrblPilot.Core/Updates/`: `FirmwareUpdateModels.cs`, `FirmwareUpdateInterfaces.cs`, `FirmwareCompatibilityEvaluator.cs`, `FirmwareUpdateGuard.cs`, `FirmwareNvsDiff.cs`, `Crc32.cs`
  2. `GrblPilot.Infrastructure/Updates/`: `GitHubFirmwareUpdateService.cs`, `FirmwareNvsBackupStore.cs`, `StreamOtaFirmwareTransport.cs`
  3. `GrblPilot.Simulator/`: `$I+` 확장 및 `$OTA:*` 모사(CRC 오류·해시 실패·`TRIAL_BOOT` 실패·롤백 장애 주입 포함)
  4. `GrblPilot.UI/Features/Updates/` + `GrblPilot.App/Features/Updates/`: `FirmwareUpdatesViewModel.cs`, `UpdatesView.xaml` 펌웨어 카드, `appsettings.json` `FirmwareUpdates` 절
  5. `Tests/`: UnitTests(골든 벡터 포함) → IntegrationTests → UITests

---

## 12. 미결 결정 사항

- `cnc-controller-6x` `manifest.json`의 `BoardId` 다중 보드 확장 규칙 확정
- `$OTA:NVS_DUMP` (PC로 32 KB Raw NVS 백업)를 1차 릴리즈에 포함할지 여부 (텍스트 `$$`/`$#`/`$N` 백업은 1차 필수)
- 릴리즈 서명 강화 시점 (1차: HTTPS + SHA-256, 추후 Ed25519 서명 검증 추가)
