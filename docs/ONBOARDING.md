# GrblPilot 온보딩 — 처음 보는 사람이 30분에 파악하는 지도

이 문서는 저장소를 처음 여는 사람을 위한 안내입니다. **무엇을 만드는 제품인지 → 어디에 무엇이 있는지 →
어떻게 빌드하고 확인하는지 → 어떤 규칙을 지켜야 하는지** 순서로 훑습니다.
모든 내용은 이 저장소의 실제 파일을 열어 확인한 것입니다.

## 30초 요약

- **GrblPilot** 은 Grbl/GrblHAL 컨트롤러로 **GCode를 전송하는 C# / .NET 10 데스크톱 앱**입니다.
- UI는 **WPF 단일 헤드**(`GrblPilot.App`)입니다. Avalonia 헤드는 없습니다.
- 원본은 **ioSender**(WPF, v2.x — Io Engineering, Terje Io)의 **BSD 3-clause** 코드이며, 이 저장소는
  그 v3 재작성 프로젝트입니다. 수정 시 저작권 헤더를 유지합니다.
- 사용자(오퍼레이터)가 하는 일: 컨트롤러에 연결 → GCode 프로그램을 열어 뷰어로 확인 → 사이클 시작으로
  스트리밍 → 상태(DRO·오버라이드·알람)를 보며 개입(홀드·정지·조그·MDI).
- 앱은 **송신기**입니다. 잡을 스트리밍하는 중에 앱을 강제 종료해도 컨트롤러는 계속 움직입니다.

## 프로젝트 구성

솔루션은 `GrblPilot.slnx` 이며, 그 안에 **제품 5개 + 테스트 3개**가 있습니다.
`GrblPilot.Simulator` 는 **slnx 밖**의 독립 구성요소입니다(테스트만 `Tests/` 아래에 있습니다).

| 프로젝트 | TFM | 역할 |
|----------|-----|------|
| `GrblPilot.Core` | `net10.0` | 순수 비즈니스 로직 — GCode 파싱·뷰어 기하, Grbl 프로토콜·상태, 기계 상태, 잡 러너. **UI 프레임워크 의존 없음** |
| `GrblPilot.Infrastructure` | `net10.0` | 통신 구현체 — Serial · Telnet · WebSocket (`ICommunicationStream` 구현) |
| `GrblPilot.UI` | `net10.0` | ViewModel + 서비스 계약. **UI 프레임워크 무의존** (CommunityToolkit.Mvvm만) |
| `GrblPilot.App` | `net10.0-windows` | WPF 뷰 + Generic Host — **단일 UI 헤드** (`WinExe`) |
| `GrblPilot.ViewerHarness` | `net10.0-windows` | 뷰어 단독 하네스 — G코드 주입·FPS 계기판 (`WinExe`) |
| `Tests/GrblPilot.UnitTests` | `net10.0` | Core + Infrastructure 단위 테스트 |
| `Tests/GrblPilot.IntegrationTests` | `net10.0` | 순수 통합(ViewModel·서비스·조합) — 창은 띄우지 않음 |
| `Tests/GrblPilot.UITests` | `net10.0-windows` | 실기 경로 시나리오 — in-process 시뮬레이터 + 실제 TCP + 실제 창(비활성) |
| `GrblPilot.Simulator` | `net10.0` | TCP 기반 가상 GrblHAL 컨트롤러 (`Exe`, slnx 밖) |
| `Tests/GrblPilot.Simulator.Tests` | `net10.0` | 시뮬레이터 단위 테스트 (slnx 밖) |

프로젝트 참조(실제 `csproj` 기준):

```
GrblPilot.App ──┬── GrblPilot.UI ──┬── GrblPilot.Core
                │                  └── GrblPilot.Infrastructure ── GrblPilot.Core
                └── GrblPilot.Infrastructure, GrblPilot.Core
GrblPilot.ViewerHarness ── App, UI, Infrastructure, Core
Tests/GrblPilot.UnitTests ── Core, Infrastructure
Tests/GrblPilot.IntegrationTests ── Core, Infrastructure, UI
Tests/GrblPilot.UITests ── App, ViewerHarness, UI, Core, Simulator
```

