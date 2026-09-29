# ioSender 프로젝트 현황 (스냅샷)

> **기준 리비전**: `7adaf7c` — "Release 2.0.47, see changelog for details."
> **스냅샷 일자**: 2026-09-29 (Avalonia 앱 진단·수정 + 테스트 전량 통과 반영)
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
| `ioSender.IntegrationTests` | ✅ **87 통과 / 0 실패 / 1 skip** (88) |
| 전체 테스트 | ✅ **198 통과 / 0 실패 / 1 skip** (3회 연속 안정) |
| Avalonia 앱(`ioSender.Avalonia.App`) | ✅ 기동 정상, **런타임 바인딩 오류 0건** |
| 바인딩 정합성 (View ↔ ViewModel) | ✅ **미해결 바인딩 경로 0건** (수정 전 30건) |
| v3.0 재작성 코드 | 🟡 소스 완성도 높음, **전량 미커밋** |
| 저장소 위생 | 🔴 정리 필요 항목 존재 (아래 §7) |

---

## 1. 솔루션 구조 — 구/신 2개 체제 병존

| 솔루션 | 프로젝트 수 | 진입 앱 | 상태 |
|--------|------------|---------|------|
| `ioSender.slnx` (v3.0 재작성) | 7 | `ioSender.App`(WPF) / `ioSender.Avalonia.App`(Avalonia) | 주 개발 대상 |
| `ioSender/ioSender.slnx` (v2.0 레거시) | 12 | `ioSender/ioSender/ioSender.csproj` | 유지보수 |
| `ioSender XL/ioSender XL.slnx` (레거시 XL) | 12 | `ioSender XL/ioSender XL.csproj` | 유지보수 |

### v3.0 의존성 그래프

```
ioSender.App (WPF)  /  ioSender.Avalonia.App (Avalonia)
        └─ ioSender.UI ──┐
                         ├─ ioSender.Core            (net9.0, 순수 .NET)
        ioSender.Infrastructure ─┘
```

> ⚠️ `ioSender.UITests`(FlaUI)는 `ioSender.slnx`에 포함되어 있지 않다. 포함 여부 미결.

---

## 2. Avalonia 앱 진단 및 수정 (완료)

### 2.1 진단 결론

앱은 **기동은 되지만 사용 불가 수준**이었다. 원인은 **View와 ViewModel의 계약 불일치**로,
View가 참조하는 속성/커맨드가 ViewModel에 존재하지 않아 컨트롤이 조용히 죽어 있었다.

| 지표 | 수정 전 | 수정 후 |
|------|--------|--------|
| 정적 바인딩 감사 — 존재하지 않는 바인딩 경로 | **30건** (5개 뷰) | **0건** |
| 런타임 바인딩 오류 (MainWindow 전체 렌더) | **17건** | **0건** |
| `ioSender.IntegrationTests` | 46 통과 / **15 실패** | **87 통과 / 0 실패** |
| 실제 앱 기동 | 정상 | 정상 |

### 2.2 수정 내역

**(A) E2E 하네스 복구 — 테스트를 신뢰할 수 있는 안전망으로**

- `Converters/Converters.axaml` 신설: 컨버터 4종을 공용 `ResourceDictionary`로 분리.
  `App.axaml`과 `TestApp`(headless)이 **동일한 사전을 병합** → 프로덕션과 테스트의 리소스 해석 일치.
- `TestAppBuilder`: `TestApp`이 공용 사전 + `FluentTheme`를 로드하도록 수정.
  (기존에는 `TestApp`이 `App.axaml`을 로드하지 않아 E2E 15건이 전부 `BoolToLedConverter not found`로 실패)
- E2E DI에 누락 서비스 `IMacroEditorService` 등록.
- E2E 탭 인덱스/기대값을 실제 UI에 맞게 정정 (기존 인덱스는 폐기된 레이아웃 기준).

**(B) View 수정 — 이름/케이싱 불일치 (ViewModel 계약에 맞춤)**

