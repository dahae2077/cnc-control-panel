# GrblPilot 프로젝트 현황 (스냅샷)

> **⚠️ 2026-10-05 — 이 스냅샷은 WPF 이행 이전의 기록이다.** 아래 본문은 Avalonia 헤드 기준이며,
> 그 헤드는 삭제됐다(`GrblPilot.Avalonia.App`·`GrblPilot.E2ETests`·`GrblPilot.ViewerHarness`).
> 현재 상태는 맨 위의 "WPF 이행 결과" 절과
> [`wpf-migration-design.md`](wpf-migration-design.md)·[`wpf-migration-file-map.md`](wpf-migration-file-map.md)를 본다.
> **기준 리비전**: `7adaf7c` (업스트림 2.0.47) + 이번 세션 커밋 50 건
> **스냅샷 일자**: 2026-09-30
> **워크스페이스**: `C:\SynologyDrive\Work\ioSenderMod`
> **검증 환경**: .NET SDK (net9.0), Windows/amd64

이 문서는 작업 재개 지점을 파악하기 위한 **현재 상태 기록**이다. 설계는
[`architecture-redesign.md`](architecture-redesign.md)를, 규칙은 루트 `AGENTS.md`를 참고한다.

---

## WPF 이행 결과 (2026-10-05)

Avalonia 헤드를 WPF(.NET 10)로 이식하고 Avalonia 코드를 전부 삭제했다.

| 항목 | 상태 |
|------|------|
| `GrblPilot.slnx` (v3.0) 빌드 | ✅ **오류 0 / 경고 0** (Avalonia 패키지 0건 — 헤드의 `NU1903` 경고도 함께 소멸) |
| `GrblPilot.Core.Tests` | ✅ **481 / 481** |
| `GrblPilot.IntegrationTests` | ✅ **247 통과 / 0 실패 / 1 skip** (UI 프레임워크 무의존 순수 테스트) |
| `GrblPilot.UITests` | ✅ **118 통과 / 0 실패** — 실기 경로(in-process 시뮬레이터 + 실제 TCP + 실제 창) |
| 바인딩 경고 | ✅ **0건** — 모든 시나리오가 `PresentationTraceSources` 수집기로 자기 실행의 경고 0을 단언 |
| `GrblPilot.Wpf.ViewerHarness` | ✅ 뷰어 단독 FPS 실측: 5만 줄(세그먼트 50,002)에서 **평균 45~51 / 최소 15~23 / 마지막 49~59 FPS** |
| AutomationId 감사 | ✅ 누르거나 입력할 수 있는 컨트롤 전부 ID 보유(`surface-ids`), 활성 버튼 전부 배선(`surface-wired`) |
| 결함 D1 | ✅ 해결 — 라디오 그룹이 TwoWay 바인딩으로 설정을 되돌리던 결함(설정 탭을 열면 테마가 Light). 표시 전용 + 커맨드로 수정, 감사 `surface-radios`·가드 `boot-theme`로 고정 |
| 미이식 계약 | ✅ 없음 — 뷰어 렌더러 계약(스트라이드·장식·작업 영역)은 `UITests/Rendering` 8건, 공구교환 M6(D-6·D-7)는 `ToolChangeUiTests` 2건이 덮는다 |
| 밀링 마법사 | ✅ 추가(2026-10-07) — **간이 CAM**: 면치기·사각 포켓·원형 포켓(구멍)을 G코드로 만들어 **작업에 적재**한다. 스트리밍은 잡 러너 한 곳이 담당하므로 마법사는 아무것도 전송하지 않는다(실행은 메인 화면의 사이클 시작). 좌측 레일 탭 `shell.tab.milling`, Core 생성기 `IMillingProgramGenerator`(순수 — 단위 18건), VM 통합 6건, UI 시나리오 3건(`MillingWizardUiTests`) + 표면 감사가 새 탭을 자동으로 덮는다 |
---

## 0. 한눈에 보기 (Avalonia 헤드 시절 기록)

| 항목 | 상태 |
|------|------|
| `GrblPilot.slnx` (v3.0) 빌드 | ✅ **오류 0 / 경고 0** (전체 재빌드 기준 — `--no-incremental`, §13) |
| `ioSender/ioSender.slnx` (레거시) 빌드 | ✅ **오류 0** |
| `ioSender XL/ioSender XL.slnx` (레거시 XL) 빌드 | ✅ **오류 0** (수정 전 컴파일 불가였음) |
| `GrblPilot.Core.Tests` | ✅ **414 / 414 통과** (2026-10-04 갱신) |
| `GrblPilot.IntegrationTests` | ✅ **299 통과 / 0 실패 / 1 skip** (300) |
| `GrblPilot.E2ETests` | ✅ **30 / 30 통과** (실기 경로: in-process 시뮬레이터 + 실제 TCP, §15) |
| `GrblSimulator.Tests` | ✅ **97 / 97 통과** |
| 전체 테스트 | ✅ **840 통과 / 0 실패 / 1 skip** (2026-10-04) |
| 디버그 시스템 | ✅ 실패 시 스크린샷·통합 로그·VM 상태 번들 자동 생성 (§15.4) |
| Avalonia 앱(`GrblPilot.Avalonia.App`) | ✅ 기동 정상, 런타임 바인딩 오류 **0건**(데이터가 흐르는 상태에서도 — §18) |
| 바인딩 정합성 (View ↔ ViewModel) | ✅ 미해결 바인딩 경로 **0건** (수정 전 30건) |
| 워킹트리 | ✅ **수정·삭제 잔여 0건** (모두 커밋됨) |
| 500줄 초과 파일 | ✅ **0개** (감사 시작 시 3개) |
| 고아(미사용) 뷰 | ✅ **14개 → 0개** (§3.1 — 스텝 교정 마법사는 구현·배선 완료, Trinamic·PID 튜너는 삭제, SD·`$PWD` 업로드 표면도 제거) |
| 잡 실행(스트리밍) | ✅ **실제로 Grbl에 전송** (수정 전 상태만 변경) |
| UI 헤드 | ✅ **Avalonia 단일** (WPF 헤드 제거 — §2.7) |
| 지역화 | ✅ 리소스 사전 기반, **재시작 없이 전환**(ko-KR/en-US) |

---

## 1. 솔루션 구조

| 솔루션 | 프로젝트 수 | 진입 앱 | 상태 |
|--------|------------|---------|------|
| `GrblPilot.slnx` (v3.0 재작성) | 7 | `GrblPilot.Avalonia.App` | 주 개발 대상 |
| `ioSender/ioSender.slnx` (v2.0 레거시) | 12 | `ioSender/ioSender/ioSender.csproj` | 유지보수 |
| `ioSender XL/ioSender XL.slnx` (레거시 XL) | 12 | `ioSender XL/ioSender XL.csproj` | 유지보수 |

```
GrblPilot.Avalonia.App (Avalonia)
        └─ GrblPilot.UI ──┐
                         ├─ GrblPilot.Core            (net9.0, 순수 .NET)
        GrblPilot.Infrastructure ─┘
```

`GrblPilot.UI/Services/`의 프레임워크 비의존 계약과 Avalonia 구현:

| 계약 | Avalonia 구현 | 용도 |
|------|--------------|------|
| `IWindowService` | `WindowService` | 다이얼로그/창 표시, 앱 종료 |
| `IClosableDialog` | — | 창이 스스로 닫기를 요청 |
| `IThemeService` | `ThemeService` | 라이트/다크 런타임 전환 |
| `IUrlService` | `UrlService` | 외부 링크 열기 |
| `ILocalizationService` | `LocalizationService` | 리소스 사전 교체로 언어 즉시 전환 |
| (`NullWindowService`) | — | 호스트 미등록 시 안전한 기본값 |

> ⚠️ **미추적 벤더 클론**: `Vector-master`, `toggle-switch-control-master`,
> `websocket-sharp`, `helix-toolkit`, `AForge2.2.5`는 자체 `.git`을 가진 로컬
> 클론이라 커밋에서 제외했다(그대로 add하면 깨진 gitlink가 된다).
> `GrblPilot.Core`가 `Vector-master`를 참조하므로 **새 클론에서는 빌드되지 않는다.**
> 의존성 관리 방식(커밋/submodule/문서화)을 결정해야 한다.

---

## 2. 완료한 작업 (이번 세션)

### 2.1 Avalonia 앱 진단·수정

앱은 기동은 되지만 **사용 불가 수준**이었다. 원인은 View와 ViewModel의 **계약 불일치**.

| 지표 | 수정 전 | 수정 후 |
|------|--------|--------|
| 정적 바인딩 감사 — 없는 바인딩 경로 | 30건 (5개 뷰) | **0건** |
| 런타임 바인딩 오류 (MainWindow 전체 렌더) | 17건 | **0건** |
| `GrblPilot.IntegrationTests` | 46 통과 / 15 실패 | **106 통과 / 0 실패** |

### 2.2 잡 스트리밍 구현 (§가장 큰 공백이었음)

`JobRunner`는 `JobState`만 바꾸고 Grbl로 아무것도 전송하지 않아, Start/Pause/Stop이
실제로 기계를 제어하지 못했다. 이제:

- **stop-and-wait 흐름 제어** — 이전 라인이 승인된 뒤에만 다음 라인을 보내므로
  문자 계수 없이도 컨트롤러 버퍼를 넘치게 하지 않는다.
- 승인 판정은 `ResponseReceived`에서 `ok` / `error:` / `ALARM:`을 직접 분류한다.
  `SendAndWaitAsync`는 응답을 FIFO로 넘겨주므로 `[MSG:]` 같은 비승인 라인에 낚여
  한 줄 일찍 진행할 수 있다.
- `PauseAsync` → FeedHold, `ResumeAsync` → CycleStart, `StopAsync` → SoftReset 전송.
- **이중 전송 버그 수정**: `ResumeAsync`가 새 루프를 시작해 남은 라인을 두 번 보내던 문제.
- **러너 공유**: `IJobRunner`를 Transient → Singleton으로 변경.
  `JobViewModel`과 `GCodeListViewModel`이 서로 다른 러너를 받아 한쪽에서 연 파일을
  다른 쪽에서 실행할 수 없던 문제를 해결.
- `GCodeListViewModel.StartFromHere`가 승인 대기 없이 라인을 밀어넣던 별도 경로를
  제거하고 러너로 위임(전송 표시는 `LineCompleted` 이벤트로 유지).

### 2.3 고아 뷰 정리 (14개 → 3개)

**판정이 세 번 뒤집혔고, 매번 근거를 확인한 뒤 방향을 수정했다.**

| 판정 | 뷰 | 근거 |
|------|----|------|
| **제거** | `CoolantControl`, `FeedControl`, `SpindleControl` | 인라인보다 **기능이 적은 초안**(읽기 전용, 커맨드 없음) |
| **편입(교체)** | `MDIView` | 인라인보다 **풍부** — Cycle Start / Feed Hold 실시간 명령 |
| **편입(다이얼로그)** | `ConnectionView`, `AboutView`, `ErrorsAndAlarmsView`, `LanguageView` | 메뉴에 배선 |
| **흡수 후 제거** | `StatusView`(버퍼 레벨), `JobControl`(파일명·라인·툴), `JobView`(WCS) | 고유 정보만 인라인에 흡수 |

`JobView`는 `StatusViewModel` 전용 20개와 `JobViewModel` 전용 10개를 **한 화면에
동시에 바인딩**하고 있었다. 단일 DataContext로 성립할 수 없으므로, 리팩터링 이전의
모놀리식 `GrblViewModel`을 전제로 작성된 폐기 초안으로 판정했다.

### 2.4 고친 실제 오동작