핵심 패키지(Central Package Management 아님 — 각 `csproj`에 직접 기재):
`CommunityToolkit.Mvvm 8.4.2`, `Microsoft.Extensions.* 10.0.0`, `System.IO.Ports 10.0.0`,
테스트는 `xunit` · `NSubstitute` · `FluentAssertions` · (`UITests`만 `Xunit.StaFact`).
벡터 수학은 외부 라이브러리 없이 BCL `System.Numerics`(`Vector3`·`Vector2`, float)로 씁니다.

## 빌드와 테스트

필요 도구: **.NET 10 SDK** (`dotnet --version` → 이 저장소에서 확인한 값 `10.0.302`) + PowerShell 7 (`pwsh`).

```bash
# 빌드
dotnet build GrblPilot.slnx

# 빌드 → 앱 실행 (실행 중 인스턴스를 먼저 강제 종료한다 — 아래 "함정" 참조)
pwsh agent/tools/build-and-run.ps1
pwsh agent/tools/build-and-run.ps1 -Detached   # 에이전트/스크립트가 띄울 때 (셸이 자식을 회수하지 않게)
pwsh agent/tools/build-and-run.ps1 -NoStart    # 빌드만 (이어서 dotnet test 를 돌릴 때)
pwsh agent/tools/build-and-run.ps1 -Stop       # 실행 중 인스턴스 종료만

# 시뮬레이터 + 앱을 함께 띄워 수동 디버깅 (-Stop 으로 정리)
pwsh agent/tools/run-app-with-simulator.ps1
pwsh agent/tools/run-app-with-simulator.ps1 -PlanBufferSize 15

# 뷰어 단독 하네스 (포커스를 가져가지 않음) — FPS 계기판
dotnet run --project GrblPilot.ViewerHarness
dotnet run --project GrblPilot.ViewerHarness -- --measure=50000:10

# 테스트
dotnet test Tests/GrblPilot.UnitTests
dotnet test Tests/GrblPilot.IntegrationTests
dotnet test Tests/GrblPilot.UITests
dotnet test Tests/GrblPilot.Simulator.Tests/GrblPilot.Simulator.Tests.csproj
```

- **변경에 관련된 테스트만** 돌립니다. `dotnet test GrblPilot.slnx` 는 편의 명령일 뿐,
  작은 수정마다 전체 스위트(특히 UI)를 도는 규칙은 없습니다.
- 테스트 파일 수(이 저장소에서 확인한 시점): UnitTests 77 · IntegrationTests 47 · UITests 52 ·
  Simulator.Tests 10 (`.cs` 기준, `bin/`·`obj/` 제외).
- `Tests/GrblPilot.UITests` 는 `GrblPilot.Simulator` 를 **테스트 프로세스 안에서** 임시 포트로 띄우고,
  실제 조합 루트(`AddGrblPilotApp()`)의 창을 `ShowActivated=false` 로 렌더한 뒤 **실제 TCP** 로 연결합니다.
  모든 시나리오는 **바인딩 경고 0** 을 단언하고, 실패하면 디버그 번들
  (`failure.txt` · `log.txt` · `state.txt` · `screen.png`)을 `%TEMP%\grblpilot-e2e\…` 에 남깁니다
  (`GRBLPILOT_E2E_ARTIFACTS` 로 위치 지정 가능).
- UI 검증의 **기본 수단은 in-process 하네스**입니다. 실기 창을 앞으로 올리는
  `agent/tools/screenshot-app.ps1` 는 포커스를 훔치므로 **사용자 허락 후에만** 씁니다.

## 어디에 무엇이 있는가

### 저장소 최상위

