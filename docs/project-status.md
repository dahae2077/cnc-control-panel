# ioSender 프로젝트 현황 (스냅샷)

> **기준 리비전**: `7adaf7c` (업스트림 2.0.47) + v3.0 커밋 16건
> **스냅샷 일자**: 2026-09-30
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
| `ioSender.IntegrationTests` | ✅ **105 통과 / 0 실패 / 1 skip** (106) |
| 전체 테스트 | ✅ **216 통과 / 0 실패 / 1 skip** |
| Avalonia 앱(`ioSender.Avalonia.App`) | ✅ 기동 정상, 런타임 바인딩 오류 0건 |
| 바인딩 정합성 (View ↔ ViewModel) | ✅ 미해결 바인딩 경로 **0건** (수정 전 30건) |
| v3.0 재작성 코드 | ✅ **커밋 완료** (16건) |
| 고아(미사용) 뷰 | 🟡 **14개 → 4개** (§3.1) |
| 레거시 변경분 | 🟡 수정 138건 / 삭제 11건 **미커밋** (§5) |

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

UI 계층이 프레임워크 비의존이 되도록 다음 계약을 `ioSender.UI/Services/`에 두고
Avalonia 앱이 구현한다:

| 계약 | Avalonia 구현 | 용도 |
|------|--------------|------|
| `IWindowService` | `WindowService` | 다이얼로그/창 표시, 앱 종료 |
| `IClosableDialog` | — | 창이 스스로 닫기를 요청 |
| `IThemeService` | `ThemeService` | 라이트/다크 런타임 전환 |
| `IUrlService` | `UrlService` | 외부 링크 열기 |
| (`NullWindowService`) | — | 호스트 미등록 시 안전한 기본값 |

> ⚠️ `ioSender.Core`는 `Vector-master/`(RP.Math)를 `ProjectReference`로 참조한다.
> 이 폴더는 **업스트림에 없는 로컬 클론**(자체 `.git` 보유)이라 커밋에서 제외했다.
> 클론 없이 새로 받으면 `ioSender.Core`가 빌드되지 않는다.

---

## 2. 완료한 작업

### 2.1 Avalonia 앱 진단·수정

앱은 기동은 되지만 **사용 불가 수준**이었다. 원인은 View와 ViewModel의 **계약 불일치**.

| 지표 | 수정 전 | 수정 후 |
|------|--------|--------|
| 정적 바인딩 감사 — 없는 바인딩 경로 | 30건 (5개 뷰) | **0건** |
| 런타임 바인딩 오류 (MainWindow 전체 렌더) | 17건 | **0건** |
| `ioSender.IntegrationTests` | 46 통과 / 15 실패 | **105 통과 / 0 실패** |

- **E2E 하네스 복구**: 컨버터를 공용 `ResourceDictionary`로 분리해 `App.axaml`과
  headless `TestApp`이 공유. 누락 서비스 등록, 탭 인덱스 정정.
- **View 수정**: `JobView`(`MPosX`→`MposX`, `WPosX`→`PosX`, `StateText`→`GrblState`),
  `ToolView`(`Number`→`ToolNumber`), `AppConfigView`(Baud `ComboBox` 타입 불일치).
- **ViewModel 확장**: `OffsetViewModel`(SelectOffset/CancelOffset/SetToCurrent/Current*/OffsetA),
  `AppConfigViewModel`(테마·포트·보드레이트·조그 설정 + 영속화),
  `JobViewModel.ResetCommand`, `ToolEntry`(LengthOffset/DiameterOffset/ToolType/Comment).
- **실제 결함**: 중앙 서브탭이 `DataContext="{Binding Job}"`로 스코프되어 GCode 프로그램 탭과
  콘솔 탭이 `JobViewModel` 기준으로 바인딩돼 있었다 → 스코프 제거 + 회귀 테스트.

### 2.2 테스트 인프라 결함 수정

| 문제 | 원인 | 조치 |
|------|------|------|
| `SerialCommunicationStream.PurgeQueue()` 예외 | 포트가 생성됐지만 **닫힌** 상태에서도 `DiscardInBuffer()` 호출 | `IsOpen` 가드 |
| `StreamFactoryTests` 등 환경 의존 | 테스트가 `"COM1"` 사용 → **빌드 머신에 COM1 실존**, xUnit 병렬 실행으로 경합 | 존재할 수 없는 포트명으로 교체 |

### 2.3 고아 뷰 정리 (14개 → 4개)

삭제/편입을 결정하기 전에 **인라인 구현과 기능을 1:1 대조**했다. 세 번 판정이 뒤집혔고,
그때마다 근거를 확인한 뒤 방향을 수정했다.

| 판정 | 뷰 | 근거 |
|------|----|------|
| **제거** | `CoolantControl`, `FeedControl`, `SpindleControl` | 인라인보다 **기능이 적은 초안** (읽기 전용, 리셋/CW-CCW 커맨드 없음) |
| **편입(교체)** | `MDIView` | 인라인보다 **풍부** — Cycle Start / Feed Hold 실시간 명령, IsSending 잠금 |
| **편입(다이얼로그)** | `ConnectionView`, `AboutView`, `ErrorsAndAlarmsView`, `LanguageView` | 메뉴에 배선 (연결 설정 / 정보 / 에러·알람 / 언어) |
| **흡수 후 제거** | `StatusView`, `JobControl` | 고유 정보(버퍼 레벨, 파일명·라인·툴)만 인라인에 흡수 |

### 2.4 이번에 고친 실제 오동작