| 뷰 | 수정 |
|----|------|
| `JobView.axaml` | `MPosX/Y/Z` → `MposX/Y/Z`, `WPosX/Y/Z/A` → `PosX/Y/Z/A`, `StateText` → `GrblState` |
| `ToolView.axaml` | `Number` → `ToolNumber` |
| `AppConfigView.axaml` | Baud `ComboBox`를 `SelectedItem`+`ComboBoxItem` → `ItemsSource` 방식 (타입 불일치 해소) |

**(C) ViewModel 확장 — 실제 누락 기능 구현**

| 대상 | 추가된 멤버 |
|------|------------|
| `OffsetViewModel` | `SelectedOffsetName`, `SelectOffsetCommand`, `CancelOffsetCommand`, `SetToCurrentCommand`, `OffsetA`, `CurrentX/Y/Z/A` (+ `StatusReportReceived` 구독) |
| `AppConfigViewModel` | `IsLightTheme`, `DefaultPort`, `DefaultBaudRate`, `AvailableBaudRates`, `DefaultJogFeedRate`, `JogStepPresets`, `DefaultJogStepIndex`, `IsJogStepMode`, `IsJogContinuousMode` (+ 영속화) |
| `JobViewModel` | `ResetCommand` (파일을 유지한 채 첫 라인으로 되감기) |
| `ToolEntry` | `LengthOffset`, `DiameterOffset`, `ToolType`, `Comment` |

**(D) 실제 결함 1건 — 잘못된 DataContext 스코프**

`MainWindow.axaml`의 중앙 서브탭을 감싸던 `<DockPanel DataContext="{Binding Job}">` 때문에
**GCode 프로그램 목록 탭과 콘솔 탭이 `JobViewModel` 기준으로 바인딩**되어 둘 다 비어 있었다.
→ 스코프 제거로 해결. 회귀 테스트(`SubTabs_ProgramAndConsole_ResolveAgainstMainViewModel`)를
추가하고, 버그를 일시 재주입해 **테스트가 실제로 실패함을 확인**했다.

**(E) 테스트 인프라 결함 — `ioSender.Core.Tests` 실패 2건 해결**

| 문제 | 원인 | 조치 |
|------|------|------|
| `SerialCommunicationStream.PurgeQueue()` 예외 | 포트가 **생성되었지만 닫힌** 상태에서도 `DiscardInBuffer()`를 호출 → `InvalidOperationException: The port is closed` (실제 버그) | `if (_serialPort?.IsOpen == true)` 가드 — 같은 클래스의 `WriteByte`/`WriteCommand`와 동일 패턴 |
| `StreamFactoryTests` / `SerialCommunicationStreamTests` 환경 의존 | 테스트가 `"COM1"`을 사용했는데 **빌드 머신에 COM1이 실존** → 열려버림. 또 xUnit 병렬 실행으로 두 테스트 클래스가 COM1을 두고 **경합** | 존재할 수 없는 포트명(`COM_NONEXISTENT`)으로 교체, `LastError` 검증 추가 |

두 수정 모두 버그/결함을 일시 재주입해 **테스트가 실제로 실패함을 확인**한 뒤 복원했다.

### 2.3 추가된 테스트 (24건)

`OffsetViewModelTests`(10), `AppConfigViewModelTests`(7), `ToolViewModelTests`(6),
`JobViewModelTests` 확장(2), E2E 회귀(1) — 전부 통과.

---

## 3. 남은 문제

### 3.1 미연결(고아) Avalonia 뷰 14개 — 결정 필요

`MainWindow.axaml`에서 **한 번도 사용되지 않는** 뷰 파일:

```
AboutView        ConnectionView   CoolantControl   ErrorsAndAlarmsView
FeedControl      JobControl       JobView          LanguageView
MDIView          PIDLogView       SpindleControl   StatusView
StepperCalibrationView            TrinamicView
```

Grbl 탭이 작업 시작/정지, 스핀들, 이송 오버라이드, 절삭유, MDI를 **인라인으로** 구현하고 있어
위 뷰들이 중복·미사용 상태다. (오프셋/공구/설정/프로빙 등은 정상 연결됨)
→ 앱 구성에 **편입할지, 제거할지 결정 필요**.