```
GrblPilot.slnx        솔루션 (제품 5 + 테스트 3)
AGENTS.md             에이전트·사람 공통 규칙 (작업 시작 전 필독)
readme.md             제품 소개·명령 요약
LICENSE               BSD 3-clause (ioSender / Io Engineering 귀속)
GrblPilot.*/          제품 코드 (Core · Infrastructure · UI · App · ViewerHarness · Simulator)
Tests/                모든 테스트 (UnitTests · IntegrationTests · UITests · Simulator.Tests)
agent/                에이전트 부속물 — tools/ scripts · specs/ 명세 · assets/ GCode 픽스처 · scratch/ (커밋 금지)
docs/                 사용자 보고서 자리 (이 문서 포함). 에이전트는 검증을 위해 읽지 않습니다
```

`bin/`·`obj/`·`*.log`·`/agent/scratch/`·`/.reasonix/` 는 `.gitignore` 대상입니다.
**루트에는 새 파일을 만들지 않습니다** — 자리가 정해져 있습니다(규칙은 `AGENTS.md`).

### `GrblPilot.Core` — 로직은 전부 여기

| 폴더 | 내용 |
|------|------|
| `GCode/Parsing/` | `GCodeTokenizer` → `GCodeParser`(`IGCodeParser`) → `GCodeModalState`, `GCodeValidator` |
| `GCode/Tokens/` | `GCodeToken` 기반 토큰 타입 — `GCArc`, `GCLinearMotion`, `GCCannedCycle`, `GCToolOffset`, `GCComment` … |
| `GCode/Program/` | `GCodeProgramCompiler` — 실행 순서·플로우(`GCodeFlowScanner`, `GCodeFlowLimits`) |
| `GCode/Viewer/` | `GCodeEmulator`(+`Motion`/`Curves`/`Canned`/`Coordinates`/`ToolLength` partial), `ToolpathProjector`·`ToolpathProjection`(클립·스트라이드), `ViewerCamera`, `ToolpathTimeline` |
| `Grbl/` | `GrblProtocol`(`IControllerProtocol`), `GrblCommandBuilder`, `GrblStateParser`·`GrblStateReport`, `GrblSettingParser`/`Serializer`, `CommandArbiter`, `GrblConstants` |
| `Job/` | `IJobRunner` → `JobRunner`, `GCodeStreamer`(정지-대기 흐름제어), `ProgramTimeEstimator`, `JobEta` |
| `Machine/` | `IMachineState` · `MachineState` · `MachineModelUpdater`(상태보고 → 모델 미러) |
| `Communication/` | `ICommunicationStream`(전송 계약), `ILinkWatchdog`/`LinkWatchdog`, `NullCommunicationStream` |
| `Protocol/` | 컨트롤러 중립 계약 — `IControllerProtocol`, `ControllerState`, `ControllerSetting`, `JogCommand` |
| `Expressions/` | NGC 식 평가기 (`NGCExprParser`/`Tokenizer`/`Evaluator`/`Builtins`) |
| `Probing/` · `Milling/` · `Lathe/` · `Macros/` | 프로빙 러너, 밀링·선반 프로그램 생성기/미리보기, 매크로 러너·저장소 |
| `Diagnostics/` | `IDiagnosticsService`(치명 오류), `IMessageBoxService`, `IHealthCheck` |

### `GrblPilot.Infrastructure` — 전송 수단

`StreamFactory` 가 `Serial` · `Telnet` · `WebSocket` 을 고르고(`IStreamConnector`),
`CommunicationService` 가 `Comms.com` 시대의 전역 싱글톤을 대체합니다. `JsonMacroStore` 가 매크로 파일 저장입니다.

### `GrblPilot.UI` — ViewModel + 서비스 계약