| 증상 | 원인 | 수정 |
|------|------|------|
| "되감기" 클릭 시 **파일이 사라짐** | `ResetCommand`가 아니라 `UnloadFileCommand`에 연결 | `ResetCommand`로 교정 |
| "파일 > 종료(_E)"가 **앱을 종료하지 않음** | 상태 문자열만 설정하는 `CloseFileCommand`에 연결 | `ToolWindows.ExitCommand` + `IWindowService.Shutdown` |
| 테마 설정이 **아무 효과 없음** | `OnIsDarkThemeChanged`가 훅 스텁 | `IThemeService`로 `RequestedThemeVariant` 런타임 전환 |
| "콘솔 열기(_O)"가 **동작하지 않음** | 커맨드 미배선 | `GcodeAreaTabIndex` 바인딩 + `OpenConsoleCommand` |
| "위키(_W)"가 **동작하지 않음** | 커맨드 미배선 | `IUrlService`로 브라우저 열기 |
| "사용 팁(_T)"가 **동작하지 않음** | 대상 콘텐츠 없음 | 항목 제거 |

---

## 3. 남은 문제

### 3.1 고아 뷰 4개

| 뷰 | 상태 |
|----|------|
| `JobView` (203줄) | MainWindow Grbl 탭보다 **넓은 통합 화면**(Status+Job). 별도 화면으로 편입할지, 인라인에 흡수하고 제거할지 **제품 판단 필요** |
| `PIDLogView` | 헤더가 "PID 튜너 — 추후 구현", `IsVisible` 기본 false |
| `StepperCalibrationView` | "스테퍼 모터 보정 마법사 — 추후 구현" |
| `TrinamicView` | "Trinamic 모터 드라이버 튜너 — 추후 구현" |

스텁 3개는 실제 구현 시 배선한다.

### 3.2 ⚠️ 잡 실행이 실질 미구현 (중요)

`JobRunner`는 `JobState`만 바꾸고 **Grbl로 아무것도 전송하지 않는다**
(주석: "Full implementation will integrate with IGrblProtocol for streaming").
따라서 하단 바의 **Start / Pause / Stop은 실제로 기계를 제어하지 않는다**.

현재 실제로 동작하는 실시간 제어는 `MDIView`의 Cycle Start / Feed Hold와
`StatusViewModel`의 Home / Unlock / SoftReset뿐이다.
→ 잡 스트리밍 구현은 별도 설계가 필요한 큰 작업이다.

### 3.3 기타 스텁

- 카메라 메뉴 2개: Avalonia 앱에 `CameraView`가 없어 `IsEnabled="False"` 유지.
- 3D 뷰 탭 / 선반 마법사 탭: 안내 텍스트만 표시.
- `MainViewModel.CloseFileCommand` / `StatusText`: 종료 배선 변경으로 미사용 (정리 후보).
- WPF 앱(`ioSender.App`): `WindowService` 미구현 → 기본 `NullWindowService`(경고 로그).
  WPF `MainWindow`에는 메뉴가 없어 회귀는 없다.

---

## 4. 코드 규칙 준수 (`AGENTS.md` 500줄 원칙)

- 이번 세션 수정·신규 파일 모두 **500줄 이내** (최대: `MainWindow.axaml` 476줄).
- v3.0 잔여 초과 파일 **1건**: `ioSender.Core/Expressions/NGCExprTokenizer.cs` **546줄**.
  단순 `partial` 분할은 AGENTS.md의 "partial 지양"과 충돌하므로 하위 구성 요소 추출 설계가 필요하다.

---

## 5. Git 상태

**이번 세션 커밋 16건** (모두 v3.0 범위, 레거시 미포함). 최신 5건:

```
6734819 test: MDIView 편입 / 버퍼 표시 / 메뉴 배선 검증 추가
6c292d9 fix(avalonia): MDIView 편입, 상태/작업 정보 보강 및 메뉴 오동작 2건 수정
54738ca test: 테마 적용 / 링크 / 콘솔 서브탭 배선 테스트 추가
85649e9 feat(ui): 테마 전환 실제 적용 및 도움말/콘솔 메뉴 배선
7092992 docs: 현황 문서 갱신 (테스트 전량 통과, 커밋 체크포인트, 고아 뷰 14 -> 7)
```

**미커밋 잔여**:

| 구분 | 건수 | 내용 |
|------|------|------|
| 수정(M) | 138 | 구 프로젝트 전반 (진단/에러처리 보강, csproj 정리) |
| 삭제(D) | 11 | `Media/Sender*.png` 9종 + 구 `.sln` 2종 |
| 미추적(??) | 18 | 벤더 로컬 클론, `GrblSimulator/`, `Locale/ko-KR/`, `c/` 등 |

> 🔴 `readme.md`가 삭제된 `Media/*.png` 9개를 여전히 참조 → 이미지 깨짐.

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
| 벤더 로컬 클론 4종 (`Vector-master` 등) | 의존성 관리 방식 결정 |

---

## 8. 권장 다음 작업

1. **잡 스트리밍 구현** (§3.2) — Start/Pause/Stop이 실제로 Grbl을 제어하도록 `JobRunner`를
   `IGrblProtocol`에 연결. 현재 가장 큰 기능 공백.
2. **고아 뷰 4개 마무리** (§3.1) — `JobView` 편입/흡수 결정, 스텁 3개 구현 시 배선.
3. **레거시 변경분 리뷰·커밋** — 수정 138건 검토, `Media/` 복원.
4. **미사용 코드 정리** — `CloseFileCommand`/`StatusText` 등.
5. **`NGCExprTokenizer.cs`(546줄) 하위 구성 추출**.

---

*이 문서는 스냅샷이며, 코드 변경 시 §0~§2의 검증 결과를 재실행하여 갱신할 것.*