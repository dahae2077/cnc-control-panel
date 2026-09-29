# ioSender 프로젝트 현황 (스냅샷)

> **기준 리비전**: `7adaf7c` (업스트림 2.0.47) + v3.0 커밋 11건
> **스냅샷 일자**: 2026-09-29
> **워크스페이스**: `C:\SynologyDrive\Work\ioSenderMod`
> **검증 환경**: .NET SDK (net9.0), Windows/amd64

이 문서는 작업 재개 지점을 파악하기 위한 **현재 상태 기록**이다. 설계는
[`architecture-redesign.md`](architecture-redesign.md)를, 규칙은 루트 `AGENTS.md`를 참고한다.

---

## 0. 한눈에 보기

| 항목 | 상태 |
|------|------|
| 새 솔루션 `ioSender.slnx` 빌드 | ✅ **오류 0** |
| 구 솔루션 `ioSender/ioSender.slnx` 빌드 | ✅ **오류 0** |
| `ioSender.Core.Tests` | ✅ **111 / 111 통과** |
| `ioSender.IntegrationTests` | ✅ **97 통과 / 0 실패 / 1 skip** (98) |
| 전체 테스트 | ✅ **208 통과 / 0 실패 / 1 skip** |
| Avalonia 앱(`ioSender.Avalonia.App`) | ✅ 기동 정상, 런타임 바인딩 오류 0건 |
| 바인딩 정합성 (View ↔ ViewModel) | ✅ 미해결 바인딩 경로 **0건** (수정 전 30건) |
| v3.0 재작성 코드 | ✅ **커밋 완료** (11건, 체크포인트 확보) |
| 고아(미사용) 뷰 | 🟡 **14개 → 7개** (§3.1) |
| 레거시 변경분 | 🟡 수정 138건 / 삭제 11건 **미커밋** (§4) |

---

## 1. 솔루션 구조 — 구/신 2개 체제 병존

| 솔루션 | 프로젝트 수 | 진입 앱 | 상태 |
|--------|------------|---------|------|
| `ioSender.slnx` (v3.0 재작성) | 7 | `ioSender.App`(WPF) / `ioSender.Avalonia.App`(Avalonia) | 주 개발 대상 |
| `ioSender/ioSender.slnx` (v2.0 레거시) | 12 | `ioSender/ioSender/ioSender.csproj` | 유지보수 |
| `ioSender XL/ioSender XL.slnx` (레거시 XL) | 12 | `ioSender XL/ioSender XL.csproj` | 유지보수 |

```
ioSender.App (WPF)  /  ioSender.Avalonia.App (Avalonia)
        └─ ioSender.UI ──┐
                         ├─ ioSender.Core            (net9.0, 순수 .NET)
        ioSender.Infrastructure ─┘
```

> ⚠️ `ioSender.Core`는 `Vector-master/`(RP.Math)를 `ProjectReference`로 참조한다.
> 이 폴더는 **업스트림에 없는 로컬 클론**(자체 `.git` 보유)이므로 커밋에서 제외했다.
> 클론 없이 새로 받으면 `ioSender.Core`가 빌드되지 않는다.

---

## 2. 이번 세션 작업 내역

### 2.1 Avalonia 앱 진단·수정

앱은 기동은 되지만 **사용 불가 수준**이었다. 원인은 View와 ViewModel의 **계약 불일치**.

| 지표 | 수정 전 | 수정 후 |
|------|--------|--------|
| 정적 바인딩 감사 — 없는 바인딩 경로 | 30건 (5개 뷰) | **0건** |
| 런타임 바인딩 오류 (MainWindow 전체 렌더) | 17건 | **0건** |
| `ioSender.IntegrationTests` | 46 통과 / 15 실패 | **97 통과 / 0 실패** |

- **E2E 하네스 복구**: 컨버터를 공용 `ResourceDictionary`(`Converters/Converters.axaml`)로 분리해
  `App.axaml`과 headless `TestApp`이 공유. 누락 서비스 등록, 탭 인덱스 정정.
- **View 수정(이름/케이싱)**: `JobView`(`MPosX`→`MposX`, `WPosX`→`PosX`, `StateText`→`GrblState`),
  `ToolView`(`Number`→`ToolNumber`), `AppConfigView`(Baud `ComboBox`를 `ItemsSource` 방식으로).
- **ViewModel 확장(누락 기능)**: `OffsetViewModel`(SelectOffset/CancelOffset/SetToCurrent/
  Current*/OffsetA/SelectedOffsetName), `AppConfigViewModel`(테마·포트·보드레이트·조그 설정 7종 +
  영속화), `JobViewModel.ResetCommand`, `ToolEntry`(LengthOffset/DiameterOffset/ToolType/Comment).