- `Features/` 아래 기능마다 폴더가 있고, 각 폴더가 **자기 등록을 소유**합니다:
  `ConnectionFeature` · `MachineStatusFeature` · `JogFeature` · `ProbingFeature` · `JobFeature` ·
  `MdiFeature` · `MacroFeature` · `ConsoleFeature` · `OffsetsFeature` · `ToolsFeature` ·
  `LatheFeature` · `MillingFeature` · `SettingsFeature` · `AppConfigFeature` · `ViewerFeature` ·
  `ToolWindowsFeature` — 목록은 `Features/FeatureModules.cs` **한 곳**에 있습니다.
- `Features/IFeatureModule.cs` — 기능의 계약(`Name`, `Register(IServiceCollection)`).
- `Shell/` — `MainViewModel`(창 크롬·탭·메뉴), `IShellFeatures`/`ShellFeatures`(`Require<T>`/`Optional<T>`).
- `Services/` — `IWindowService`, `IFileDialogService`, `IClipboardService`, `IThemeService`,
  `ILocalizationService`, `IUiDispatcher`, `IUrlService`, `IShellNavigation`, `IModalState`.
- `Controls/` — 프레임워크 무의존 공용 로직(`NumericFieldViewModel`, `LineFollowController`).

### `GrblPilot.App` — WPF 헤드

| 위치 | 내용 |
|------|------|
| `Extensions/ServiceCollectionExtensions.cs` | **유일한 컴포지션 루트** — `AddGrblPilotApp()` = Core + Infrastructure + UI + Host |
| `Shell/` | 셸이 직접 호스팅하는 뷰 — `MainWindow`, `GrblTabView`, `JobControlBarView`, `MachineSidePanelsView`, `StatusBarView` |
| `Features/<기능>/` | 기능 패널 뷰(`Job/GCodeListView`, `MachineStatus/DROControl`, `Viewer/ToolpathView`, `Lathe/LatheWizardView` …) — 네임스페이스도 `…Features.<기능>` |
| `Controls/` | `ToolpathCanvas`(경로 렌더), `JogButton`, `NumericField`, `ProgramTextView`, `TouchTabs` |
| `Services/` | WPF 구현체 — `WindowService`, `MessageBoxService`, `WpfThemeService`, `LocalizationService`, `StatusPollingService`, `MachineModelService`, `DebugAutoConnect` |
| `Rendering/` | `ToolpathRenderer` · `ToolpathLayer` · `ViewportDecorRenderer` (슬라이스별 `DrawingVisual`) |
| `Locale/` | `Strings.ko-KR.xaml` · `Strings.en-US.xaml` (기본 `ko-KR`) |
| `Converters/`, `AppThemes.cs` | 변환기와 컨트롤 템플릿 리소스 — `AppThemes.Install()` 한 곳에서만 설치 |
| `appsettings.json` | `App:Locale`, `Connection:*`, `Simulator:*`, `Logging:*` — 배포됨 |

### 화면 지도 (AutomationId 기준)

- 메인 탭(`shell.tabs.main`): `shell.tab.grbl`(메인) · `shell.tab.lathe` · `shell.tab.milling` ·
  `shell.tab.offsets` · `shell.tab.tools`
- 메인 탭 안의 서브 탭(`grbl.subtabs`): `grbl.subtab.program` · `grbl.subtab.console`
- 메뉴(`shell.menu`): `file`(열기·닫기·드라이런·콘솔·종료) · `connect`(연결·해제·설정) ·
  `camera`(비활성) · `tuning.stepperCalibration` · `settings` · `language` · `help`(wiki·오류 참조·정보)
- 모든 상호작용 요소는 `AutomationId` 를 갖습니다 — UI 테스트가 텍스트가 아니라 ID로 찾습니다.

### 테스트 하네스

- `Tests/GrblPilot.UITests/Support/`: `UiTestBase.RunScenario("이름", (session, artifacts) => …)`,
  `UiSession.Start()`, `Ui`(`AutomationId` 조회 + AutomationPeer 패턴)와 `Pump`,
  `UiArtifacts`(실패 번들), `UiPlatform`(STA 소유), `BindingWarnings`(경고 0 단언),
  `SimulatorFixture`(in-process 시뮬레이터).