| 증상 | 원인 | 수정 |
|------|------|------|
| 테마 설정이 **아무 효과 없음** | `OnIsDarkThemeChanged`가 훅 스텁 | `IThemeService`로 런타임 전환 |
| "콘솔 열기(_O)" **미동작** | 커맨드 미배선 | `GcodeAreaTabIndex` + `OpenConsoleCommand` |
| "위키(_W)" **미동작** | 커맨드 미배선 | `IUrlService`로 브라우저 열기 |
| "종료(_E)"가 **앱을 종료하지 않음** | 상태 문자열만 설정하는 커맨드에 연결 | `IWindowService.Shutdown` |
| "되감기" 클릭 시 **파일이 사라짐** | `UnloadFileCommand`에 연결 | `ResetCommand`로 교정 |
| "사용 팁(_T)" **미동작** | 대상 콘텐츠 없음 | 항목 제거 |
| `SerialCommunicationStream.PurgeQueue()` 예외 | 닫힌 포트에서 `DiscardInBuffer()` 호출 | `IsOpen` 가드 |
| Core 테스트 환경 의존 | `"COM1"` 사용 + xUnit 병렬 실행 경합 | 존재할 수 없는 포트명으로 교체 |
| 중앙 서브탭이 **빈 화면** | `DataContext="{Binding Job}"` 스코프 오류 | 스코프 제거 |
| `PositionFormatString`이 **직전 축 문자**로 생성 | `AXS` 파싱에서 `NumAxes`를 `AxisLetters`보다 먼저 대입 | 대입 순서 교정 (리포트된 축 문자가 기본값 접두와 같으면 드러나지 않던 잠재 결함) |
| **DRO 위치가 항상 0** | `ParsePosition(string, Point6D target)`가 **구조체를 값으로** 받아 복사본을 수정. 호출부는 `report.MachinePosition` 같은 프로퍼티를 넘기므로 원본이 0으로 남았다 | `Point6D`를 반환하도록 변경하고 호출부 4곳에서 대입 (C#은 프로퍼티를 `ref`로 넘길 수 없다) |
| **작업 좌표 부호 반대** | `ComputedWorkPosition`이 `Machine + WCO`. Grbl은 `MPos = WPos + WCO`로 보고하므로 `WPos = MPos - WCO` | `Point6D.Subtract` 추가 후 적용 (레거시 `GrblViewModel`과 동일) |
| **컨트롤러 응답이 앱을 중단시킬 수 있음** | `$I`/`$$`/상태 보고 파싱 5곳에서 `int.Parse`/`double.Parse`를 그대로 사용. 서식이 어긋나면 `FormatException`이 전파된다. 특히 포트 기본값 `"COMn:115200,N,8,1"`의 placeholder가 설정에 남아 있으면 **연결 시 생성자가 예외** | `TryParse`로 교체하고 실패 시 기본값/`LastError`로 보고. Core·Infrastructure 전체에 검증 없는 `Parse` 호출이 없다 |
| **`GCodeParser`가 명령을 못 읽음** | 모달 상태가 순환 의존으로 기본값에서 안 바뀌어 `G1`/`G2`/`G81`→`G0`, `G91`→`G90`, `G20`→`G21`, `G55`→`G54`. 토큰도 기반 `GCodeToken` | 토크나이저가 G/M 워드를 보존 → 파서가 실제 명령과 구체 타입(`GCLinearMotion`/`GCArc`/`GCCannedDrill`)을 생성 |
| **`NGCExpr` 정적 상태** | 읽기전용 파라미터 목록이 `static`인데 콜백은 인스턴스 메서드 → 모든 인스턴스가 첫 인스턴스의 machine에서 읽음. 게으른 초기화가 스레드 비안전 | 인스턴스 필드로 변경. 범위 오타(`5321-5230`)도 수정 |

### 2.5 잡 실행 경로 통일과 코드 분리

- **공용 `GCodeStreamer` 추출**: `JobRunner`의 승인 대기/판정 로직을 분리하고,
  승인 대기 없이 라인을 밀어넣던 `GCodeListViewModel.SendToControllerCommand`를
  같은 규칙으로 통일했다. 잡 실행 중에는 수동 전송을 거부한다.
- **한 클래스 = 한 파일**: `GrblStateReport`, `ProbeInfo`, `NGCExprOperators`, `GrblAxisUtils` 분리.
- **Expressions 테스트 신설**(14건) — 기존 무테스트 영역.
- **입력 견고화** — 컨트롤러/설정 데이터를 다루는 검증 없는 `Parse` 5곳
  (`OPT`, `PROBES`, `AR`, `$ES`, 툴 코드, 포트 파라미터)을 `TryParse`로 교체하고
  회귀 테스트를 추가했다.- **설정 백업/복원 테스트**(12건) — `GrblSettingSerializer`/`GrblSettingDetail`의
  Export→Import 왕복, 이름 주석 연결, CRLF/마커 처리, grblHAL 헤더, `IsDirty`
  추적을 고정했다. **결함은 없었다**(InvariantCulture + TryParse 사용).
- **죽은 의존성 제거** — `StatusViewModel`/`MachinePositionViewModel`이
  `IMachineState`를 주입받고도 한 번도 읽지 않아 제거했다(실제로는 상태 보고를
  직접 사용한다). 남겨두면 "위치가 MachineState에서 온다"고 오해하게 만든다.
- **상태 보고 파싱 테스트 확장** — 이 과정에서 위 §2.4의 두 결함(DRO가 항상 0,
  작업 좌표 부호 반대)을 발견했다. 기존 테스트는 `State`/버퍼만 확인하고
  **위치를 검증하지 않아** 결함이 가려져 있었다.

### 2.6 레거시 정리

- **`ioSender XL` 복구**: 컴파일 불가 상태였다. ①`ApplyLocalizedUI`가 두 번 닫히는
  중복 중괄호 제거 → ②`Config.Language` 누락 보완. 두 레거시 솔루션 모두 오류 0.
- **csproj SDK 스타일 현대화** 및 `.sln` → `.slnx` 마이그레이션.
- **진단 인프라**(`Diagnostics.cs`, `MessageBoxBridge.cs`) + **한국어 UI** 커밋.
- `Media/*.png` 9종 복원 → `readme.md` 이미지 깨짐 해소.
- 커밋 전 실수를 하나 잡았다: 경로 지정자에 존재하지 않는 파일을 넣어 `git add`가
  통째로 실패했고, `2>$null`로 stderr를 가려 원인이 보이지 않았다.

### 2.7 Avalonia 앱 코드 리뷰 조치 (2026-10-02)

`docs/avalonia-app-review.md`의 권고 P0~P2를 전부 조치했다. 상세 근거·재현 방법은 그 문서의 §9 조치 이력을 참조.

| 항목 | 조치 | 검증 |
|------|------|------|
| 보레이트 콤보 미연결 | 아이템을 `int`로 바꿔 `SelectedItem` 바인딩 교정 | `ConnectionViewTests` 2건 (읽기/쓰기 왕복) |
| 컴파일 바인딩 부재 | `AvaloniaUseCompiledBindingsByDefault=true` + 27개 뷰 `x:DataType` | 컴파일 오류 1건(매크로 `$parent`) 발견·수정 |
| DataGrid 미표시 (신규 발견) | DataGrid 컨트롤 테마 누락 → `AppThemes.Install()`로 단일화 | `GCodeListViewTests`(행 렌더링) |
| 부팅 DI 3중 중복 | `AddGrblPilotAvaloniaApp()` 단일 컴포지션 루트 | E2E가 프로덕션과 동일 컨테이너 사용 |
| 매크로 편집 무반응 | `IMacroEditorService.IsAvailable` + 버튼 비활성 | `MacroExecuteViewTests` 2건 |
| 매크로 실행 확인 무시 | `IMessageBoxService.ConfirmAsync` 신설, 결과 반영 | `MacroExecuteViewModelTests` 3건 |
| "여기서부터 실행" 확인 생략 | 콜백 미설정 시 메시지박스로 확인 | `GCodeListViewModelTests` 3건 |
| WindowService 미매핑 VM 예외 | 로그 후 무시(강등) | `WindowServiceTests` 3건 |
| appsettings 미배포/하드코딩 | 배포 + `Simulator` 섹션 기반 자동연결 | `DebugAutoConnect`, 픽스처 경로 제거 |
| 부팅 메서드 126줄 | 50줄 이하 메서드로 분리, 비블로킹 시작 | `App.axaml.cs` |
| OffsetViewModel 전역 네임스페이스 | 네임스페이스 추가 | 바인딩 감사에서 정상 해석 |
| 지역화 미적용 | 리소스 사전 195키 × 2언어 + `ILocalizationService` | `LocalizationServiceTests` 3건, 리소스 정합성 3건 |
| ConsoleView 구독 누수 | attach/detach 수명주기로 해제 | 코드 리뷰 |
| GCodeListView 오버레이 | XAML 선언 + 데드 필드 제거, 컨텍스트 메뉴 배선(DataContext 명시) + 다중 선택 전달 | `GCodeListViewTests` 4건 |
| MainWindow 496줄 | `GrblTabView`/`StatusBarView` 분리 → 116줄 | E2E 전량 통과 |
| WPF 헤드 중복 | `ioSender.App`·`ioSender.UITests` 삭제, 솔루션 6개 프로젝트 | 빌드 경고 `NU1701` 소멸 |

**신규 발견(리뷰에서 놓쳤던 것)**: DataGrid 테마 누락으로 프로그램 목록이 빈 화면이었고,
매크로 실행 확인이 결과와 무관하게 진행되며, 시작 라인 확인이 아예 생략됐다. 세 가지 모두
테스트로 고정했다.

### 2.8 기능 모듈 재설계 1단계 (2026-10-05)

설계·목표 구조는 [`feature-modules-redesign.md`](feature-modules-redesign.md)를 참조한다.

| 문제 | 조치 |
|------|------|
| 기능 경계 없음 — `AddGrblPilotUI`가 ViewModel 약 40개를 한 목록에 등록 | 기능당 `IFeatureModule` 1개(`GrblPilot.UI/Features/<기능>/`)로 분리, `FeatureModules.All`이 유일한 목록. `AddGrblPilotUI`는 순회만 한다 |
| 기능을 개별로 테스트할 수 없음 | `AddGrblPilotUI(modules)` 오버로드 + `AddGrblPilotAvaloniaHost()` 분리 → **기능 하나만** 실제 호스트에 조립하는 테스트 (`FeatureModuleTests.EachFeature_ComposesOnItsOwn`) |
| `GrblTabView`(360줄)에 냉각수·스핀들·피드 패널이 인라인 | 자기 `x:DataType`을 선언한 별도 뷰 3개로 분해(`CoolantPanelView`·`SpindlePanelView`·`FeedOverrideView`) |
| ViewModel이 단일 폴더에 평면 배치 | **2단계(2026-10-05)**: ViewModel 43개를 `Features/<기능>/`로 옮기고 네임스페이스를 `GrblPilot.UI.Features.<기능>`(셸은 `GrblPilot.UI.Shell`)으로 전환. XAML `xmlns:vm` 30곳·테스트 `using` 함께 갱신 |
| `MainViewModel`이 기능 ViewModel 20개를 생성자로 받음 | **3단계(2026-10-05)**: `IShellFeatures` 하나로 합성 — `Require<T>()`(없으면 이름을 대며 실패) / `Optional<T>()`(없으면 빈 패널). XAML 바인딩 표면은 그대로다 |
| View가 평면 폴더(`Avalonia.App/Views/`)에 있고 VM과 다른 네임스페이스 | **4단계(2026-10-05)**: 뷰 31쌍을 `Avalonia.App/Features/<기능>/`(셸 뷰는 `Shell/`)로 옮기고 `x:Class`·네임스페이스를 맞췄다. 셸 XAML 두 곳이 참조 기능마다 접두사를 선언. `LocalizationResourceTests`는 `Views/` 하드코딩을 `Shell/`·`Features/` 재귀 스캔으로 교체 |
| 앱 메뉴가 다른 기능 ViewModel(`Connection`·`Language`)을 직접 주입받음 — 유일한 기능 간 결합 | 메뉴(`ToolWindowsViewModel`)를 `GrblPilot.UI/Shell/`로 옮기고 `IShellFeatures`로 해석. `ToolWindowsFeature`는 자기 다이얼로그만 등록 → **기능 간 결합 0** (`FeatureModuleTests.EachFeature_ComposesOnItsOwn`이 단독 조립을 고정) |

**검증(2026-10-05, Debug)**: 빌드 오류 0 · Core **415** · Integration **312(+1 skip)** · E2E **35** — 실패 0.
(Integration은 신규 11건 포함: 모듈 목록·소유 관계·개별 조립·프로덕션 해석 5건 + 패널 배선 2건 + 셸 합성 4건.
E2E는 실제 창을 렌더해 탭·버튼·패널을 전수 검증하므로, 파일 이동이 화면을 바꾸지 않았다는 증거가 된다.)

**남은 것 없음** — 기능 모듈 재설계의 4단계가 모두 끝났다. 각 기능은 ViewModel·View·DI 등록·테스트를
자기 폴더에 두고, 다른 기능 없이 조립·테스트된다.

---

## 3. 남은 문제

### 3.1 고아 뷰 — 전부 정리됨 (2026-10-08)

~~`PIDLogView`~~, ~~`StepperCalibrationView`~~(해소), ~~`TrinamicView`~~(삭제).

**`StepperCalibrationView` — 구현·배선 완료(2026-10-05)**. 실제 steps/mm 보정 마법사가 됐다:
현재값 읽기(`$$` → `$100`~`$105`), `$J=G91` 조그, `보정 = 현재 × 명령 ÷ 측정` 계산, 저장
(`$10x` 쓰기). 메뉴 **튜닝(_T) → 스테퍼 보정...** 으로 열린다(대화상자).

**하드웨어·프로토콜 의존 스텁 — 삭제(2026-10-08, 사용자 결정).** "이런 건 필요 없다"는 판단으로,
어디서도 열리지 않거나 아무것도 읽지 않는 표면을 코드에서 걷어냈다:

| 지운 것 | 왜 필요 없었나 |
|---------|----------------|
| `TrinamicView` 튜너(스텁) | grblHAL Phase 3 XL 드라이버 의존. 뷰도 메뉴 항목도 없어 **어디서도 열리지 않았다** — DI 등록만 남아 있었다 |
| `PIDLogView` 튜너(스텁) | 같은 부류. 필드를 읽는 곳이 없고 `GetDataAsync` 는 `await Task.CompletedTask` 뿐이었다. 컨트롤러 쪽 `0xA2` PID 보고를 시뮬레이터도 구현하지 않는다 |
| SD 카드 지원 | 앱에 화면·서비스가 없는데 `CMD_SDCARD_*`·`SDState`·상태 파싱·`HasFS`/`HasSDCard` 만 남아 아무도 읽지 않았다. 시뮬레이터는 `$F` 에 가짜 디렉터리 한 줄을 돌려주고 있었다 |
| `$PWD`·ymodem 업로드 | 파일시스템 비밀번호와 YModem/FTP 업로드 표면(`UploadProtocol`). 앱에 업로드 기능 자체가 없다 |

시뮬레이터는 지운 명령(`$F*`, `$PWD`)에 `error:20` 을 돌려준다 — 없는 기능을 `ok` 로 인용하지 않는다.
실시간 바이트 상수(`0xA2` 등)와 그 "not implemented" 로그는 프로토콜 대응표라 남겼다.

### 3.2 알려진 미구현 / 잠재 위험

| 항목 | 내용 |
|------|------|
| ~~`GCodeListViewModel.SendToControllerCommand`~~ | **해소** — 공용 `GCodeStreamer`로 통일, 잡 실행 중에는 차단 |
| ~~XL 언어 저장소 이원화~~ | **해소(오진 정정)** — §3.3 참고 |
| 카메라 메뉴 2개 | Avalonia 앱에 `CameraView`가 없어 `IsEnabled="False"` 유지 |
| ~~3D 뷰~~ | **해소(2026-10-04)** — 툴패스 캔버스가 붙었다(§3.6). 선반 마법사 탭도 2026-10-07에 구현됐다 — 밀링과 같은 간이 CAM(`GrblPilot.Core/Lathe` → `GrblPilot.UI/Features/Lathe` → `GrblPilot.Wpf.App/Features/Lathe`). 이어서 선반 탭은 **대화형 콘솔**로 고도화됐다(2026-10-07) — 12개 동작(이송·가공·주축·대기·메모)을 버튼으로 **지금 실행**(인라인)하거나 **시퀀스에 추가**(순차 프로그래밍)하고, 트랜스파일러(`ILatheTranspiler`)가 단계 목록을 한 프로그램의 G코드로 바꾸며, 사람이 읽는 **한글 스크립트**(`ILatheScript`)로 저장·불러온다. 전송 경로는 여전히 하나(`IJobRunner`)뿐이다 |
| ~~뷰어 `GCodeViewerViewModel` / 뷰 배선 / 좌표계·워크 오프셋~~ | **해소(2026-10-04)** — 아래 §3.6 참고 |
| WPF 앱(`ioSender.App`) | `WindowService` 미구현 → 기본 `NullWindowService`(경고 로그). WPF `MainWindow`에는 메뉴가 없어 회귀 없음 |
| 스크래치 잔해 `c/` | 절대경로가 폴더명이 된 사고 흔적. 삭제: `Remove-Item -Recurse -Force c` |
| `IMachineState` / `MachineState` | **아무도 갱신하지 않는 미연결 모델.** mutator(`SetCoordinateSystem` 등)에 호출자가 없고 Core DI에만 등록되어 있다. 소비처가 없어 지금은 무해하지만, 쓰려면 상태 보고를 받아 채우는 연결이 필요하다 |
| ~~`GCodeParser`가 명령을 파싱하지 못함~~ | **해소** — §3.4 참고 |
| ~~비모달 G 명령·다중 G/M 워드 블록~~ | **해소(2026-10-04)** — 아래 §3.6 참고 |
| ~~`GCodeEmulator`의 가짜 이동·단위·곡선 변환~~ | **해소(2026-10-04)** — 아래 §3.6 참고 |
| ~~뷰어 `GCodeViewerViewModel`~~ | **해소(2026-10-04)** — 아래 §3.6 참고. 남은 것은 Avalonia View 배선 |

### 3.3 정정: XL 언어 선택은 정상 동작한다

앞선 보고에서 "메뉴는 XML 설정에 쓰고 시작 시에는 INI를 읽어 저장소가 이원화됐다"고
적었으나 **잘못된 진단이었다.** 실측으로 확인했다.

- `AppConfig.Save()`가 쓰는 파일은 `Resources.IniFile` = `ConfigPath + IniName`,
  `IniName = "App.config"` → **`<BaseDir>\App.config`**
- `ReadLanguageFromIni()`가 읽는 파일도 **같은 `<BaseDir>\App.config`**
  (`ioSender/ioSender/bin/Debug/net9.0-windows/App.config`가 `<Config>` 루트의
  설정 XML임을 확인)
- 실제 어셈블리 `CNC.Controls.WPF.dll`의 `CNC.Controls.Config`를 `XmlSerializer`로
  직렬화하니 `<Language>ko-KR</Language>`가 생성되었고,
  `ReadLanguageFromIni`의 XmlReader 스캔 로직이 `'ko-KR'`을 그대로 반환했다

즉 언어 메뉴가 저장한 값은 다음 시작 시 정상적으로 읽힌다.
이번에 추가한 `Config.Language`가 빠져 있던 마지막 조각이었다.

### 3.4 `GCodeParser` — 명령 파싱 수정 완료 (해결)

`GrblPilot.Core/GCode/Parsing/GCodeParser.cs`는 **모달 그룹별 대표 명령만 하드코딩**하는
골격이다. 정식 파서가 아니라 "어떤 모달 그룹이 발화했는지"만 표시한다.

근본 원인은 **순환 의존**이다.

```
파서: 모션 토큰 = f(GCodeModalState.MotionMode)
파서: GCodeModalState.Update(방금 만든 토큰.Command)
토크나이저: _modalState를 전혀 건드리지 않음
```

토큰을 상태에서 만들고, 상태를 그 토큰으로 갱신하므로 상태는 **기본값에서 절대
변하지 않는다**. 그래서 원시 G/M 워드의 실제 값이 버려진다.

실측 결과 (`GCodeParserContractTests` 7건, `[Fact]`로 되돌리면 전부 실패):

| 입력 | 실제 | 기대 |
|------|------|------|
| `G1 X5 Y5 F100` | `G0` | `G1` (`GCLinearMotion`) |
| `G2 X10 Y10 I5 J0` | `G0` | `G2` (`GCArc`) |
| `G81 X0 Y0 Z-5 R1` | `G0` | `G81` (`GCCannedDrill`) |
| `G91` | `G90` | `G91` + `DistanceMode.Incremental` |
| `G20` | `G21` | `G20` |
| `G55` | `G54` | `G55` |
| `G1 X10 Y20` → 에뮬레이터 | 이동 0건 | `RunAction` 1건 |

**영향**: 3D 툴패스 뷰어 경로(`GCodeViewerViewModel` → `IGCodeEmulator`)가 아무것도
그리지 못한다. 현재 이 경로는 `Render` 호출자도 없어 미연결 상태다(Avalonia의
3D 탭도 "추후 이식" 자리표시자).

**기존 테스트가 가린 이유**: `GCodeParserTests`는 `Commands.G0`만 확인하고,
`ModalState.DistanceMode`는 기본값(Absolute)만 확인한다. 즉 버그에 맞춰 작성돼 있다.

**수정 완료**:

- `GCodeTokenizer`가 블록의 G/M 워드를 `(모달 그룹, Commands)` 목록으로 보존한다
  (`TokenizeResult.Words`). 소수점 워드는 하위 타입 이름 규칙으로 매핑한다
  (G38 + .2 → `G38_2`).
- `GCodeParser`가 그 값을 조회해 토큰을 만든다(`WordOf`). 하드코딩 대표 명령 제거.
- 모션은 실제 명령을 쓰고, 축/IJK 워드만 있는 모달 지속 블록에서만
  `MotionMode`로 폴백한다.
- `CreateMotionToken`이 구체 타입을 만든다 — G0/G1/G38.x → `GCLinearMotion`,
  G2/G3 → `GCArc`, G73/G81–G89 → `GCCannedDrill`.
- `GCodeParserContractTests` 11건이 **skip 없이** 통과한다. 에뮬레이터가 G1
  이동에서 `RunAction`을 만들고 요청 좌표로 끝나는 것까지 검증한다.

**남은 것**: 3D 뷰어 경로 자체가 아직 미연결이다(`GCodeViewerViewModel.Render`
호출자 없음, Avalonia의 3D 탭은 자리표시자). 또 G18/G19 평면의 아크, G65 매크로,
O-word 흐름 제어 등은 여전히 단순 처리이므로 실기 검증이 필요하다.

### 3.5 코드 규칙 (줄 수 감사 방법 정정)

**측정 방법에 오류가 있었다.** `Measure-Object -Line`은 빈 줄을 세지 않아 실제보다
적게 나온다(예: `NGCExprTokenizer` 546 → 실제 **650**, `MainWindow.axaml` 483 → 실제
**496**). 정확히 세면 500줄 초과는 1개가 아니라 **3개**였다.

동작 변경 없이 분리 가능한 두 건은 처리했다.

| 파일 | 이전 | 이후 |
|------|------|------|
| `Grbl/GrblStateParser.cs` | 552 | **446** (+ `GrblStateReport.cs` 149) |
| `Grbl/GrblFirmwareInfo.cs` | 560 | **546** (+ `ProbeInfo.cs` 57) |

**처리 결과: 3개 → 0개**

- `Expressions/NGCExprTokenizer.cs` **650 → 371줄**
  먼저 **Expressions 테스트가 전혀 없다는 점**을 확인하고 `NGCExprTests` 14건을
  추가해 동작을 고정했다(실측으로 기대값 확정). 그 뒤 `read_operation` /
  `read_operation_unary`가 인스턴스 상태를 쓰지 않고(`WasExpression`/`LastError`는
  모두 525행 이후 public 메서드 전용) 서로를 호출하지도 않는 자기완결 구간임을
  확인하고 `NGCExprOperators.cs`(335줄)로 추출했다. 외부 호출은 3곳뿐이었다.

- `Grbl/GrblFirmwareInfo.cs` **546 → 494줄** (+ `GrblAxisUtils.cs`)
  앞서 미룬 이유는 `static`/`instance` 오버로드가 얽혀 있었기 때문인데,
  확인해 보니 **인스턴스 오버로드 3종은 이 클래스 내부 한 곳에서만** 쓰이고 있었다.
  108행의 유일한 호출부를 `GrblAxisUtils.AxisIndexToLetter(i, AxisLetters)`로
  명시해 동작을 유지하고 죽은 인스턴스 판을 제거했다.

**이로써 v3.0 전 파일이 500줄 이내가 되었다.**

### 3.6 GCode 파이프라인·뷰어 결함 조치 (2026-10-04)

3D 뷰어 Core 계층(기하·카메라·투영)을 붙이는 과정에서 파서·에뮬레이터에 결함이 드러나 함께 조치했다.
상세 내역과 고정 테스트는 `docs/gcode-viewer-design.md` §7.0에 있다.

| 계층 | 결함 | 조치 |
|------|------|------|
| 파서 | 비모달 G 명령(G92/G4/G53…)을 **고정 `Commands.G0`** 토큰으로 방출 — 명령이 사라지고 모달 모션 모드가 G0로 오염 | 실제 명령 토큰으로 방출, `G92`는 축 워드를 담은 `GCAxisCommand9` |
| 파서 | 비모달 G 블록의 축 워드가 **팬텀 G0 이동**이 됨 (`G92 X0` → 원점 방향 이동) | G 워드가 모션 명령이 아니면 모션 토큰을 만들지 않는다 |
| 토크나이저 | 블록에 G(또는 M) 워드가 **둘 이상이면 "Repeated word"로 블록 전체 거부** (`G90 G0 X10`, `M3 M8`) | G/M을 반복 검사에서 제외(같은 그룹 충돌 검사는 유지) |
| 파서 | M 워드가 여러 개면 **마지막 값 하나**로 명령 결정 (`M30 M9` → 프로그램 끝 인식 실패) | 그룹별로 실제 명령을 조회 |
| 에뮬레이터 | 모달 블록이 `_action.End` 기본값 때문에 **(0,0,0)으로 가는 가짜 이동**을 보고 | `End`를 블록 시작 위치로 초기화, 보고 대상을 이동 명령 화이트리스트로 |
| 에뮬레이터 | yield 필터의 **연산자 우선순위**(`a && b \|\| c`) | 조건 분리 |
| 에뮬레이터 | 캔드 사이클 분해 이동이 **Start == End** | 이동 전 위치를 인자로 전달 |
| 에뮬레이터 | **G20/G21 미처리** → 인치 프로그램이 25.4배 작게 표시 | `UnitFactor` 추적 + 기하 계층에서 mm 변환 |
| 에뮬레이터 | 곡선을 렌더러가 전개 → **워크 오프셋·회전·스케일 불일치**(끝점 점프) | 전개를 에뮬레이터로 이동, 선형 이동과 같은 변환 적용 |
| 뷰어 VM | `Bounds` 미대입, 이동별 컬렉션 통지, Core와 중복된 분류 로직 | 불변 `ToolpathGeometry` 스냅샷 + `ViewerCamera`로 재작성, 카메라 save/restore 배선 |

**좌표계·뷰어 연결 (같은 날 두 번째 묶음)**

| 계층 | 결함 | 조치 |
|------|------|------|
| 파서 | G68/G51/G43.1이 **값 없는 일반 토큰**으로 나와 회전·스케일·공구장이 전혀 적용되지 않음 | `GCRotate`/`GCScaling`/`GCToolOffsets` 로 방출 |
| 에뮬레이터 | 프로그램 좌표계와 기계 좌표계를 구분하지 않아, 오프셋이 **지정되지 않은 축에 매 이동마다** 더해지고(축 밀림) 회전·스케일은 직전 기계 위치 기준이었음 | 두 좌표계를 분리(`GCodeEmulator.Coordinates.cs`). `machine = R·S·program + 오프셋`. G92는 위치를 움직이지 않고 프로그램 값을 바꾸며, `SetStartPosition` 이 실행 초기화에 지워지지 않는다 |
| 에뮬레이터 | 좌표계 선택(G54~G59)이 no-op | `SetWorkOffset` 으로 컨트롤러 값을 받고, 선택 시 공구를 움직이지 않고 위치를 다시 표현 |
| 뷰어 | 프로그램이 항상 원점 주위에 그려져 **기계 좌표와 어긋남** | `WorkOffsetSource`(+오프셋 패널의 `$#` 파싱 publish) → 기하 생성 시 적용 |
| 뷰어 | View 배선 없음(자리표시자) | `ToolpathCanvas`(그리기·입력·드롭) + 렌더러 + `ToolpathView` 도구 모음, `GrblTabView` 3D 패널에 호스팅 |
| 뷰어 | 진행 상황이 **UI 스레드 밖**에서 전달되어 바인딩된 상태를 건드림(툴체인지 잡이 80%에서 멈춤) | `IUiDispatcher` 도입(UI 계층은 계약만, Avalonia 구현은 앱 계층) |

**검증**: Core 352 · Integration 293(+1 skip) · E2E 19 통과. 실기 픽스처(`test_gcode.nc`) 회귀
테스트에 더해, E2E 가 실제 Skia 프레임에서 절삭선 **픽셀**을 확인한다.

**기계 모델·작업 영역 (같은 날 세 번째 묶음)**

| 문제 | 조치 |
|------|------|
| `IMachineState` 가 아무도 갱신하지 않는 모델 — `#5001` 같은 `#` 파라미터가 항상 0 | `MachineModelUpdater` 가 상태 보고를 모델로 옮긴다(위치·스핀들·쿨런트·활성 좌표계). travel(`$130~$132`)은 첫 보고에서 한 번 읽는다 |
| G54~G59 이외 좌표계 값이 어디에도 없음 | `MachineStateView` 가 컨트롤러가 보고한 `$#` 오프셋(`WorkOffsetSource`)에서 G54~G59 를 채운다 |
| `ShowWorkEnvelope` 옵션은 있는데 아무것도 안 그림 | 뷰어가 `MaxTravel` 을 Grbl 원점 규약의 상자로 만들어 점선으로 그린다(툴바 '작업 영역' 토글) |
| 5만 세그먼트에서 재그리기 49.5 ms(≈20 FPS) | 카메라가 움직이는 동안 8,000 세그먼트 예산으로 스트라이드(실측 100.2 ms → 6.4 ms), 멈추면 전체 경로 재그리기 |

**잔여 정확도 항목 (같은 날 네 번째 묶음, 2026-10-04)**

| 문제 | 조치 |
|------|------|
| `G68 X.. Y.. R..` 의 중심을 무시하고 항상 프로그램 원점 기준으로 회전 | 중심을 X/Y 워드에서 읽는다(없는 축은 현재 위치 = Haas/FANUC). G51 스케일과 함께 변환되고 G69·G50·실행 초기화가 중심까지 지운다 |
| **`R` 워드 아크가 전 평면에서 성립하지 않음** — `IsRadiusMode` 가 I/J/K **값**의 `NaN` 을 봤지만 토크나이저는 없는 워드를 0으로 채운다 → `G3 X50 Y10 R5` 가 중심 (0,0)·반지름 5의 원 + 끝점으로 튀는 선이 됐다 | 블록이 실제로 가진 워드(`IjkFlags == None`)로 판정. 호를 만들 수 없는 블록(현 > 지름)은 NaN 대신 직선으로 퇴화시킨다 |
| G18/G19 평면 아크가 "단순 처리"로 남아 있음 | 조사 결과 **이미 정확**했다(평면 두 축 워드 + 평면 밖 축 나선 보간). 회귀 테스트로 고정 |
| `$#` 의 G28/G30/G92 를 버려 `#5161`/`#5181`/`#5211` 이 항상 0 | `WorkOffsetSource.GetPredefinedPosition`(G28/G30) + `IMachineState.SetG92Offset`(G92) 으로 publish |

**검증(2026-10-04, Debug)**: 빌드 경고 0 · Core **384** · Integration **298(+1 skip)** · E2E **23 통과**
(최종 실행). `ToolChangeE2ETests` 의 핸드셰이크 시나리오 1건은 같은 트리에서 **간헐적으로** 실패한다 —
이번 변경과 무관한 기존 문제다(`docs/gcode-viewer-design.md` §7.5: 변경을 stash 한 베이스라인에서
3/3 실패, 같은 빌드 단독 실행은 통과, 최종 전체 실행은 전부 통과). 실기 픽스처(`test_gcode.nc`) 회귀
테스트에 더해, E2E 가 실제 Skia 프레임에서 절삭선 **픽셀**을 확인하고, 수정 전/후 프레임을 크롭·확대해
`R` 아크가 바로잡힌 것을 눈으로 확인했다.

**남은 것**: (다섯 번째 묶음에서 조치 — 아래 참고)

**잔여 항목 2차 (같은 날 다섯 번째 묶음, 2026-10-04)**

| 문제 | 조치 |
|------|------|
| 컨트롤러가 적용 중인 **G92 가 툴패스에 반영되지 않음** — G92 로 축을 영점한 뒤 돌린 프로그램을 원래 자리에 그렸다 | `IGCodeEmulator.SetG92Offset` + 기하 빌더가 `IMachineState.GetG92Offset()` 을 심는다 |
| `G92.1` 이 프로그램 좌표를 다시 계산하지 않아, 언급하지 않은 축이 다음 이동에서 튀었다 | 취소 후 좌표만 다시 표현(`UpdateProgramPosition`), 공구는 움직이지 않는다 |
| **`ShowCoordinateSystem`·`ShowViewCube` 가 죽은 설정** — 값은 저장되지만 아무도 읽지 않아 두 토글이 무반응이었다 | Core `ViewCube` + 데코 렌더러(축 삼각대·큐브) + 캔버스 클릭 → 뷰 요청(가운데=자유 시점, 면=그 뷰) |
| **G68 이 평면과 무관하게 XY 에서만 회전** — G18/G19 프로그램이 다른 방향으로 그려졌다 | 회전 평면을 `G68` 시점에 잡고 그 평면의 두 축을 회전(법선 기준 오른손) |

**검증(2026-10-04, Debug)**: 빌드 경고 0 · Core **408** · Integration **298(+1 skip)** · E2E **27/27 통과**
(당시에는 같은 트리에서 간헐 1건이 나왔고, 여섯 번째 묶음에서 그 원인을 고쳤다). 뷰 큐브 클릭은 실제 창에 마우스 입력을
넣어 확인했고(`ViewerE2ETests.ClickingTheViewCube_…`), 위젯은 실 Skia 픽셀 + **렌더 결과를 눈으로
확인**해 면 꼭짓점과 라벨 결함을 찾아 함께 고쳤다(픽셀 차이 테스트로는 안 잡히는 종류).

**E2E 간헐 실패 근본 수정 (같은 날 여섯 번째 묶음, 2026-10-04)**

| 문제 | 조치 |
|------|------|
| `ToolChangeE2ETests` 핸드셰이크 시나리오가 간헐 실패(2/3~2/2). 실패 시 앱은 상태 보고를 정상 수신했지만 **38건 모두 `Idle`** — 툴 체인지를 볼 수 없었다 | 원인은 시뮬레이터의 `MovePlanner`: 이동이 끝나면 무조건 `SetState(Idle)` 을 호출해, **직전 이동이 도는 동안 해석된 M6 의 `Tool` 상태를 덮었다**(이동의 `ok` 는 planner 가 받아들일 때 나가므로 항상 겹친다 — §6.2). pump 와 `Run` 진입 모두 공구 교체 대기 중에는 상태를 건드리지 않게 했다 |

**검증**: 시뮬레이터 테스트 **95/95**(신규 회귀 1건 — 이동 중 M6), E2E **27/27 을 4회 연속** 통과.

**프로그램 중단 경로 (같은 날 일곱 번째 묶음, 2026-10-04)**

같은 결함류를 계속 파고들어 두 건을 더 찾아 고쳤다.

| 문제 | 조치 |
|------|------|
| 파킹된 `M6` 을 **리셋(0x18)·정지(0x19)가 풀지 못했다** — `_toolChangeRelease` 는 사이클 시작에서만 완료되어, 줄 실행기가 영구히 멈추고 이후 GCode 줄을 조용히 삼켰다(실시간 명령에는 계속 응답) | `AbortToolChange()` 를 추가해 리셋·정지가 파킹을 버리게 하고, 그 경우 보류된 줄을 `ok` 로 ack 하지 않는다 |
| **컨트롤러 알람/리셋을 앱의 잡이 몰랐다** — 잡은 `Running` 으로 남고 스트리머가 30초 ack 타임아웃을 기다린 뒤에야 오류를 냈다(실측: 리셋 후 10초 동안 53% 에서 멈춘 것처럼 보였다) | `IGrblProtocol.ResetReceived` 추가(앱이 보낸 리셋 + 컨트롤러 배너 = 외부 리셋). `JobRunner` 가 알람/리셋을 구독해 실행을 즉시 끝낸다(알람=Error, 리셋=Idle) |
| **조작판 홀드·안전문(Door)이 잡에 반영되지 않았다** — 앱이 요청한 Pause 가 아닌 정지라 잡이 계속 `Running` 이었고, 스트리머는 컨트롤러가 붙잡은 ack 를 30초 기다렸다 | 상태 보고의 `Hold`/`Door` 를 `Paused` 로 반영(스트리머의 `keepWaitingWhenLate` 가 이미 아는 상태라 타임아웃 없이 기다린다). 앱이 `ALARM:` 줄을 놓친 경우를 위해 상태 보고의 `Alarm` 도 실행을 끝낸다 |

**검증**: Core **413**(신규 2 + 기존 1 수정), 시뮬레이터 **97**(신규 2), E2E **28**(신규 시나리오 —
리셋 버튼이 실행 중 잡을 멈추고, 수신이 살아 있고, 다시 시작할 수 있다), Integration 298(+1 skip).

**런타임 바인딩 오류 0건 (같은 날 여덟 번째 묶음, 2026-10-04)**

E2E 로그를 훑다가 **매 세션 4건씩 찍히던 바인딩 오류**를 찾아 고쳤다(상세: `docs/avalonia-app-review.md` §18).

| 문제 | 조치 |
|------|------|
| `av:Warning:Binding … (x4)` — 소스는 `Button`/`dc=GCodeViewerViewModel`. Avalonia 는 이 메시지를 값 없이 남겨 어느 바인딩인지 알 수 없었다 | `LogCapture` 가 소스(컨트롤 이름·DataContext 형식)를 함께 적게 했다. 그제서야 범인을 알았다 |
| 뷰어 툴바 `3D/XY/XZ/YZ` 버튼이 `CommandParameter="0"`…(문자열)을 `SetViewModeCommand(int)` 에 넘겨 **런타임 오류 + 무반응** | 뷰마다 전용 명령(`SetView3D/XY/XZ/YZ`)으로 파라미터 제거. `SetViewMode(int)` 는 값으로 호출하는 곳(뷰 큐브)을 위해 유지 |
| 기존 `BindingWarningTests` 는 **정적 렌더만** 봐서 이 결함을 못 잡았다 | 데이터가 흐르는 상태(상태 보고 + 프로그램 적재)에서도 바인딩 오류 0건을 검사 + E2E 에 새 세션 청정성 검사 추가 |

**검증**: Core 413 · Integration **299**(신규 1) · E2E **30**(신규 2) · 시뮬레이터 97 — 빌드 경고 0.

**응답 큐 고갈 (같은 날 아홉 번째 묶음, 2026-10-04)**

| 문제 | 조치 |
|------|------|
| 답을 받지 못한 명령의 대기자가 큐에 남아 **다음 응답을 삼켰다** — 정작 기다리던 명령은 자기 답을 못 받고 또 타임아웃. 한 번 어긋나면 그 뒤 모든 교환이 어긋난다(타임아웃 5초마다 한 줄씩 밀린다) | 타임아웃 경로에서 대기자를 취소로 표시하고, 수신 디스패치가 **아직 살아 있는** 가장 오래된 대기자에게 줄을 넘긴다 |

**검증**: Core **414**(신규 1) · Integration 299(+1 skip) · E2E 30 · 시뮬레이터 97.

**남은 것**: G65 매크로·O-word 흐름 제어, G59.1~G59.3 좌표계 — 자세한 목록은
`docs/gcode-viewer-design.md` §7.2·§7.6.

### 3.7 뷰어 재드로우 폭주 — "사이클 시작하면 UI가 멈춘다" (2026-10-05)

| 문제 | 조치 |
|------|------|
| 잡을 시작하면 UI가 멈추고, 다른 기능을 쓰려 하면 'jog가 실행 중'처럼 보였다(조그 취소가 켜진 채 잠김) | **원인**: `ToolpathCanvas`가 뷰어 VM의 **모든** `PropertyChanged`에서 `InvalidateVisual()`을 부르고, `Render`는 마커가 움직이는 동안에도 **전체 경로**를 다시 그렸다. 마커 애니메이션이 20 Hz로 갱신되므로 큰 프로그램에서 초당 20회 × 수십 ms = UI 스레드 포화 → 화면이 멈추고 키/마우스 릴리스가 처리되지 않아 조그가 잠겼다. **수정**: `GCodeViewerViewModel.IsToolMoving`을 공개하고, `ToolpathCanvas.IsPathStrided`(= 카메라 이동 **또는** 마커 애니메이션) 동안 경로를 스트라이드로 그린다(기존 카메라 이동 예산 8,000 세그먼트 재사용). 애니메이션이 끝나면 완전한 경로로 되돌아간다 |
| 회귀 고정 | `GCodeViewerToolMotionTests.WhileAMoveIsUnderWay_TheViewIsToldToDrawCoarsely` · `WhenTheAnimationEnds_...` · `ToolpathCanvasTests.WhileTheToolMarkerAnimates_ThePathIsDrawnWithAStride` |
| 같은 종류의 결함이 3곳 더 있었다 — 상태 보고를 링크 수신 스레드에서 **바인딩된 프로퍼티에 직접** 대입(`StatusViewModel`·`MachinePositionViewModel`·`OffsetViewModel`). 작업 중에는 보고가 초당 여러 번 오므로 증상과 같은 조건이다 | **수정**: 세 VM 모두 `IUiDispatcher`를 받아(미등록이면 `ImmediateUiDispatcher`) 보고를 **UI 스레드로 마샬링**한 뒤 반영한다. `ConsoleViewModel`은 이미 `SynchronizationContext.Post`로 마샬링하고 있어 해당 없음 |
| 회귀 고정 | `StatusReportThreadingTests` 4건 — 세 VM 각각 "디스패처를 거치기 전에는 바인딩 상태가 바뀌지 않는다" + 디스패처 미등록 시엔 즉시 반영 |
| **A/B 실험으로 뷰어가 원인임을 확정(사용자 확인)** | `FeatureModules.All`에서 `ViewerFeature`만 빼고(임시·미커밋) 50,000 세그먼트 프로그램으로 실행 → 멈추지 않았다. 뷰어를 켠 빌드에서는 멈춘다 → **뷰어가 원인** |
| 진행 하이라이트가 남긴 구멍 | 위 스트라이드 수정은 **마커 애니메이션**만 덮었다. 잡 중에는 줄이 완료될 때마다 진행 하이라이트(`ExecutedSegmentCount`)가 바뀌고 그때마다 전체 재드로우가 일어난다. **수정**: `GCodeViewerViewModel.IsJobRunning`(러너 `StateChanged` 구독, 디스패처로 마샬링)을 공개하고 `ToolpathCanvas.IsPathStrided`에 포함 — **잡이 도는 동안은 경로를 스트라이드로 그린다**. 잡이 끝나면 완전한 경로로 돌아온다 |
| 회귀 고정 | `ToolpathCanvasTests`(아래 팔로우 테스트와 함께) · `GCodeViewerRenderTests` 4건 |

**뷰어 프레임 비용 — 회전·확대 끊김 (2026-10-07)**

사용자 보고 두 건("면치기 패스를 확대하면 엄청 끊김", "회전을 돌리면 여전히 끊김")을 하네스의 **실기 회전
측정**(`--spin`)으로 재현하고, 원인별로 조치했다. 세 가지를 고치고 두 가지를 실측으로 기각했다.

| 문제 | 조치 | 실측 |
|------|------|------|
| **정지 프레임이 프로그램 전체를 매 프레임 다시 투영** — `ViewerCamera.Project` 가 점마다 뷰 행렬을 다시 만든다(세그먼트당 2회, 오빗 카메라의 삼각함수 포함) | `ViewerProjection`(프레임당 한 번 계산) 도입, `ToolpathProjector` 가 그것으로 투영 | 20만 세그먼트 투영 **18.6 → 2.3 ms (8.0x)**, 출력 완전 동일 |
| **지오메트리가 세그먼트마다 figure** — WPF 는 figure 단위로 값을 치른다 | 끝점이 만나는 연속 구간을 한 figure 로 합친다(끊긴 구간은 새 figure) | 5만 조립 11.5 → 2.4 ms, 래스터 65 → 19 ms (3.7x) / 20만 416 → 99 ms (4.2x) |
| **이동 중 프레임 예산 8,000** — figure 당 약 6 µs 를 받으므로 44 ms 짜리 프레임이 된다 | 예산 **3,000** (첫 프레임 비용이 아니라 **회전 FPS** 로 정했다) | 같은 프로그램·같은 시점 회전 **22.9 → 51.1 FPS** (12초에 289 → 644 프레임) |
| ~~연속 구간을 chord 로 이어 붙이는 LOD~~ | **기각** — 실기에서 더 느렸다(9.4 FPS). 샘플이 끊기지 않는 대신 화면 잉크 길이가 프로그램 전체만큼 커지고, 그 비용이 figure 수보다 크게 작용한다. 되돌렸다 | |
| ~~세그먼트를 뷰포트로 클리핑~~ | **기각** — 차이 없음(1950 → 1953 ms). 화면 밖 구간은 이미 `IsOffScreen` 이 버리고 있었다. 되돌렸다 | |

**측정 도구**: `dotnet run --project GrblPilot.Wpf.ViewerHarness -- --spin=50000:12` — 프로그램을 주입하고
매 프레임 카메라를 돌려(캔버스 `MoveCamera` = 드래그와 같은 경로) FPS 를 보고한다. 창은 `ShowActivated=false`
라 포커스를 훔치지 않는다.

**회귀 고정**: `ToolpathRendererTests.MovingFrame_DrawsFewerPixelsThanTheCompletePath`(예산 규칙) ·
`BuildGeometry_*`(연속 구간 = 한 figure · 끊긴 구간 = 새 figure · 같은 잉크) · `ViewerProjectionTests`(투영이
카메라 수식과 점마다 일치) · `ToolpathProjectionTests.Project_WithAStride_*`.

**같은 날 더 — 비용은 "칠하라고 넘긴 선의 길이"였다 (2026-10-07, 두 번째 묶음)**

새 샘플로 확인한 사용자 보고: "엄청 느린데? 조금 확대하고 회전시켜보면 엄청 끊겨. 3D 게임은 안 끊기잖아".
하네스 `--spin` 이 이제 **GCode 파일을 주입**할 수 있어 그 샘플 그대로 쟀다.

| 확인 | 실측 |
|------|------|
| 새 샘플(2,961 이동) 회전, 생산 캔버스 | **6.6 FPS(프레임 150ms)** — 세그먼트 3,000 예산 안이라 스트라이드가 전혀 걸리지 않았다 |
| 장식(그리드·축·큐브·오버레이·툴) 전부 끔(QUIET) | 6.8 FPS — **장식은 무죄** |
| 같은 도형을 ① WPF 실시간 ② WPF→비트맵 blit ③ Skia 배치(`DrawPoints`) | 20.7ms / 동일 / 18.9ms — **엔진을 바꿔도 같다**(AA 끄기 21.0 = 21.0, GPU tier 2) |
| 원인 | **제출한 선의 길이**. 확대하면 106mm 패스 하나가 약 16,000px 로 투영되고, 엔진은 클립과 무관하게 **그 길이**로 값을 치른다 |

**조치** ① 이동·잡 프레임 예산을 세그먼트가 아니라 **화면 길이(px)** 로 (`StrideForLength`,
`MovingPixelBudget = 8,000px ≈ 9ms`) ② 세그먼트를 **뷰포트로 클리핑**(`Clip`, Liang–Barsky)해 페인 안쪽만
제출 ③ 정지 프레임은 `ToolpathCanvas` 가 **슬라이스별 `DrawingVisual`** 에 나눠 칠한다(WPF 가 각 비주얼의
렌더를 보존하므로 한 프레임에 150ms 를 쓰지 않고, 잡 중 마커가 갱신될 때도 경로를 다시 래스터하지 않는다).

**실측(`--spin`, 같은 프로그램·시점, 12초)**: 면치기 샘플 fit **6.6 → 54.9** · ×20 **5.9 → 58.4** ·
×100 **58.9** · 50,000줄 ×20 **57.1 FPS** — 모두 60Hz 상한 근처.

**회귀 고정**: `ToolpathProjectionTests.StrideForLength_*`(화면 길이 예산) · `Project_WithARange_*` 와
`Project_InSlices_*`(슬라이스가 전체와 같다) · `ViewerUiTests`(실기 캔버스 픽셀).

**신규 — 프로그램 목록이 실행 라인을 따라간다(2026-10-05)**

| 항목 | 내용 |
|------|------|
| 요청 | 프로그램 탭(GCode 라인 목록)에서 **사이클 시작하면 현재 실행 중인 라인을 팔로우** |
| 구현 | ViewModel: `GCodeListViewModel`이 러너의 `LineCompleted`·`StateChanged`를 구독(**디스패처로 마샬링**)해 `ExecutingBlock`·`IsJobRunning`을 공개. 뷰: `GCodeListView`가 `ExecutingBlock`이 바뀔 때마다 `DataGrid.ScrollIntoView`(자동 스크롤 = AGENTS가 허용한 View 전용 관심사) |
| 사용자가 잡으면 멈춘다 | 그리드에 **포인터를 누르거나 휠을 굴리면** 팔로우 해제(화면 오프셋만으로는 "우리가 스크롤한 것"과 "사용자가 움직인 것"을 구분할 수 없다). **다음 사이클 시작이 다시 무장**한다 |
| 회귀 고정 | `GCodeListFollowTests` 6건 — 실행 라인 이름 지정, 잡 실행 여부, 스크롤로 실행 행이 화면에 실체화, 포인터 누르면 해제, 잡이 끝나면 해제, 사이클 시작으로 재무장 |

**검증(2026-10-05, Debug)**: 빌드 경고 0 · 오류 0 · Core **415** · Integration **339(+1 skip)** · E2E **39** — 실패 0.
(`GCodeViewerRenderTests` 4건 — GCode를 주입해 그려진 프레임과 애니메이션을 픽셀로 검증.)

> 재현·검증은 **headless E2E**(창을 띄우지 않음)로 한다 — 실기 창을 앞으로 올려 조작하면 사용자의
> 데스크톱 포커스를 훔친다(`AGENTS.md` §UI 검증은 사용자 데스크톱을 침범하지 않는다).

### 3.8 "사이클 시작을 눌러도 멈춘 듯하다" — 일시정지 상태에서 시작 버튼이 죽어 있었다 (2026-10-05)

| 항목 | 내용 |
|------|------|
| 증상 | 사이클 시작을 눌러도 아무 변화가 없고, 그 뒤 **사이클 시작 버튼이 비활성**. 프로그램은 실행 중인데 라인이 나가지 않음("G코드 실행이 멈춘 듯") |
| **실측(재현)** | 실행 중인 앱을 UIA로 조작(포커스 탈취 없음) + 시뮬레이터 수신 로그 + 2초 주기 스택 샘플링으로 확인: 시뮬레이터가 `FEED_HOLD (0x82)`를 받은 뒤 **라인 수가 123에서 고정**, UI 스레드는 0 ms로 살아 있었고 `▶ 사이클 시작` 버튼은 `enabled=False` 였다. 스택에 **스트리머 스레드가 없음** = 스트리머가 `await`로 무한 대기 |
| **원인** | `JobRunner.RunAsync`는 `State is Paused or AwaitingToolChange`면 ack를 계속 기다린다(정상). 문제는 UI: `JobViewModel.CanStart`는 `Idle or AwaitingToolChange`만 참이라서 **`Paused`에서 시작 버튼이 비활성**이었다. 정작 명령(`StartJobAsync`)은 Paused를 **재개로 처리**하도록 이미 구현돼 있었고, `CanResume`은 존재하지만 **어떤 뷰도 쓰지 않았다**. 즉 게이트만 틀렸다 |
| 수정 | `CanCycleStart => CanStart \|\| CanResume`를 추가하고 `GrblTabView`의 버튼을 그것에 바인딩(+ 상태·파일 경로 변경 시 통지) |
| 확인 | `JobViewModelTests.JobViewModel_CanCycleStart_CoversStartingAndResuming`(진리표), `MainWindowE2ETests.GrblTab_CycleStartButton_StaysUsable_WhileTheControllerHoldsTheJob`(headless 뷰) |
| 남은 것 | **자동 홀드는 코드에 없다**(모든 홀드/리셋은 버튼). 즉 이번 재현에서 홀드를 보낸 것은 버튼 조작이었다. 원래 증상이 "아무 버튼도 누르지 않았는데 사이클 시작이 멈춘다"였다면 추가 조사가 필요하다 |

---

### 3.9 링크가 끊기거나 늦을 때 UI 가 멈추지 않게 한다 (2026-10-05)

사용자 요구: "시뮬레이터 결함이든, 실물 컨트롤러의 예상치 못한 오작동으로 통신이 끊기거나
지연되더라도 **UI 는 멈추지 않아야** 해."

| 항목 | 내용 |
|------|------|
| 계기(무조작 90초 관찰) | 5만 줄 프로그램을 실행한 채 아무것도 누르지 않고 관찰: **앱은 스스로 리셋하지 않는다**(리셋 0건·문자 명령 0건). 대신 **약 20초 멈췄다가 스스로 재개**했다. 앞서 로그에 남은 리셋(85·123·235번째 줄)은 전부 **버튼 조작**이었다 |
| 멈춤의 주체 | 시뮬레이터가 한 줄을 받고 **24초 뒤에 `ok`** 를 보냈다. 그런데 이는 시뮬레이터 결함이 아니다 — `ok` 는 Grbl 의미대로 **플래너 수락 시점**에 나가고, 버퍼(`PlanBufferSize=15`)가 가득 차면 빈 블록을 기다린다. 프로브의 400줄마다 있는 `X 99.75 → 0`(99.75 mm) 이동은 F400 에서 99.75÷400×60000 = **14,962 ms** — 실제 이동 시간이다 |
| 오진의 원인 | 로그가 `ok (delay: 84ms)` 만 적어 "통신이 느리다"로 읽혔다 → **버퍼 대기 시간을 따로 기록**하도록 고쳤다(`move: 84ms, waited: 24100ms for a free planner block`) |
| 찾은 요구 위반 | `GCodeStreamer.SendAndAwaitAckAsync` 의 `keepWaitingWhenLate` 가 Paused/AwaitingToolChange 에서 true 라 **ack 타임아웃이 영원히 발동하지 않는다.** 잡은 무한 대기(스레드 유휴·CPU 0)하는데 UI 에는 아무 표시가 없어 "죽은 앱"으로 보였고, 멈춘 화면을 보고 정지/되감기를 누르면 `SoftResetAsync`(0x18) 로 잡이 파괴됐다 |
| 수정 | `ILinkWatchdog`/`LinkWatchdog` — 상태보고·응답이 한 마디라도 오면 살아 있음. **10초 침묵이면 표시, 60초면 `LinkLost`** → `JobRunner` 가 `Abort(JobState.Error)`(리셋은 보내지 않는다: 끊긴 링크는 명령도 못 받는다). 활성 상태(Running/Paused/AwaitingToolChange)에서만 감시하므로 **홀드가 오탐되지 않는다**(홀드 중에도 상태보고는 계속 온다) |
| UI | `JobViewModel.IsControllerSilent`/`ControllerSilentText` — 감시 이벤트는 **타이머 스레드**에서 오므로 UI 스레드로 마샬링. 상태 표시줄에 `컨트롤러 응답 없음 (N초)` 주황 강조(ko/en 리소스, 컴파일 바인딩) |
| 고정한 테스트 | Core 6(`LinkWatchdogTests` 4 + `DeadLinkEndsTheRunTests` 2) · UI 3(`JobControllerSilenceTests`) · **E2E 1**(`LinkLossE2ETests`): 실제 소켓을 끊고 ① 10초 뒤 경고 ② **상태 표시줄에 실제로 그려짐**(바인딩된 `TextBlock.IsVisible`) ③ UI 가 계속 응답하고(모든 대기가 디스패처를 펌프) 정지가 정의된 상태로 끝난다 |
| 진단 도구 | `TcpGrblServer.DropConnections()` + `SimulatorFixture.DropConnection()`(실기 단절 재현), 시뮬레이터 로그의 **문자 명령(`!`/`~`) 기록**과 **플래너 버퍼 대기 시간 분리**, 뷰어 하네스의 **`링크 침묵`·`긴 이동 15초`** 버튼 |

### 3.10 프로빙 — 스텁에서 실동작으로 (2026-10-08)

프로빙 위젯에는 방향 패드와 **죽은 시작 버튼**만 있었다(패널 XAML 주석 그대로 "the wizard has nothing
to start it yet"). 이제 실제로 프로브를 보내고, 그 결과로 워크 제로를 세운다.

| 계층 | 내용 |
|------|------|
| 시뮬레이터 | `G38.2/.3/.4/.5` 를 실행한다 — 접촉면(`ProbeSurfaceX/Y/Z`)에서 멈추고 `[PRB:…:1]`+`ok`, 닿지 못하면 `ALARM:5`, 이동 전부터 닿아 있거나 프로브가 연결되지 않았으면 `ALARM:4`, `.3`/`.5` 는 `[PRB:…:0]`+`ok`. **같은 줄의 모달 워드**(`G90`/`G91`, `G20`/`G21`)를 반영하므로 `G91 G38.2 Z-10` 이 상대 프로브다. 실패한 프로브가 세운 알람을 뒤따르는 이동 종료가 지우던 경합도 `MovePlanner` 에서 막았다 |
| Core | `GrblPilot.Core/Probing/` — 방향·종류(접촉까지/이탈까지)·요청·결과·명령 빌더(`G91 G38.2 Z-10 F50`)와 `IProbeRunner`/`ProbeRunner`. `[PRB:]`·`ALARM:4/5`·`error:`·리셋·취소를 **모두 종결로** 처리하고, 대기 시간은 이동 거리와 이송에서 계산해 유한하다(20~300초) |
| UI | `ProbingViewModel` 이 실행기·프로토콜·지역화를 주입받아 실제로 프로브한다: 결과 문장(접촉 지점 / 닿지 않음 / 이미 닿음 / 거부 / 중단)과 실패 사유를 보여주고, **접촉한 프로브만** `G10 L20 P0 <축><값>` 으로 워크 제로를 설정한다(값 = 접촉점이 *읽어야 할* 수 — 터치 플레이트 두께, 스타일러스 반지름) |
| WPF | 패널에 방식 라디오(G38.2/G38.4)·이송·최대거리·접촉점 값·시작/취소·결과 문단·워크 제로 버튼을 배선했다(모두 `AutomationId`, 전부 실제 `Command`) |
| 고정한 테스트 | 시뮬레이터 13(`ProbeTests`) · Core 25(`ProbeCommandTests`·`ProbeResultTests`·`ProbeRunnerTests`) · UI 11(`ProbingViewModelTests`) · **실기 경로 2**(`ProbingUiTests`): 실제 소켓으로 접촉 → 결과 문단에 멈춘 지점 → 워크 제로가 컨트롤러 상태보고를 거쳐 DRO 에 `10.000` 으로 돌아온다. 닿지 않는 프로브는 패널에 알리고 제로설정을 막으며 컨트롤러는 알람으로 잠긴다 |

프로브는 **한 줄**이므로 잡 러너가 아니라 `IGrblProtocol.SendLineAsync` 로 나간다(조그·MDI·매크로와
같은 경로). 프로브 직후 `G90` 을 되돌려 보내는 이유는 거리 모드가 모달이기 때문이다 — 보내지 않으면
다음 프로그램이 상대 좌표로 돈다.

### 3.11 Reset 버튼이 광고하던 Ctrl-X 가 없었다 (2026-10-08)

Reset 버튼의 툴팁은 **"Ctrl-X — 소프트 리셋"** 인데, 앱에는 키 처리가 어디에도 없었다
(`InputBindings`/`KeyGesture` 0건). 키를 눌러도 아무 일이 없었고, 텍스트 상자에 포커스가 있으면 그냥
잘라내기였다 — 광고와 동작이 어긋나 있었다.

| 계층 | 내용 |
|------|------|
| WPF | `MainWindow.InputBindings` 에 `Ctrl+X` → `Status.SoftResetCommand` 를 바인딩. **버튼과 같은 명령**이라 툴팁과 버튼이 서로 어긋날 수 없다 |
| 게이트 | `SoftResetCommand` 에 `CanExecute = CanControl`. 링크가 없으면 키도 버튼과 똑같이 거부한다 — 보내지 못한 리셋이 보낸 것처럼 보이지 않게 |
| 고정한 테스트 | **감사 1**(`surface-shortcuts`): 툴팁이 키(`Ctrl+…`)를 광고하면 그 키가 그 컨트롤의 **자기 명령**에 바인딩돼 있어야 한다. **시나리오 1**(`ShortcutUiTests`): 링크 전에는 거부, 연결 후에는 시뮬레이터 로그에 `RESET (0x18)` |

키 입력은 주입하지 않는다(하네스는 사용자 입력을 건드리지 않는다) — 바인딩의 명령을 실행하고, 관찰은
컨트롤러 쪽(시뮬레이터 로그)에서 한다.

### 3.12 DRO 좌표가 보고율(4 Hz)로 튀었다 — 앱이 프레임을 만든다 (2026-10-08)

요구: 머신 좌표와 DRO 의 좌표계가 30 FPS 로 갱신되기를. 결정: **컨트롤러와의 통신 주기는 그대로
둔다**(`StatusPollingService.Interval`, 250 ms = 4 Hz — 실기 시리얼 115200 에서 상태보고가 링크의
약 20% 를 먹으므로 올리지 않는다). 바꾸는 것은 화면을 다시 쓰는 횟수이고, 값이 향하는 곳은 언제나
컨트롤러가 **보고한** 좌표다.

| 계층 | 내용 |
|------|------|
| 보간 | `DroMotion`(9축 `Point6D`). `MoveTo` 는 **지금 보이는 값**에서 출발하고, `Advance(nowMs)` 는 이동이 끝날 때 보간식이 아니라 **보고값을 그대로 앉힌다** — DRO 는 근사값을 보여 주는 계기가 아니다 |
| 프레임 | `DroViewModel`: 33 ms(30 FPS)마다 `Advance` → `IUiDispatcher` 로 발행. 프레임 예약은 UI 스레드에서만 일어나므로 보고와 루프가 서로를 앞지르지 않는다 (뷰어 마커와 같은 형태) |
| 이동 시간 | 250 ms = 폴링 주기. 보고가 겨누고, 다음 보고가 닿을 때 도착한다 — `StatusPollingServiceTests.TheDroTravelsOverExactlyOnePollingInterval` 이 둘을 **한 결정**으로 묶는다(주기만 바꾸면 화면이 서 있거나 한 보고 뒤로 밀린다) |
| 이동으로 세는 상태 | `Run`/`Jog`/`Home` 뿐. 그 밖(정지 중 원점 설정, 홈 종료, 리셋, 링크의 첫 보고)은 **즉시 표시** — 기계가 하지 않은 움직임을 그리지 않는다 |
| 보고값 | `StatusViewModel.MposX`/`PosX`… 는 **보고된 값 그대로** 남는다(테스트·진단·뷰어의 "마커는 기계보다 앞서지 않는다" 비교가 이 값을 쓴다). 화면은 `Dro.*` 가 그린다 |
| 고정한 테스트 | 통합 12(`DroMotionTests` 6 · `DroViewModelTests` 6) — 시계를 인자로 주입받아 결정적. UI 1(`GrblTabUiTests.TheDrawnDro_FollowsTheReportsAndSettlesOnThem`): **그려진 텍스트**가 보고 위치를 앞서지 않고 그 값에 정확히 정착. 표면 감사는 그대로(`AutomationId` 12개 유지, 바인딩 경고 0) |

뷰어 공구 마커는 종전대로 20 FPS(50 ms) 틱에 250 ms 이동이다 — 따라 그리는 비용 때문에 의도적으로
낮게 잡혀 있다(§3.7).

파일: `GrblPilot.UI/Features/MachineStatus/DroMotion.cs`·`DroViewModel.cs`(신규), `StatusViewModel.cs`,
`MachineStatusFeature.cs`, `GrblPilot.Wpf.App/Features/MachineStatus/DROControl.xaml`(좌표 바인딩 12개
→ `Dro.*`).

### 3.13 작업 남은 시간(ETA) — 프로그램이 적은 이동으로 추정하고, 실행이 보정한다 (2026-10-09)

요구: 진행률(줄 수 %)만으로는 남은 시간을 알 수 없다. 결정: **프로그램이 적어 둔 이동**에서 줄마다 소요
시간을 만들어 두고(가중치), 실행 중에는 **실측 속도**로 그것을 보정한다.

| 계층 | 내용 |
|------|------|
| 줄별 추정 | `ProgramTimeEstimator`(Core): 뷰어와 **같은 파서·에뮬레이터**로 프로그램을 훑어 이동마다 `거리 ÷ 이송` 초를 계산하고, 그 값을 **그 이동을 적은 줄**에 붙인다(파서의 블록 번호 → 줄 인덱스 사전). G0 은 `DefaultRapidRate`(3000 mm/min) — 실기의 축 최대속도를 알 필요는 없다(아래) |
| 남은 시간 | `JobEta`(Core): `남은 작업 × 측정된 속도`. 속도는 실행이 만든 값(`경과 ÷ 끝난 작업`)이라 모델의 오차(가속·왕복 지연·가정한 rapid)가 **하나의 배수로 흡수**된다. 게이트: 작업 3초(단, 프로그램의 절반을 넘지 않음) + 경과 2초, 이상치 클램프 3×, 같은 관찰 중복 무시 |
| 모델에 없는 것 | 가속·코너, G4 대기, 스핀들 기동, M6 공구 교체 대기 — 실행이 재는 값이라 위의 속도 보정이 흡수한다(테스트로 고정: `Estimate_IgnoresDwellsAndToolChanges`) |
| 화면 | 상태 표시줄: `실행 시간` 옆에 `남은 hh:mm:ss`(예측 전에는 "계산 중…", 작업 중이 아니면 빈 문자열)와 `예상: hh:mm:ss`(프로그램을 불러오면 즉시, 실행 중에는 실측으로 갱신). 추정은 **UI 스레드 밖**에서 만든다(5만 줄짜리 프로그램) |
| 소유 | 상태는 `JobEtaViewModel`(UI의 Job 기능), 계산은 Core(`JobEta`). `JobViewModel` 이 로드(`Eta.Begin`)·상태(`IsActive`)·진행(`Update`)·새 실행(`Restart`)·언로드(`Clear`)를 배선한다. 등록은 `JobFeature`, 추정기는 Core DI |
| 고정한 테스트 | Core 20(`ProgramTimeEstimatorTests` 9 · `JobEtaTests` 11 — 피드 mm/min 과 인치 프로그램, 줄 귀속, 원호 경로 길이, 캔드 사이클, 게이트·보정·클램프·수렴), 통합 7(`JobEtaViewModelTests` — 로드 시 예상, 진행 시 남은, 미준비 표시, 종료 시 침묵, 되감기, 언로드, **앱 컴포지션 경로**), UI 1(`JobUiTests.TheStatusBar_ShowsTheProgramTime_AndKeepsItInsideTheBar` — 그려진 `남은`·`예상`이 바 **안쪽 경계**를 넘지 않는지까지 단언) |

**실측으로 교정한 것** (시나리오가 옳게 실패해 드러난 것들):
① 끝난 작업이 예측 플래그를 남겨 "실행 중"으로 읽혔다 → `IsActive` 가 꺼지면 예측을 버린다.
② 시뮬레이터 기본 깊이(15)에서는 짧은 프로그램이 통째로 ack 되어 예측이 살아 있는 구간이 없었다
→ 그 시나리오는 `PlanBufferSize = 1`(라인 단위 동기)로 돌린다.
③ 두 개의 긴 컷은 예측이 마지막 ack 몇 ms 안에만 존재했다 → 1초 컷 6개로 페이싱을 잡는다.

파일: `GrblPilot.Core/Job/JobTimeEstimate.cs`·`IProgramTimeEstimator.cs`·`ProgramTimeEstimator.cs`·`JobEta.cs`(신규),
`GrblPilot.Core/Extensions/ServiceCollectionExtensions.cs`(추정기 등록),
`GrblPilot.UI/Features/Job/JobEtaViewModel.cs`(신규)·`JobViewModel.cs`·`JobFeature.cs`,
`GrblPilot.Wpf.App/Shell/StatusBarView.xaml`·`Locale/Strings.{ko-KR,en-US}.xaml`,
`GrblPilot.UITests/Scenarios/JobUiTests.cs`.

### 3.14 GCode 해석 정확도 — 좌표계 9개 · 공구장 · 흐름 제어 · 매크로 (2026-10-09)

요구(사용자 선택): **G65 매크로 · O-word 흐름 제어 · G59.1~3 · G43 공구장 보정을 실해석으로.**
문서가 "단순 처리"로 남겨 둔 네 항목이다(§3.4 · `docs/gcode-viewer-design.md` §7.2). 네 커밋으로 나눠
진행했고, 각 단계에서 새 실패 테스트를 먼저 세웠다.

| 항목 | 이전 | 지금 |
|------|------|------|
| 작업 좌표계 (G59.1~3) | 컨트롤러가 보고해도 0으로 봤고, 프로그램이 `G59.1`을 선택하면 **그 블록이 무시되어 앞선 좌표계의 오프셋으로 계속 그려졌다.** `#[5221]`~`#[5390]`(좌표계 파라미터)도 **항상 0**이었다 | `WorkCoordinateSystems`(Core)가 시스템 번호(1=G54 … 9=G59.3)의 단일 출처. 에뮬레이터 · 기하 빌더 · 오프셋 테이블 · NGC 파라미터가 아홉 시스템을 같은 번호로 다룬다. `MachineStateView.GetCoordSystem` 의 계약이 어긋나 여섯 개가 죽어 있던 것도 함께 고쳤다 |
| 공구장 보정 (G43) | "오프셋은 외부에서 관리한다"는 주석만 남기고 아무 일도 하지 않았다. H 워드가 토큰에 실리지 않아 무엇을 적용할지 알 수 없었고, G43.1은 오프셋을 **더해 나갔다** | 파서가 H 워드를 실어 보내고, 에뮬레이터가 **공구 테이블**(`IToolLengthSource` — 도구 패널이 제공)에서 그 공구의 길이를 찾아 활성 평면의 공구축에 적용한다(인치 프로그램은 단위 환산). G43.1=설정, G43.2=가산, G49=취소이며 **어느 경우에도 공구는 움직이지 않는다**(프로그램 좌표 재표현) |
| O-word 흐름 제어 | 줄 단위로 읽던 미리보기 · 예상 시간이 서브루틴을 **적힌 자리에서 한 번** 그렸고 반복 · 조건은 **한 번만** 셌다 | `GCodeProgramCompiler`(Core)가 실행 순서로 전개한다 — `sub/endsub` · `while` · `if/elseif/else` · `repeat` · `call/return` · `M98/M99`. 블록은 실행 순서대로 파싱되므로 모달 상태와 파라미터가 실행을 따라간다. 확장하지 않는 것(DO/END, GOTO, BREAK, CONTINUE, ALARM, ERROR, M97)은 **이슈로 보고**한다. 상한(블록 200만 · 깊이 32)이 끝나지 않는 루프와 자기 호출을 끊는다 |
| G65 매크로 | 토큰만 만들어지고 아무 일도 하지 않았다 | 호출 지점에서 전개되고, 인자가 지역 파라미터로 들어간다(A→#1 … Z→#26, FANUC 표). 인자는 **식**으로 읽고(`G65 P1000 X[#1+2]`), 호출은 지역 파라미터(#1~#33)를 저장했다가 돌려준다 — 매크로가 다른 매크로를 불러도 자기 인자를 잃지 않는다 |

**함께 고친 결함 둘** (해석이 파라미터를 읽고 요구하면서 드러났다)

| 증상 | 원인 | 수정 |
|------|------|------|
| `#1 = 5`처럼 **등호 앞뒤에 공백이 있으면 대입이 통째로 무시**되고, 이후 `X#1`이 파싱되지 않았다(파라미터가 NaN으로 남아) | `ReadSetParameter` 가 숫자를 읽은 자리에서 곧바로 `=` 를 확인했다(공백을 건너뛰지 않음) | 등호 앞뒤의 공백을 건너뛴다. 대입이 아니면 `BadNumberFormat` 을 돌려준다 |
| 잘못된 식(`[1 +]`, `[`)이 **예외(IndexOutOfRange)를 던져** 뷰어 적재(백그라운드 스레드)를 죽였다 | 평가기가 NUL로 끝나는 C 문자열을 걷던 코드라 줄 끝을 넘어 읽었다 | 줄 끝을 넘으면 `ExpressionSyntaxError` 로 돌려준다 |

**호출이 한 일의 귀속**: 서브루틴 · 매크로가 한 일은 **호출한 줄**에 붙는다 — 송신기가 세는 줄과 목록
하이라이트 · 잡 리포트의 시간이 일치한다(`GCodeProgram.TryGetSourceLine`).

**의도적으로 넣지 않은 것**(경계)

- **오프셋 패널에는 G59.1~3을 넣지 않았다**: 실측으로 컨트롤러(GrblSimulator)는 G54~G59만 저장 · 보고하고
  `G10 L2 P1~6` 만 받는다 — 넣으면 "눌러도 저장되지 않는" 버튼이 된다. 해석 계층만 아홉 시스템을 안다
  (프로그램이 `G59.1`을 쓰면 그 시스템으로 자리를 옮겨 그린다. 컨트롤러가 보고하지 않으면 오프셋 0).
- **컨트롤러가 보고하는 TLO**(`$#` 의 공구장)는 다루지 않았다: 우리가 말하는 컨트롤러의 `$#` 응답에 그 줄이
  없다(`GrblSimulator/ResponseBuilder.GetNgcParameters` — G54~G59 와 G92 만). G43은 **앱의 공구 테이블**에서 온다.
- `O100 call [args]` 의 위치 인자는 전달하지 않는다(G65만 인자를 나른다). 흐름 짝짓기는 라벨이 아니라
  중첩으로 하므로 **라벨 불일치는 보고하지 않는다**.
- 흐름 이슈(`GCodeProgram.Issues`)는 아직 화면에 표시하지 않는다 — Core에서 보고되고 테스트로 고정됐다.

**고정한 테스트**: Core **707**(좌표계 파라미터 · 공구장 9 · 프로그램 컴파일 15 · 매크로 9 · 파라미터 대입 5 ·
식 오류 4 · 좌표계/빌더/모델 갱신), 통합 **316 통과 / 1 skip**(도구 패널이 `IToolLengthSource` 의 출처 ·
기능 모듈이 자기 계약까지 소유), UI **146**.

파일: `GrblPilot.Core/GCode/WorkCoordinateSystems.cs`(신규), `GrblPilot.Core/GCode/Program/`(신규 6 —
`GCodeProgram` · `GCodeFlowScanner` · `GCodeProgramCompiler` · `GCodeFlowMarker` · `GCodeFlowLimits` ·
`IGCodeProgramCompiler`), `GrblPilot.Core/GCode/Viewer/`(`WorkOffsetSource` · `IWorkOffsetSource` ·
`GCodeEmulator` · `GCodeEmulator.Coordinates` · `GCodeEmulator.ToolLength`(신규) · `GCodeGeometryBuilder` ·
`IGCodeEmulator` · `ViewerProgramLoader` · `IToolLengthSource`(신규) · `NullToolLengthSource`(신규)),
`GrblPilot.Core/GCode/Tokens/GCToolOffset.cs`, `GrblPilot.Core/GCode/Parsing/{GCodeParser,IGCodeParser}.cs`,
`GrblPilot.Core/Expressions/{NGCExprTokenizer,INGCExpressionEvaluator}.cs`,
`GrblPilot.Core/Machine/{MachineStateView,MachineModelUpdater}.cs`, `GrblPilot.Core/Job/ProgramTimeEstimator.cs`,
`GrblPilot.Core/Extensions/ServiceCollectionExtensions.cs`, `GrblPilot.UI/Features/Tools/{ToolViewModel,ToolsFeature}.cs`.

---

## 4. Git 상태

- 최신 커밋 (링크 감시 + 뷰어 하네스 + 시뮬레이터 계측, 2026-10-05):

```
488823f test(e2e): 링크가 끊겨도 UI가 살아 있음을 실기 경로로 고정한다
7ec18ac feat(core): 컨트롤러가 응답을 끊어도 UI가 멈추지 않게 링크 감시기를 둔다
123be51 test(sim): ok 응답 로그에 플래너 버퍼 대기 시간을 분리해 남긴다
4e6bbc5 test(sim): 문자 명령(!,~) 수신 경로를 시뮬레이터 로그에 기록한다
85f0e12 feat(viewer): G코드 주입·실행 라인 통지로 뷰어를 단독 검증하는 하네스 앱을 추가한다
3339e96 fix(ui): 일시정지 상태에서 사이클 시작 버튼이 죽어 재개할 수 없던 문제
```

- **워킹트리**: 위 커밋 반영 후 변경 0건(본 문서 커밋 포함). 미추적 잔여는 벤더 로컬 클론
  5종(`Vector-master/`, `toggle-switch-control-master/`, `websocket-sharp/`, `helix-toolkit/`,
  `AForge2.2.5/`)과 `.reasonix/`, `c/` 뿐이다.
- 원격(`origin` = `terjeio/ioSender`)은 **push하지 않았다.**

---

## 5. 부속 산출물

| 경로 | 설명 |
|------|------|
| `GrblSimulator/` | TCP 기반 Grbl/GrblHAL 시뮬레이터 (자체 테스트 + 프로토콜 문서) |
| `GrblPilot.ViewerHarness/` | **뷰어 단독 검증 앱** — G코드 주입(1천/1만/5만줄), 실행 라인 통지, FPS 계기판, 뷰어 명령, `링크 침묵`·`긴 이동 15초` 재현 |
| `Locale/ko-KR/` | 한국어 번역 CSV 8종 |
| `build_iosender.bat` | 구 `ioSender.sln` MSBuild 배치 |
| `test_gcode.nc` | Avalonia 앱 DEBUG 자동 로드용 픽스처 |

---

## 6. 권장 다음 작업

1. ~~**3D 뷰어 경로 연결**~~ — **완료(2026-10-04, §3.6)**. 파서·에뮬레이터·기하·카메라·뷰포트에
   더해 기계 모델·작업 영역·대용량 드로잉까지 연결됐고, 잔여 정확도 항목도 두 묶음으로 조치했다
   (G68 회전 중심·평면, `R` 워드 아크, G28/G30/G92 publish·배치, 좌표계 삼각대·뷰 큐브).
   남은 것은 G65·O-word 와 G59.1~3 뿐이다(`docs/gcode-viewer-design.md` §7.2·§7.6).
2. **파서 실기 검증** — ~~G65 매크로, O-word 흐름 제어, G43 공구장 보정 등은 아직 단순 처리다~~
   **해석 완료(2026-10-09, §3.14)**. 남은 단순 처리: 커터 반경 보정(G41/G42 — 지금은 G40만 알고
   G41/G42 블록은 토크나이저가 거부한다), G96 CSS 회전수, 나사 사이클(G76/G84), `O100 call` 의 위치
   인자. (G18/G19 평면 아크는 조사 결과 정확했고 회귀 테스트로 고정했다 — §3.6.) 실기 컨트롤러와
   대조 검증이 필요하다.
3. ~~**고아 뷰 스텁 구현**~~ — ~~스텝 교정 마법사~~ **완료(2026-10-05, §3.1)**, ~~Trinamic·PID 튜너~~
   **삭제(2026-10-08, §3.1)**. 남은 고아 뷰 없음.
4. ~~**`IMachineState` 연결 또는 제거 결정**~~ — **연결(2026-10-04, §3.6)**.
   `MachineModelUpdater` 가 상태 보고로 채우고, 뷰어가 travel 을 읽는다.
5. **미검증 영역 계속 점검** — 지금까지 발견한 결함은 모두 테스트가 없던 곳에
   있었다(`GrblStateParser`, `JobRunner`, `GrblFirmwareInfo`). 남은 곳으로는
   `GcodeBoundingBox`, `Macro`, `GCodeValidator` 심화 등이 있다.
6. **벤더 의존성 관리 결정** — `Vector-master` 등 로컬 클론 5종.
7. **저장소 정리** — `c/` 스크래치 제거: `Remove-Item -Recurse -Force c`.
8. **`architecture-redesign.md` 정합성** — Phase 1~5가 문서상 완료로 표기되지만
   §3.4처럼 실제로는 미완인 항목이 있다. 로드맵을 실제 상태로 갱신할 것.

---

*이 문서는 스냅샷이며, 코드 변경 시 §0~§2의 검증 결과를 재실행하여 갱신할 것.*