- **실제 결함**: 중앙 서브탭이 `<DockPanel DataContext="{Binding Job}">`로 스코프되어
  **GCode 프로그램 탭과 콘솔 탭이 `JobViewModel` 기준으로 바인딩**돼 있었다 → 스코프 제거.
  회귀 테스트 추가 후 버그를 재주입해 **테스트가 실제로 실패함을 확인**.

### 2.2 테스트 인프라 결함 수정

| 문제 | 원인 | 조치 |
|------|------|------|
| `SerialCommunicationStream.PurgeQueue()` 예외 | 포트가 생성됐지만 **닫힌** 상태에서도 `DiscardInBuffer()` 호출 | `if (_serialPort?.IsOpen == true)` 가드 (같은 클래스의 다른 메서드와 동일 패턴) |
| `StreamFactoryTests` 등 환경 의존 | 테스트가 `"COM1"` 사용 → **빌드 머신에 COM1 실존**, xUnit 병렬 실행으로 클래스 간 **경합** | 존재할 수 없는 포트명(`COM_NONEXISTENT`)으로 교체 |

### 2.3 고아 뷰 정리 (14개 → 7개)

**제거 (3)** — 인라인 버전이 완전한 상위 집합임을 확인 후 삭제:

| 뷰 | 근거 |
|----|------|
| `CoolantControl` | `IsEnabled=False` 읽기 전용 체크박스 (인라인은 동작하는 ToggleButton + 커맨드) |
| `FeedControl` | 슬라이더만, 리셋 커맨드 없음 |
| `SpindleControl` | 표시 + 슬라이더, CW/CCW/Off 커맨드 없음 |

**편입 (4)** — 다이얼로그 인프라 신설 후 메뉴에 배선:

| 뷰 | 연결 지점 |
|----|----------|
| `ConnectionView` | 메뉴 "연결 > 연결 설정..." |
| `AboutView` | 메뉴 "도움말 > 정보(_A)" |
| `ErrorsAndAlarmsView` | 메뉴 "도움말 > 에러/알람 코드(_E)" |
| `LanguageView` | 메뉴 "언어 > 언어 설정..." (하드코딩 항목 대체) |

도입한 구조 (AGENTS.md의 "코드비하인드 로직 금지" 준수):

```
ioSender.UI/Services/IWindowService.cs      # 다이얼로그 표시 계약 (프레임워크 비의존)
ioSender.UI/Services/IClosableDialog.cs     # 창이 스스로 닫기를 요청하는 계약
ioSender.UI/Services/NullWindowService.cs   # 기본 안전 구현 (경고 로그)
ioSender.UI/ViewModels/ToolWindowsViewModel.cs   # 창 열기 커맨드 4종
ioSender.Avalonia.App/Services/WindowService.cs  # ViewModel → View 매핑 후 다이얼로그 표시
```

---

## 3. 남은 문제

### 3.1 고아 뷰 7개 — 결정 필요

**(A) 정보가 상호 보완적인 뷰 4개** — MainWindow 인라인에 **없는 정보**를 보유:

| 뷰 | 인라인에 없는 부분 |
|----|------------------|
| `JobControl` | `FileName`, `CurrentLine`/`TotalLines`, `ToolIndex` |
| `StatusView` | `PlanBufferAvailable`/`RxBufferAvailable` |
| `MDIView` | `CycleStartCommand`/`FeedHoldCommand`/`IsSending` |
| `JobView` | Status+Job 통합 작업화면 (203줄) |

→ 인라인에 정보를 보강해 흡수할지, 별도 탭/창으로 편입할지 결정 필요.

**(B) "추후 구현" 스텁 3개** — 배선하지 않음:

| 뷰 | 상태 |
|----|------|
| `PIDLogView` | 헤더가 "PID 튜너 — 추후 구현", `IsVisible` 기본 false |
| `StepperCalibrationViewModel`→`StepperCalibrationView` | "스테퍼 모터 보정 마법사 — 추후 구현" |
| `TrinamicView` | "Trinamic 모터 드라이버 튜너 — 추후 구현" |

→ 스텁에 메뉴를 붙이면 죽은 메뉴가 되므로 보류. 실제 구현 시 배선 필요.

### 3.2 UI 스텁 / 미구현 지점