- 시나리오 클래스는 `[Collection(UiCollection.Name)]` 으로 **직렬화**합니다(프로세스 전역 `Application`·창·테마 공유).
- `Tests/GrblPilot.UITests/Scenarios/SurfaceAuditUiTests.cs` 가 탭 전수·ID 감사·배선 감사를 담당합니다.
- `Tests/GrblPilot.IntegrationTests/` 는 통신 모의(`Mocks/`)를 쓰는 유일한 곳입니다.

### `agent/` — 에이전트 부속물

- `tools/build-and-run.ps1` · `run-app-with-simulator.ps1` · `screenshot-app.ps1` · `verify-grbl-protocol.ps1`
- `specs/grbl-protocol.md`, `specs/grblhal-protocol.md` (시뮬레이터 레퍼런스)
- `assets/test_gcode.nc`(작은 픽스처), `assets/sample_face_100x100.nc`(100×100 지그재그 면치기, 약 3,000줄 — DEBUG 앱이 여는 샘플). 배포는 각 `csproj` 의 `Link` 로 하고 **배포 파일명은 그대로** 둡니다
- `scratch/` — 커밋 금지. 다 쓴 스크래치는 지웁니다

## 코드를 읽는 30분 코스

1. `readme.md` (2분) — 제품 한 줄 소개와 명령.
2. `GrblPilot.App/App.xaml.cs` (3분) — 프로세스 진입: 리소스 설치 → 호스트 구성 → 문화권 적용 → 창 표시 →
   DEBUG 자동 접속 예약. 실제 로직은 여기 없습니다.
3. `GrblPilot.App/Extensions/ServiceCollectionExtensions.cs` (3분) — 조합 루트. 무엇이 어떤 순서로 등록되는지.
4. `GrblPilot.UI/Extensions/ServiceCollectionExtensions.cs` + `Features/FeatureModules.cs` + `Features/IFeatureModule.cs` (5분)
   — 기능이 자기 등록을 소유하는 구조. 기능 하나를 추가하면 여기에만 등록합니다.
5. `GrblPilot.UI/Shell/MainViewModel.cs` 와 `Shell/IShellFeatures.cs` (4분) — 셸이 기능을 합성하는 방식.
6. `GrblPilot.UI/Features/Job/JobViewModel.cs` → `GrblPilot.Core/Job/JobRunner.cs` + `Core/Job/GCodeStreamer.cs` (6분)
   — 잡 스트리밍이 앱의 중심 흐름입니다. 링크 감시(`Core/Communication/LinkWatchdog.cs`)도 함께 보십시오.
7. `GrblPilot.Core/Grbl/GrblProtocol.cs` 와 `Core/Machine/MachineModelUpdater.cs` (4분) — 상태보고가 화면 값이 되는 경로.
8. `Tests/GrblPilot.UITests/Scenarios/SurfaceAuditUiTests.cs` (3분) — "화면이 살아 있는가"를 코드로 확인하는 방식.

## 지켜야 하는 규칙 (요약 — 원문은 `AGENTS.md`)

- **파일 최대 500줄**(650 초과 금지), 한 public 클래스 = 한 파일, 메서드 50줄 이하.
- **모든 서비스는 `IXxx` 인터페이스 + 생성자 주입.** 정적 싱글톤·`new` 직접 생성 금지.
  `EventUtils.DoEvents()` 금지, UI 스레드 블로킹 대기 금지.
- **UI(MVVM)**: `CommunityToolkit.Mvvm` 필수, 코드비하인드는 `InitializeComponent()` 수준(예외는
  `ConsoleView`·`GCodeListView` 의 뷰 전용 관심사뿐), 모든 상호작용 요소에 `AutomationId`,
  새 ViewModel 은 **그 기능의 모듈에서** 등록, 패널은 자기 접두사를 가진 별도 뷰.