### 3.2 UI 스텁 — 미배선

`MainWindow.axaml`에 `Command` 없는 `MenuItem` 10개, `IsEnabled="False"` 요소 13개,
`Click` 핸들러 0개. 메뉴(파일/연결/카메라/도움말/언어) 대부분이 미배선 상태.

### 3.3 런타임 기능 미구현 지점

- `AppConfigViewModel`의 테마 설정(`IsDarkTheme`)은 **저장만** 되고 실제 테마 전환은 미적용
  (`OnIsDarkThemeChanged`가 훅 스텁, `App.axaml`에 `RequestedThemeVariant="Dark"` 하드코딩).
- 3D 뷰 탭은 "추후 이식" 안내 텍스트만 표시.

---

## 4. Git 상태 — v3.0 전량 미커밋

| 구분 | 건수 | 내용 |
|------|------|------|
| 수정(M) | 138 | 구 프로젝트 전반 (진단/에러처리 보강, csproj 정리) |
| 삭제(D) | 11 | `Media/Sender*.png` 9종 + 구 `.sln` 2종 |
| 미추적(??) | 29+ | **v3.0 전체**, `GrblSimulator/`, `Locale/`, `docs/`, 벤더 폴더 |

> 🔴 `readme.md`가 삭제된 `Media/*.png` 9개를 여전히 참조 → 이미지 깨짐.

---

## 5. 코드 규칙 준수 (`AGENTS.md` 500줄 원칙)

- 수정·신규 파일 모두 **500줄 이내** (최대: `MainWindow.axaml` 465줄).
- v3.0 잔여 초과 파일 **1건**: `ioSender.Core/Expressions/NGCExprTokenizer.cs` **546줄** → 분할 필요.

---

## 6. 부속 산출물

| 경로 | 설명 |
|------|------|
| `GrblSimulator/` | TCP 기반 Grbl/GrblHAL 시뮬레이터 (자체 테스트 포함) — 실기 없이 통합 검증용 |
| `Locale/ko-KR/` | 한국어 번역 CSV 8종 |
| `docs/architecture-redesign.md` | v3.0 재설계 문서 (Phase 1~6 로드맵 + ADR 5건) |
| `build_iosender.bat` | 구 `ioSender.sln` MSBuild 배치 (경로 하드코딩) |

---

## 7. 저장소 정리 필요 항목

| 항목 | 설명 | 조치 |
|------|------|------|
| `c/SynologyDrive/Work/ioSenderMod/...` | 절대경로가 폴더명이 된 스크래치 잔해 (`_translate_probing.py` 등) | 삭제 |
| `Media/*.png` 삭제 | `readme.md` 참조 깨짐 (§4) | 복원 또는 readme 수정 |
| `test_gcode.nc`, `Run_ioSender.lnk` | 루트 방치 | 이전/무시 |
| `.reasonix/` | 에이전트 런타임 산출물 | `.gitignore` 확인 |
| `ioSender.UITests` | 솔루션 미포함 | 포함 여부 결정 |

---

## 8. 권장 다음 작업

1. **v3.0 커밋 분리** — 미추적 상태인 신 아키텍처를 논리 단위로 커밋
   (설계 문서 → Core → Infrastructure → UI → App → Tests). 현재 테스트가 전량 통과하므로 이력이 깨끗하게 남을 최적 시점.
2. **고아 뷰 14개 정리 방향 결정** (§3.1) — 앱 구성에 편입 or 제거.
3. **UI 스텁 배선** (§3.2) — 메뉴/버튼에 `Command` 연결.
4. **레거시 변경분 리뷰** — 수정 138건 검토·커밋, `Media/` 복원.
5. **`NGCExprTokenizer.cs`(546줄) 분할**.
6. **로드맵 정합성** — `architecture-redesign.md` Phase 1~5는 사실상 완료. 실제 잔여 구간은 Phase 6(플러그인 이전, XL 마이그레이션, 문서화).

---

*이 문서는 스냅샷이며, 코드 변경 시 §0~§2의 검증 결과를 재실행하여 갱신할 것.*