- `MainWindow.axaml`: `Command` 없는 `MenuItem` 6개(파일 > 콘솔 열기, 카메라 2개, 도움말 > 위키/사용 팁), `IsEnabled="False"` 요소 다수.
- 3D 뷰 탭·선반 마법사 탭은 안내 텍스트만 표시.
- `AppConfigViewModel`의 테마 설정은 **저장만** 되고 실제 테마 전환 미적용.
- WPF 앱(`ioSender.App`)은 `WindowService` 미구현 → 기본 `NullWindowService`(경고 로그).
  WPF `MainWindow`에는 메뉴 자체가 없어 회귀는 없다.

---

## 4. Git 상태

**이번 세션 커밋 11건** (모두 v3.0 범위, 레거시 미포함):

```
768ddd7 test: 보조 창 배선 테스트 추가
b62a11b feat(avalonia): WindowService 추가 및 미배선 메뉴 연결
9a9bbbb feat(ui): 다이얼로그 서비스와 보조 창 ViewModel 추가
259e9ba refactor(ui): 미사용 고아 컨트롤 3종 제거
c6d43ed test: Core / 통합 / UI 테스트 프로젝트 추가
646c0e8 feat(app): WPF 및 Avalonia 앱과 DI 호스트 추가
78ff2f8 feat(ui): ioSender.UI ViewModels 추가
4493af2 feat(infra): ioSender.Infrastructure 통신 구현 추가
18e1eb5 feat(core): ioSender.Core 순수 비즈니스 로직 추가
0296931 build: v3.0 솔루션 파일(ioSender.slnx) 추가
9ade253 docs: v3.0 아키텍처 재설계 및 프로젝트 현황 문서 추가
```

**미커밋 잔여**:

| 구분 | 건수 | 내용 |
|------|------|------|
| 수정(M) | 138 | 구 프로젝트 전반 (진단/에러처리 보강, csproj 정리) |
| 삭제(D) | 11 | `Media/Sender*.png` 9종 + 구 `.sln` 2종 |
| 미추적(??) | 18 | 벤더 로컬 클론, `GrblSimulator/`, `Locale/ko-KR/`, `c/` 등 |

> 🔴 `readme.md`가 삭제된 `Media/*.png` 9개를 여전히 참조 → 이미지 깨짐.

---

## 5. 코드 규칙 준수 (`AGENTS.md` 500줄 원칙)

- 이번 세션 수정·신규 파일 모두 **500줄 이내** (최대: `MainWindow.axaml` 465줄).
- v3.0 잔여 초과 파일 **1건**: `ioSender.Core/Expressions/NGCExprTokenizer.cs` **546줄**.

---

## 6. 부속 산출물

| 경로 | 설명 |
|------|------|
| `GrblSimulator/` | TCP 기반 Grbl/GrblHAL 시뮬레이터 (자체 테스트 포함) |
| `Locale/ko-KR/` | 한국어 번역 CSV 8종 |
| `build_iosender.bat` | 구 `ioSender.sln` MSBuild 배치 |

---

## 7. 저장소 정리 필요 항목

| 항목 | 조치 |
|------|------|
| `c/SynologyDrive/Work/ioSenderMod/...` (절대경로가 폴더명이 된 스크래치 잔해) | 삭제 |
| `Media/*.png` 삭제 → `readme.md` 참조 깨짐 | 복원 또는 readme 수정 |
| `test_gcode.nc`, `Run_ioSender.lnk`, `.reasonix/` | 이전 / `.gitignore` 확인 |
| `ioSender.UITests` (FlaUI, 솔루션 미포함) | 포함 여부 결정 |
| 벤더 로컬 클론 4종 (`Vector-master` 등) | 의존성 관리 방식 결정 (커밋/submodule/문서화) |

---

## 8. 권장 다음 작업

1. **고아 뷰 7개 정리 마무리** (§3.1) — B그룹 4개는 인라인 보강 또는 편입, 스텁 3개는 구현 시 배선.
2. **레거시 변경분 리뷰·커밋** — 수정 138건 검토, `Media/` 복원.
3. **UI 스텁 배선** (§3.2) — 남은 메뉴 6개에 `Command` 연결.
4. **테마 전환 실제 적용** — `AppConfigViewModel.IsDarkTheme` → `Application.RequestedThemeVariant`.
5. **`NGCExprTokenizer.cs`(546줄) 분할**.
6. **로드맵 정합성** — `architecture-redesign.md` Phase 1~5 사실상 완료. 잔여는 Phase 6.

---

*이 문서는 스냅샷이며, 코드 변경 시 §0~§3의 검증 결과를 재실행하여 갱신할 것.*