- **화면 문구는 리소스에만** — XAML 에는 키만 둡니다. 새 키는 `ko-KR`·`en-US` 두 사전에 같은 이름으로.
- **기능이 만든 프로그램은 잡 러너에 적재**(`IJobRunner.LoadProgram`) — 전송 경로는 앱에 하나만.
- **테스트는 `Tests/` 아래에만** 만들고, 비즈니스 로직 수정은 Red → Green 순서로.
- **커밋은 Conventional Commits + 한국어**(`type(scope): 설명`), 이번 작업에서 바꾼 파일만 명시적으로
  `git add`. **push 하지 않습니다**(원격은 참조용 upstream 뿐인 로컬 프로젝트).
- `docs/` 는 사용자 보고서 자리이고, `agent/` 는 에이전트 부속물 자리입니다. 루트에 새로 만들지 않습니다.

## 함정 — 실제로 겪은 것들

- **떠 있는 앱은 자기 `.exe`/`.dll` 을 잠급니다.** 그 상태로 빌드하면 `MSB3027`/`MSB3021` 로 실패하고
  디스크의 바이너리는 옛 빌드로 남습니다("고쳤는데 그대로다"의 흔한 원인). 그래서 빌드 전에 종료합니다 —
  `pwsh agent/tools/build-and-run.ps1` 이 순서(종료 → 빌드 → 실행)를 대신 지켜 줍니다.
- **앱은 자기 폴더에서 띄웁니다.** 호스트는 작업 디렉터리에서 `appsettings.json` 을 읽으므로, 다른 곳에서
  띄우면 `Simulator` 설정이 없어져 **오류 없이** 자동 접속이 꺼집니다.
- **DEBUG 샘플 GCode 는 시뮬레이터가 있어야 붙습니다.** DEBUG 앱은 시작 약 2초 뒤
  `Simulator:Port`(기본 2324)로 **한 번만** 접속을 시도하고, 성공하면 `Simulator:AutoLoadFile`
  (기본 `sample_face_100x100.nc`)을 로드합니다. 시뮬레이터가 없으면 조용히 지나갑니다 →
  순서는 **시뮬레이터 → 앱**입니다.
- **시뮬레이터의 기본 플래너 깊이는 15**(실제 컨트롤러와 같음)입니다. 진행 표시를 축 이송과 한 줄씩
  맞춰 보려면 `run-app-with-simulator.ps1` 의 기본값인 라인 단위 동기(`-PlanBufferSize 1`)를 씁니다.
- **UI 검증은 사용자 데스크톱을 침범하지 않습니다.** 기본은 in-process 하네스이고, 픽셀이 필요하면
  실패 번들의 `screen.png` 를 봅니다. 포커스를 훔치는 실기 캡처는 사용자 허락 후에만.
- **UI 테스트는 바인딩 경고 0을 단언합니다.** 리소스 문자열이 `{` 로 시작하면 `String.Format` 이
  예외를 던지고 그 예외가 바인딩에 삼켜져 빈 값으로 보입니다 → 시나리오 전량이 실패합니다.
- **"UI 스레드가 막혔다"고 단정하지 않습니다.** 디스패처 생존은 `Dispatcher.UIThread.InvokeAsync`
  프로브로, 창 응답은 `SendMessageTimeout(WM_NULL)` 로 재서 확인합니다.

## 다음에 읽을 것

- `AGENTS.md` — 아키텍처·코딩 원칙·검증 절차 전체(필독).
- `agent/specs/grbl-protocol.md` — Grbl/grblHAL 프로토콜 명세.
  `pwsh agent/tools/verify-grbl-protocol.ps1 -Offline` 이 시뮬레이터 상수와 대조합니다.
- `readme.md` — 명령 요약.
- 이력·회고 문서는 두지 않습니다 — 무엇을 왜 바꿨는지는 **git 커밋 메시지**에 있습니다.
