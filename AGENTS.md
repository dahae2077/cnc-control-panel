<!-- pilot-doc: v3 -->
# GrblPilot — Grbl/GrblHAL GCode 송신기

Grbl/GrblHAL CNC 컨트롤러로 GCode를 전송하는 C# / .NET 10 데스크톱 애플리케이션 (UI: WPF — Avalonia 헤드는 2026-10-05에 삭제).

---

## 1. 프로젝트 종속적 규칙

### 1.1 프로젝트·스택

- **특장점 — 선반 마법사**: 수동 선반을 CNC로 개조한 운용자가 **G코드를 직접 입력하는 대신 한글로 대화하며** 가공을 쌓아 가는 반자동 선반 콘솔(`GrblPilot.Core/Lathe` + `Features/Lathe`). 이 앱의 존재 이유이므로, 선반 화면의 흐름·문구·그림은 "G코드를 아는 사람"이 아니라 **현장 터너**를 기준으로 판단한다 (2026-10-17 사용자 지시)
- **스택**: C# / .NET 10, **WPF 단일 UI 헤드**. FlaUI 기반 자동화는 채택하지 않았다
- **솔루션**: `GrblPilot.slnx` (8개 프로젝트 — 제품 5개: Core · Infrastructure · UI · App · ViewerHarness / **`Tests/` 아래 3개**: UnitTests · IntegrationTests · UITests). `GrblPilot.Simulator` 와 그 테스트는 slnx 밖에 있고 테스트만 `Tests/GrblPilot.Simulator.Tests/` 에 있다
- **테스트 스택**: xUnit + NSubstitute + FluentAssertions
- **원본(upstream)**: https://github.com/terjeio/ioSender — BSD 3-clause 귀속. 이 저장소는 push 하지 않는 **로컬 프로젝트**이고 `origin`(`terjeio/ioSender`)은 upstream 참조용이다

### 1.2 명령어

```bash
# 새 솔루션 빌드
dotnet build GrblPilot.slnx

# 빌드 → 새 앱 실행 (실행 중 인스턴스를 먼저 강제 종료한다 — 앱이 exe 를 잠그면 빌드가 MSB3027 로 실패한다)
pwsh agent/tools/build-and-run.ps1
pwsh agent/tools/build-and-run.ps1 -Detached  # 에이전트가 띄울 때 (셸이 자식을 회수하므로 셸 밖에 만든다)
pwsh agent/tools/build-and-run.ps1 -NoStart    # 빌드만 (dotnet test 를 이어서 돌릴 때)
pwsh agent/tools/build-and-run.ps1 -Stop       # 실행 중 인스턴스 종료만

# 앱 실행 (WPF) — 빌드도 하므로 실행 중 인스턴스가 있으면 실패한다. 위 스크립트를 쓴다
dotnet run --project GrblPilot.App

# 테스트 — 단위(Core) + 순수 통합(모의 통신) + UI 시나리오(실기 시뮬레이터, 실제 창)
# 테스트 프로젝트는 전부 Tests/ 하위에 있다 (새 테스트도 여기에 만든다)
dotnet test Tests/GrblPilot.UnitTests
dotnet test Tests/GrblPilot.IntegrationTests
dotnet test Tests/GrblPilot.UITests
dotnet test Tests/GrblPilot.Simulator.Tests/GrblPilot.Simulator.Tests.csproj

# 수동 디버깅 — 시뮬레이터 + 앱을 함께 띄우고 로그를 남긴다 (-Stop으로 정리)
# 시뮬레이터는 기본이 라인 단위 동기(planner 버퍼 1): ack 가 앞선 이동이 끝난 뒤에 나가므로
# 앱의 진행 표시가 축 이송과 한 줄씩 맞물린다. 실제 컨트롤러 깊이(15)로 보려면 -PlanBufferSize 15
pwsh agent/tools/run-app-with-simulator.ps1
pwsh agent/tools/run-app-with-simulator.ps1 -PlanBufferSize 15

# 뷰어 단독 하네스 — FPS 계기판. --measure=줄수:초 로 측정만 하고 종료한다(포커스 비탈취)
dotnet run --project GrblPilot.ViewerHarness
dotnet run --project GrblPilot.ViewerHarness -- --measure=50000:10

# 화면 확인 — 기본은 in-process 하네스(창을 활성화하지 않는다). 실기 창 캡처는 포커스를 훔치므로 사용자 허락 후에만
pwsh agent/tools/screenshot-app.ps1 -Crop 0,150,1250,780 -Tag grbl-body

# 프로토콜 명세 대조
pwsh agent/tools/verify-grbl-protocol.ps1
```

### 1.3 빌드·실행 — 실행 중 인스턴스는 먼저 종료한다

**빌드 전에 실행 중 인스턴스를 강제 종료하고, 빌드 후에는 새 앱을 실행한다.** 떠 있는 앱은 자기 `.exe`·`.dll` 을 잠근 채라 빌드가 `MSB3027`/`MSB3021`(`file is being used by another process`)로 실패하고, **디스크의 바이너리는 옛 빌드 그대로 남는다**(실측: 앞선 세션의 앱이 exe 를 잠가 `dotnet build GrblPilot.slnx` 가 막혔다). 그 상태로 앱을 보면 "고쳤는데 그대로다"가 된다.

| 규칙 | 내용 |
|------|------|
| **절차는 스크립트 하나로 한다** | `pwsh agent/tools/build-and-run.ps1` — ① `GrblPilot.App`·`GrblPilot.ViewerHarness` 중 떠 있는 것을 강제 종료(파일 핸들이 풀릴 때까지 기다린다) → ② `dotnet build GrblPilot.slnx` (**실패하면 아무것도 시작하지 않는다**) → ③ 새로 빌드한 앱 실행(시작 직후 죽으면 그대로 실패로 보고한다) |
| **시뮬레이터도 exe 를 잠근다 — 빌드 전에는 떠 있으면 안 된다** | `GrblPilot.Simulator` 는 `GrblPilot.slnx` 밖이지만 **`GrblPilot.UITests` 가 `GrblPilot.Simulator.csproj` 를 참조**하므로 이 빌드가 `GrblPilot.Simulator.exe` 를 쓴다 — 떠 있으면 같은 `MSB3027` 로 **솔루션 전체 빌드가 실패한다**(실측 2026-10-05, 당시 이름 `GrblSimulator`: `파일이 "GrblSimulator (25780)"에 의해 잠겨 있습니다` → exit 1). 그래서 순서는 **빌드 → 시뮬레이터 → 앱**이다(`run-app-with-simulator.ps1` 도 먼저 떠 있는 것을 정리하고 빌드한 뒤 띄운다). 종료 목록(`build-and-run.ps1`)에는 넣지 않는다 — 넣으면 아래 "샘플 G코드" 자동 로드가 함께 사라지고, 빌드는 시뮬레이터가 **떠 있을 때만** 막힌다 |
| **샘플 G코드(`sample_face_100x100.nc`)는 시뮬레이터가 있어야 붙는다** | DEBUG 앱은 시작 **2초 뒤** `appsettings.json` 의 `Simulator` 절로 자동 접속하고, 성공하면 `Simulator:AutoLoadFile`(기본 `sample_face_100x100.nc` — 100×100 지그재그 면치기, 깊이 20 mm, 2,968줄. 밀링 마법사의 생성기로 만든 파일이고 출력 폴더에 복사돼 있다)을 로드한다. 작은 픽스처 `test_gcode.nc` 는 **테스트용**으로 남아 있다(`AppSettingsTests` 가 배포를 고정). 시뮬레이터가 없으면 **접속도 로드도 없이 조용히 지나간다**(로그: `GrblPilot.Simulator is not listening; skipping auto-connect.`) — 뷰어·프로그램 목록이 빈 채로 뜨는 "샘플이 사라졌다" 상태의 정체다. 되돌리려면 시뮬레이터를 먼저 띄운 뒤 앱을 띄운다(자동 접속은 **한 번만** 시도하므로 순서가 중요하다) |
| **앱은 자기 폴더에서 띄운다** | 호스트는 `ContentRoot`(=**작업 디렉터리**)에서 `appsettings.json` 을 읽는다 — 다른 디렉터리에서 띄우면 `Simulator` 설정 자체가 없어져 **아무 오류 없이** 자동 접속·샘플 로드가 꺼진다(실측: 작업 디렉터리를 주지 않고 띄운 앱의 로그에 `Content root path: c:\Windows\System32\spool\drivers\x64\3` 가 찍혔고, 그 인스턴스는 접속도 로드도 하지 않았다). `build-and-run.ps1` 이 작업 디렉터리를 앱의 출력 폴더로 맞춘다 |
| **테스트까지 돌릴 때는 `-NoStart`** | 앱을 띄워 둔 채 `dotnet test` 를 돌리면 그 빌드가 다시 exe 에 막힌다. 빌드만 필요하면 `pwsh agent/tools/build-and-run.ps1 -NoStart` |
| **정리만 할 때는 `-Stop`** | 종료만 하고 끝낸다(`run-app-with-simulator.ps1 -Stop` 과 같은 목적) |
| **수동 디버깅 창과 겹치지 않는다** | `run-app-with-simulator.ps1` 도 앱을 띄운다 — 이미 떠 있으면 먼저 `build-and-run.ps1 -Stop` 으로 정리한다(창 두 개가 서로 다른 빌드를 보여주면 어느 쪽을 보고 있는지 알 수 없다) |
| **옛 인스턴스를 남기지 않는다** | 수정을 넘길 때는 새 앱을 띄운다 — 화면에 있는 것이 옛 빌드면 고친 것이 아무것도 보이지 않는다 |
| **기계가 멈춰 있을 때만 종료한다** | 앱은 **송신기**다 — 잡을 스트리밍하는 도중 강제 종료하면 컨트롤러는 그대로 계속 움직인다. 잡 중이면 종료하지 않고 먼저 정지시키거나 사용자에게 확인한다. 스크립트도 앱을 종료할 때 그 줄(`the app is the sender — …`)을 함께 출력한다 |
| **에이전트가 띄울 때는 `-Detached`** | 에이전트의 셸은 **자기가 시작한 프로세스를 명령이 끝날 때 회수**한다 — 그래서 `Start-Process` 로 띄운 앱은 화면에 나타났다가 곧 사라진다(실측: 한 명령에서 창이 뜨고 `Responding=True` 였는데 다음 명령에서는 없었고, 이벤트 로그에 크래시도 없었다). `-Detached` 는 WMI(`Win32_Process.Create`)로 만들어 셸 밖에 둔다(실측: 이 방식은 살아남는다). 사람의 터미널에서는 필요 없다 |
| **`dotnet run --project GrblPilot.App` 도 빌드를 한다** | 실행 중 인스턴스가 있으면 같은 이유로 실패한다. 앱을 띄우는 경로는 이 스크립트로 통일한다 |

### 1.4 저장소 배치 — 루트는 최소로

저장소는 **작업 대상물 / 에이전트 부속물 / 사용자 보고서** 세 갈래로만 나눈다. 작업 대상물(제품 프로젝트·`Tests/`·`GrblPilot.Simulator/`·솔루션·표준 문서)은 **루트에 그대로** 두고 `agent/` 로 옮기지 않는다.

| 종류 | 위치 | 규칙 |
|------|------|------|
| **에이전트가 쓰거나 참고하는 것** | **`agent/`** | 전부 이 한 폴더에 모은다 — 루트나 프로젝트 폴더에 에이전트용 파일을 만들지 않는다 |
| ㄴ 임시·스크래치 (프로브 스크립트, 추출물, HTML 뷰, 생성 PNG·로그) | `agent/scratch/` | `.gitignore` 대상 — **커밋 금지**. 스크래치라도 끝나면 지운다 |
| ㄴ 보조 스크립트 | `agent/tools/` | 반복해 쓰고 이력을 남길 것만. 일회성 프로브는 `agent/scratch/` 에 두고 승격하지 않는다 |
| ㄴ GCode 샘플·픽스처 | `agent/assets/` | 배포 경로는 csproj `Link` 로 정한다(`Simulator:AutoLoadFile` 의 **파일명은 그대로** 둔다) |
| ㄴ 에이전트가 따르는 명세 | `agent/specs/` | 프로토콜 등. **이력·회고 문서는 두지 않는다** — 무엇을 왜 바꿨는지는 git 이력(커밋 메시지)에 있다 |
| **테스트 (작업 대상물)** | `Tests/` | 루트에 둔다 — `agent/` 로 옮기지 않는다. 새 테스트도 여기에 (1.9 참조) |
| **사용자 보고서** | **`docs/`** | **에이전트의 관심사가 아니다.** 사용자가 요청한 보고서만 여기에 쓴다(에이전트는 읽지 않는다) |
| **표준 문서** | 루트 | `readme.md`·`AGENTS.md`·`LICENSE` |
| **빌드 로그·산출물** | 커밋 금지 | `*.log`·`bin/`·`obj/` 는 `.gitignore` 에 있고, 빌드 산출물은 `Directory.Build.props` 가 루트 `bin/<프로젝트>/` 로 모은다 |

- **루트에 새 파일·폴더를 만들지 않는다** — 무엇을 만들든 위 표의 자리로 간다(새 자리가 필요하면 표와 `.gitignore` 를 먼저 고친다).
- **에이전트가 만든 것도 예외가 아니다**: E2E 아티팩트는 `agent/scratch/`(예: `$env:GRBLPILOT_E2E_ARTIFACTS = '<워크스페이스>\agent\scratch\e2e'`), 프로브 스크립트·생성물도 `agent/scratch/`.
- **`docs/` 는 사용자 몫이다** — 사용자가 보고서를 요청하면 `docs/<주제>.md` 로 쓰고, 그 외에는 만들지 않는다.
- **에이전트가 참고할 지식은 `agent/specs/`** — 코드 주석은 `agent/specs/…` 를 가리킨다. 없는 문서를 가리키는 각주를 남기지 않는다.

### 1.5 아키텍처 (v3.0)

```
GrblPilot.slnx                      # 새 솔루션
Directory.Build.props               # 빌드 산출물을 루트 bin/<프로젝트>/(bin·obj) 로 모은다
├── GrblPilot.Core/                 # 순수 비즈니스 로직 (net10.0)
│   ├── GCode/                     # Enums, Data, Tokens(36종), Parsing, Program(실행 순서 전개)
│   ├── Grbl/                      # 프로토콜, 설정, 상태파싱
│   ├── Expressions/               # NGCExpr 분할 구현
│   ├── Communication/             # ICommunicationStream 인터페이스
│   ├── Machine/                   # IMachineState + MachineState
│   ├── Job/                       # IJobRunner
│   └── Diagnostics/               # IDiagnosticsService, IMessageBoxService
├── GrblPilot.Infrastructure/       # 통신 구현체 (net10.0)
│   ├── SerialCommunicationStream.cs
│   ├── TelnetCommunicationStream.cs
│   ├── WebSocketCommunicationStream.cs
│   ├── StreamFactory.cs
│   └── CommunicationService.cs    # Comms.com 대체
├── GrblPilot.UI/                   # ViewModels + 서비스 계약 (net10.0, UI 프레임워크 무의존)
│   ├── Features/                  # 기능 모듈: IFeatureModule, FeatureModules.cs
│   │   └── <기능>/                 #   기능 폴더 = 네임스페이스 GrblPilot.UI.Features.<기능>
│   │       ├── <기능>Feature.cs          # 기능의 DI 등록 (IFeatureModule)
│   │       └── XxxViewModel.cs          # 그 기능이 소유한 ViewModel
│   ├── Shell/                     # MainViewModel — 셸(창 크롬·탭·퀵 패널). 기능이 아니다
│   ├── Services/                  # IWindowService, IThemeService, IUrlService, IClosableDialog
│   ├── Localization/              # ILocalizationService (문화권 전환 계약)
│   ├── Controls/                  # 프레임워크 무의존 공용 로직 (NumericFieldViewModel 등)
│   └── Extensions/                # AddGrblPilotUI() — 기능 모듈을 순회 등록
├── GrblPilot.App/              # WPF Views + DI Host (WinExe, net10.0-windows, 단일 UI 헤드)
│   ├── Features/                  # 기능 패널 뷰 — 네임스페이스 GrblPilot.App.Features.<기능>
│   │   └── <기능>/                 #   (Job/GCodeListView.xaml, MachineStatus/DROControl.xaml, …)
│   ├── Shell/                     # 셸이 직접 호스팅하는 뷰 (MainWindow, GrblTabView, StatusBarView)
│   ├── Controls/                  # 기능 무관 공용 컨트롤 (JogButton, NumericField, ToolpathCanvas, …)
│   ├── Services/                  # WindowService, MessageBoxService, ThemeService, DebugAutoConnect, ...
│   ├── Converters/                # IValueConverter 구현 + Converters.xaml
│   ├── Locale/                    # Strings.ko-KR.xaml / Strings.en-US.xaml
│   ├── AppThemes.cs               # 변환기·컨트롤 템플릿 리소스(단일 진입)
│   ├── Extensions/                # AddGrblPilotApp() — 유일한 컴포지션 루트 (+ AddGrblPilotHost())
│   ├── App.xaml(.cs)              # Generic Host 구성
│   └── appsettings.json           # 배포됨 — Simulator/Logging 설정
├── GrblPilot.ViewerHarness/    # 뷰어 단독 하네스 (net10.0-windows) — FPS 계기판, --measure=줄수:초
├── GrblPilot.Simulator/                  # 가상 GrblHAL 컨트롤러 (작업 대상물, slnx 밖) — 그 테스트는 Tests/GrblPilot.Simulator.Tests/
├── Tests/                          # 테스트 (작업 대상물) — 제품 코드와 최상위에서 분리. 새 테스트도 여기에 만든다
│   ├── GrblPilot.UnitTests/       # 단위 테스트
│   ├── GrblPilot.IntegrationTests/ # 순수 통합 테스트 (UI 프레임워크 무의존) — ViewModel·서비스·조합
│   ├── GrblPilot.UITests/          # UI 시나리오 — in-process GrblPilot.Simulator + 실제 TCP + 실제 창
│   │   └── Support/                # UiPlatform(STA 소유)·UiSession·Ui(peer 패턴)·UiArtifacts(번들)
│   └── GrblPilot.Simulator.Tests/        # 시뮬레이터 단위 테스트 — GrblPilot.Simulator 는 slnx 밖 독립 구성요소
├── agent/                          # 에이전트가 쓰거나 참고하는 것 전부 — 스크립트·명세·픽스처·스크래치
│   ├── tools/                      # 빌드·실행·디버깅 스크립트
│   ├── specs/                      # 프로토콜 명세 (grbl-protocol.md · grblhal-protocol.md · grblhal-gcode.md)
│   ├── assets/                     # GCode 샘플·픽스처 — test_gcode.nc · sample_face_100x100.nc (배포는 csproj Link)
│   └── scratch/                    # 임시·스크래치 — 커밋 금지 (.gitignore)
├── docs/                           # 사용자 보고서 전용 — 에이전트는 읽지 않는다
```

### 1.6 계층·의존성

| 계층 | TFM | 허용 의존성 |
|------|-----|------------|
| `GrblPilot.Core` | `net10.0` | **순수 .NET만** (UI 프레임워크·System.Drawing 금지) |
| `GrblPilot.Infrastructure` | `net10.0` | System.IO.Ports, System.Net.Sockets |
| `GrblPilot.UI` | `net10.0` | **UI 프레임워크 무의존** — CommunityToolkit.Mvvm만 (ViewModel 공유 계층) |
| `GrblPilot.App` | `net10.0-windows` | WPF(.NET 10) + Generic Host (**단일 UI 헤드**) |
| `GrblPilot.ViewerHarness` | `net10.0-windows` | WPF 뷰어 단독 하네스(`--measure`로 FPS 실측) |
| `GrblPilot.UITests` (경로 `Tests/GrblPilot.UITests`) | `net10.0-windows` | WPF in-process 시나리오 하네스(실기 경로) |

```
GrblPilot.App ──── GrblPilot.UI ──── GrblPilot.Core
        │                      │                  │
        └──────────────────────┼── GrblPilot.Infrastructure
                               │         │
                               └─────────┘
```

- **모든 서비스는 인터페이스로만 소비** (`IXxx` → 생성자 주입) — NSubstitute 모의 생성·구현 교체
- **`Microsoft.Extensions.DependencyInjection` 사용** — 등록은 `AddGrblPilotApp()` 한 곳, 기능은 `IFeatureModule` 이 자기 등록을 소유
- **정적 싱글톤 금지** (`Comms.com`, `GrblSettings.xxx` 같은 업스트림 전역 상태를 되살리지 않는다) — 수명주기는 DI 컨테이너가 진다
- **`EventUtils.DoEvents()` 금지** — 재진입 버그의 원인이다. async/await 으로 대체한다
- **쓰지 않는 참조·벤더 코드를 두지 않는다** — 참조를 추가했다면 그 타입을 실제로 쓰는 곳이 있어야 하고, 미사용으로 판명되면 제거한다(라이선스·빌드·갱신 비용)

### 1.7 네이밍

- **프로젝트 이름 = `GrblPilot.<계층>`** — `GrblPilot.Core` · `GrblPilot.Infrastructure` · `GrblPilot.UI` · `GrblPilot.App`(WPF 헤드 — `Wpf` 를 붙이지 않는다) · `GrblPilot.ViewerHarness` · `GrblPilot.Simulator`. **폴더 이름 = 어셈블리 이름 = 루트 네임스페이스**로 같은 이름을 쓴다(`GrblSimulator` 처럼 접두사 없는 이름을 만들지 않는다)
- **테스트 프로젝트 이름** — 앱의 테스트는 종류로: `Tests/GrblPilot.UnitTests`(Core+Infrastructure 단위) · `Tests/GrblPilot.IntegrationTests` · `Tests/GrblPilot.UITests`. 부속 도구의 테스트는 대상으로: `Tests/GrblPilot.Simulator.Tests`. 전부 `Tests/` 아래
- 네임스페이스: `GrblPilot.Core.GCode`, `GrblPilot.Infrastructure`, `GrblPilot.UI.Features.<기능>`, `GrblPilot.UI.Shell`, `GrblPilot.App.Features.<기능>`, `GrblPilot.App.Shell`, `GrblPilot.App.Controls`
- **기능 폴더 = 네임스페이스**: ViewModel·모듈은 `GrblPilot.UI/Features/<기능>/`에, 그 기능의 패널 뷰는 `GrblPilot.App/Features/<기능>/`에 있고 네임스페이스도 각각 `…Features.<기능>`이다. 셸이 호스팅하는 뷰(MainWindow·GrblTabView·StatusBarView)는 `Shell/`
- 인터페이스: `IXxx` (예: `IGCodeParser`, `IGrblProtocol`) / 구현체: `Xxx` (예: `GCodeParser`, `GrblProtocol`)
- ViewModel: `XxxViewModel` (예: `JobViewModel`) / View: `XxxView` (예: `JobView`)
- 타입·메서드는 PascalCase, private 필드는 `_` 접두어

### 1.8 UI (WPF) / MVVM

| 규칙 | 근거 |
|------|------|
| **코드비하인드는 `InitializeComponent()`만** (15줄 이하) | ViewModel이 모든 로직 소유 |
| **예외**: View 전용 관심사(자동 스크롤, 드래그&드롭)만 허용 | `ConsoleView`, `GCodeListView` 2곳뿐 — 그 외 금지 |
| **`CommunityToolkit.Mvvm` 필수 사용** | `[ObservableProperty]`, `[RelayCommand]` 소스 제너레이터 |
| **모든 상호작용 요소에 `AutomationId`** | 시나리오가 텍스트가 아니라 ID로 찾는다(`surface-ids` 감사가 전수 검사). 바인딩은 런타임 경고 0으로 고정 |
| **ViewModel은 생성자 주입으로 모든 의존성 획득** | `new` 키워드로 ViewModel 생성 금지 |
| **등록은 `AddGrblPilotApp()` 한 곳에서만** | 프로덕션·UI 테스트가 동일 DI 컨테이너를 쓰도록 |
| **기능은 `IFeatureModule`이 자기 등록을 소유** (`Features/<기능>/`) | `AddGrblPilotUI`에 직접 추가하지 않는다 — 기능 하나만 조립해 개별 테스트할 수 있게 (`AddGrblPilotUI(modules)` 오버로드) |
| **새 ViewModel은 그 기능의 모듈에서 등록** | `AddGrblPilotUI`의 평면 목록으로 되돌아가지 않는다 |
| **패널은 자기 `AutomationId` 접두사를 가진 별도 뷰** | 셸 XAML에 마크업을 인라인하지 않는다 (`GrblTabView`의 냉각수·스핀들·피드 패널을 분해한 이유) |
| **셸은 `IShellFeatures`로 기능을 합성** (`Require<T>`/`Optional<T>`) | `MainViewModel` 생성자에 기능 ViewModel을 나열하지 않는다 — 없는 기능은 빈 패널이 아니라 이름을 대는 실패가 되게 |
| **테마/리소스는 `AppThemes.Install()` 한 곳에서만** | 누락 시 컨트롤(예: DataGrid)이 아무것도 그리지 않음 |
| **기능이 만든 프로그램은 잡 러너에 적재한다** (`IJobRunner.LoadProgram`) | **전송(스트리밍) 경로는 앱에 하나만** 둔다 — 마법사·생성기가 자기 방식으로 라인을 보내면 흐름제어·진행률·뷰어·정지가 전부 우회된다. 실행은 메인 화면의 사이클 시작 (밀링 마법사가 그 예) |

### 1.9 테스트

- **모든 public 메서드에 단위 테스트를 쓴다** — 비즈니스 로직을 고칠 때는 실패하는 테스트(Red)를 먼저 쓰고 구현한다.
- **테스트 파일은 `Tests/` 하위에만 만든다** — `Tests/<프로젝트>/` 에 두고 `GrblPilot.slnx` 에도 `Tests/…` 경로로 등록한다. slnx 밖 구성요소(`GrblPilot.Simulator`)의 테스트도 `Tests/GrblPilot.Simulator.Tests/` 로 모은다.
- **View 배선도 테스트로 고정한다** — "무반응 버튼" 같은 무음 실패는 `surface-wired` 감사가 활성 버튼 전수 검사로 막는다.
- **돌릴 대상은 변경에 관련된 테스트뿐이다** — 프로젝트를 전부 도는 규칙은 없다(사용자 확인 2026-10-09). `dotnet test GrblPilot.slnx` 는 편의 명령일 뿐이고, 넓히는 것은 여러 계층에 걸친 변경이나 마무리 때만이다.

**UI 시나리오 하네스(`GrblPilot.UITests`) — 실기 경로**

`GrblPilot.Simulator`를 테스트 프로세스 안에서 임시 포트로 띄우고, 실제 앱 호스트(`AddGrblPilotApp()`)의 창을 **실제로 띄우되 활성화하지 않고**(`ShowActivated=false`) 렌더한 뒤 **실제 TCP**로 연결한다. 통신 모의는 `GrblPilot.IntegrationTests`에만 둔다.

| 규칙 | 내용 |
|------|------|
| 시나리오 작성 | `UiTestBase.RunScenario("이름", (session, artifacts) => { ... })` — 시나리오 클래스는 `[Collection(UiCollection.Name)]`으로 직렬화(정의에 `DisableParallelization = true`) |
| UI 조작 | 기본은 `Ui`(`AutomationId` 조회 + AutomationPeer 패턴) + `Pump`(디스패처 플러시). 단 **누름/뗌처럼 입력 이벤트를 흉내 내야만 재현되는 동작(조그 홀드 등)은 키보드/마우스를 주입하지 않는다** — 버튼이 배선된 ViewModel 명령을 직접 실행하고 결과는 시뮬레이터가 받은 라인·상태로 확인한다 |
| 대기 | 비동기 호출을 UI 스레드에서 블로킹하지 않는다. 명령을 띄워 두고 `Ui.WaitFor(...)`로 디스패처를 펌프하며 기다린다 |
| 병렬 실행 | 시나리오 클래스는 `[Collection(UiCollection.Name)]`으로 직렬화한다 (프로세스 전역 `Application`·창·테마 공유 — 직렬화하지 않으면 서로를 덮는다) |
| 로그 | `UiLogCapture`가 앱 진단(Trace) + 시뮬레이터 로그를 한곳에 모은다. **모든 시나리오가 바인딩 경고 0을 단언**한다(`PresentationTraceSources` 수집기) |
| **실패 시 디버그 번들** | 자동 생성: `failure.txt` + `log.txt` + `state.txt`(VM 스냅샷) + `screen.png`(실제 렌더). 위치 `%TEMP%\grblpilot-e2e\…` 또는 `GRBLPILOT_E2E_ARTIFACTS`, 경로가 테스트 출력에 찍힌다 |
| 수동 디버깅 | `pwsh agent/tools/run-app-with-simulator.ps1` (시뮬레이터+앱 동시 실행, 로그 파일, `-Stop`으로 정리). 시뮬레이터는 기본이 **라인 단위 동기**(`-PlanBufferSize 1`) — 기본 15(실제 컨트롤러 깊이)에서는 짧은 프로그램이 통째로 ack 되어 뷰어 진행이 축보다 먼저 끝난다 |
| **UI 전수 조작 (필수)** | UI 먹통·무반응 사고는 "화면을 조작해 보는 테스트가 없어서" 놓친다. 메인 탭·서브 탭을 **전부 실제 클릭**(`Ui.SelectTab`)하고, 클릭할 때마다 ① 해당 컨트롤이 선택됐는지(`MainTabIndex`·`GcodeAreaTabIndex`) ② 그 탭의 내용이 **붙어 있고 보이며 크기가 0이 아닌지** ③ 사용자에게 보이는 버튼이 **죽어 있지 않은지**(Command 배선 또는 클릭 후 VM/수신 라인 변화) 를 단언한다 |
| 회귀 고정 | 위 전수 조작은 `Tests/GrblPilot.UITests/Scenarios/SurfaceAuditUiTests.cs`(탭 전수·ID 감사·배선 감사)가 담당한다. UI 표면을 추가/변경하면 여기에도 시나리오를 추가한다 |
| **통신 단절 재현** | `session.Simulator.DropConnection()` — 연결된 클라이언트를 모두 끊는다(케이블 분리). 링크 감시 계약은 `Scenarios/LinkLossUiTests.cs` 가 고정한다 |
| **시뮬레이터 로그** | 실시간 명령뿐 아니라 **문자 명령(`!`/`~`)** 과 **플래너 버퍼 대기**(`waited: …ms for a free planner block`)까지 기록한다. "누가 홀드를 걸었나"·"통신이 느린가" 를 로그만으로 판별한다 |
| **앱이 스스로 띄운 모달** (M6 공구교체 등) | `Ui.RunRaisedModal(창 => …)` 로 **베어 `DispatcherFrame`** 에서 기다리고 그 안에서 조작한다. `Ui.WaitFor` 로 기다리면 **교착한다** — 앱은 큐에 넣은 작업에서 대화상자 프레임을 밀어 올리므로 그 프레임이 펌프 프레임 **안**에 중첩되어 끝나지 않는다(실측: 시나리오 스레드가 `Dispatcher.Invoke` 에 머묾). `answer` 안에서는 펌프가 안전하다. 모달 창 자체는 `RenderTargetBitmap` 에 그려지지 않으니 **패널을 `CaptureElement` 로 찍어** 비전 모델로 읽는다 |

### 1.10 UI 검증 — in-process 하네스 + 비전 판정

UI를 만들거나 고쳤으면 **"끝났다"고 말하기 전에 화면을 찍어 비전 모델로 읽는다.** 자동화 트리·VM 값·픽셀 계수는 "그려졌나 / 값이 맞나"까지만 답하고, **"사용자에게 제대로 보이나"** 는 비전 모델만 답한다 — 화면을 안 본 UI 변경은 검증하지 않은 변경이다(2026-10-17 사용자 지시).

| 단계 | 하는 일 |
|------|---------|
| ① 찍는다 | in-process 하네스의 캡처 — `Ui.Capture(artifacts.ScreenPath)`(`screen.png`) 또는 `Ui.CaptureElement("<AutomationId>", path)`(그 패널만). 실기 창은 `agent/tools/screenshot-app.ps1` — **사용자 허락 후에만** |
| ② 본다 | 그 PNG 를 **비전 모델**(`view_image`)로 읽는다 |
| ③ 말로 적는다 | 보이는 것을 **먼저 문장으로** 적는다 — 잘림·겹침·정렬 붕괴·빈 판·엉뚱한 강조는 여기서만 드러난다 |
| ④ 고치고 다시 본다 | 고친 뒤 **같은 크롭·같은 배율**로 다시 찍어 앞뒤 두 장을 나란히 비교한다 |

- **비-비전 판정 금지** — 픽셀 임계값·히스토그램·좌표 비교·색 개수 세기로 "레이아웃이 깨졌다 / 부자연스럽다"를 판정하지 않는다. 그 수단은 "그려졌다 / 변화가 있다"까지만 답한다.
- **그림이 곧 기능인 화면**(선반 콘솔·경로 뷰어)은 특히 그렇다 — 그림을 안 보면 "버튼은 있는데 아무 의미 없는 그림"을 놓친다.
- **UI 를 바꾼 커밋에는 그 화면을 봤다는 근거를 남긴다** — 무엇을 보고 무엇을 찾아 고쳤는지 한 줄.
- **실기 창 검증은 금지가 아니라 `ask` 대상** — "실제 모니터에 뜬 창"을 봐야만 하는 상황이면 먼저 사용자에게 묻는다. 허락받았더라도 포커스를 훔치지 않는 방식만 쓴다. 검증이 끝나면 `pwsh agent/tools/run-app-with-simulator.ps1 -Stop` 로 정리한다.
- **`agent/tools/screenshot-app.ps1` 는 최후 수단** — 창을 최상위로 올린다(= 포커스 탈취). 굳이 쓸 때는 `-NoTopmost` 로 이미 앞에 있는 창만 찍고 입력 주입은 하지 않는다.
- **조작은 컨트롤 API로** — `AutomationId` + `AutomationPeer` 패턴, 그리고 컨트롤이 공개한 API(`JogButton.Press/Release`, `NumericField` 커맨드)를 쓴다. 좌표 클릭·마우스/키 주입(`SetCursorPos`·`mouse_event`·`SendKeys`, 합성 라우티드 이벤트)은 창을 활성화시키므로 하지 않는다.
- **실기 창을 찍는 수동 절차 (사용자 허락 후에만)** — `pwsh agent/tools/screenshot-app.ps1 -Crop x,y,w,h -Tag 이름` → `view_image` → 앱 로그 `%TEMP%\grblpilot-e2e\manual\app.log`·VM 값·UIA 트리(`AutomationElement`)와 교차 검증(OCR 만 믿지 않는다) → 같은 `-Crop`·`-Tag` 로 수정 전/후 두 장 비교. `computer_read` 도 포커스를 건드릴 수 있다.
- **`view_image` 가 도구 목록에 없어도 볼 수 있다 — 브라우저 경유 (실측 2026-10-07)**: 아티팩트를 **워크스페이스 안**(`agent/scratch/e2e`)에 떨어뜨리고, `agent/scratch/view.html` 한 장에 크롭·확대(1.3배 전체·2.6배 세부)를 `position:absolute` 로 담아 `browser_open("file:///<워크스페이스>/agent/scratch/view.html")` → 다음 호출에서 `browser_read(what="screenshot")`. 페이지 좌표는 스크린샷 좌표÷배율로 되돌린다.

**함정 — 실제로 속았던 것들**

- **가려진 창에 `PrintWindow` 금지.** 마지막 합성 프레임이 나와, 갱신 중인 창이 멈춘 것처럼 보인다.
- **앞에 있지 않은 창을 화면 캡처하면 다른 앱이 찍힌다.** 캡처 전에 대상 창이 최상위·복원 상태인지 확인한다.
- **작은 글씨 OCR 은 틀린다.** `0.000`/`Idle` 처럼 "그럴듯한" 값을 지어낸다. 숫자는 VM·프로토콜 로그와 대조하고, 읽을 영역만 `-Crop` 한다.
- **"화면이 비었다"와 "컨트롤이 없다"는 다른 문제다.** 픽셀이 비면 UIA 요소 트리로 컨트롤 존재 여부를 확인해 원인 범주를 가른다.
- **stale 이미지로 "UI 스레드가 막혔다"고 단정 금지.** 디스패처 생존은 `Dispatcher.UIThread.InvokeAsync` 프로브로, 창 응답은 밖에서 `SendMessageTimeout(WM_NULL)` 로 잰다(0 이면 hang).
- **PS 5.1 보조 스크립트에 한글을 쓰면 BOM 을 붙인다.** `Out-File -Encoding utf8` 은 BOM 없는 UTF-8 이라 `powershell.exe`(5.1)가 ANSI 로 읽어 한글이 깨진다 → `[System.IO.File]::WriteAllText($p, $s, [System.Text.UTF8Encoding]::new($true))`. (`agent/tools/screenshot-app.ps1` 은 파일 자체에 BOM 이 있어 안전하다.)

**멈춤/폭주(hang·100% CPU)는 추론하지 말고 샘플링한다**

```powershell
dotnet tool install -g dotnet-stack          # 없으면 먼저 설치한다
Get-Process testhost,GrblPilot.App | Sort-Object CPU -Descending |
  Select-Object Id,ProcessName,@{n='cpu';e={[int]$_.CPU}},Threads   # 뜨거운 프로세스·스레드
dotnet stack report -p <pid>                 # 전체 스레드 스택. CPU_TIME 표시된 스레드가 범인이다
```

- **한 번의 샘플로 단정하지 않는다.** 3~5회 반복해 같은 프레임이 나오는지 확인한다.
- 스택이 프레임워크/예외 재throw 안쪽이면 그 자리에서 도는 **루프를 코드에서 찾아**, 무엇을 기다리는지(예외 종류·태스크 상태·토큰 상태)를 **임시 계측으로 실측**한다. 로그는 테스트 캡처가 아니라 `%TEMP%` 파일에 직접 쓰면 정지 중에도 읽을 수 있고, 반복 횟수를 세면 초당 회전수까지 나온다.

**뷰어 단독 하네스** — 뷰어·잡 로직이 의심될 때는 앱 전체를 띄우지 말고 `dotnet run --project GrblPilot.ViewerHarness` 를 쓴다: G코드 주입(1천/1만/5만줄) · 실행 라인 통지 · **FPS 계기판** · 뷰어 명령 일체 · `링크 침묵`/`긴 이동 15초` 재현 버튼. 창은 `ShowActivated=false`라 포커스를 가져가지 않는다.

- 실측 기준: 5만 줄(세그먼트 50,002) 실행 중 **평균 45~51 FPS / 최소 15~23 / 마지막 49~59**(WPF 헤드, 4회 반복). `--measure=50000:10` 로 같은 측정을 다시 한다.
- **회전 FPS 는 `--spin=프로그램;초[:배율]`** — GCode 파일 경로(또는 생성할 줄수)를 주입하고 시점을 돌린 뒤 매 프레임 카메라를 돌려(드래그와 같은 `ToolpathCanvas.MoveCamera` 경로) FPS 를 보고한다. `GRBLPILOT_SPIN_QUIET=1` 이면 장식을 다 끄고 경로만 재서 원인을 가른다.
- **프레임 비용의 모델 (2026-10-07 실측)** — 프레임 비용은 **칠하라고 넘긴 선의 화면 길이**가 정한다(세그먼트 수도 figure 수도 아니다: 면치기 샘플 2,961 이동이 137,000px 로 회전 6.6 FPS, 5만 이동 서펜타인은 7,000px 로 60Hz 상한). 그래서 셋이 함께 필요하다 — ① 이동·잡 실행 중에는 `MovingPixelBudget`(8,000px ≈ 9ms)만큼만 그린다(`ToolpathProjector.StrideForLength`) ② 세그먼트를 **뷰포트로 잘라 넘긴다**(`ToolpathProjector.Clip` — 확대 시 106mm 패스가 약 16,000px 로 투영되는데 엔진은 제출된 길이로 값을 치른다: 클립 전 ×20 이 5.9 FPS, 후 58.4) ③ 정지 프레임은 `ToolpathCanvas` 가 슬라이스별 `DrawingVisual` 로 나눠 칠한다. 엔진 교체(Skia `DrawPoints`)·AA 끄기·장식 끄기는 **측정으로 이득이 없었다**(GPU tier 2 가속은 켜져 있다).
- 실측(`--spin`, 같은 프로그램·시점): 면치기 샘플 fit **54.9** · ×20 **58.4** · ×100 **58.9**, 50,000줄 ×20 **57.1 FPS**.

### 1.11 통신 지연·단절 — UI 는 멈추지 않는다

**요구: 시뮬레이터 결함이든, 실기 컨트롤러의 예상치 못한 오작동이든 — 통신이 끊기거나 지연되더라도 UI 는 멈추지 않아야 한다.**

| 규칙 | 내용 |
|------|------|
| **UI 스레드는 링크를 기다리지 않는다** | 링크 대기는 전부 `async`. 실행 경로에 `.Result`·`.Wait()`·`GetAwaiter().GetResult()` 를 두지 않는다(종료 경로 `App.OnDesktopExit` 만 예외로, 주석에 그 이유가 있다) |
| **대기는 보이게** | `ILinkWatchdog` 가 침묵을 감시한다 — **10초 → 상태 표시줄 경고**, **60초 → `JobRunner` 가 `Error`**(리셋은 보내지 않는다: 끊긴 링크는 명령도 못 받는다). 새 대기 지점을 만들면 이 계약에 연결한다 |
| **"무한 대기" 금지** | `keepWaitingWhenLate` 처럼 타임아웃을 무효화하는 분기를 만들 때는 **다른 감시가 반드시 그 대기를 끊어야** 한다. 이걸 빠뜨려 잡이 무한 대기하고 UI 에 표시가 없던 것이 §3.9 의 결함이었다 |
| **감시는 활성 상태에서만** | 감시는 Running/Paused/AwaitingToolChange 에서만 돈다. **홀드 중에도 상태보고는 계속 오므로 홀드를 단절로 오탐하지 않는다** |
| **오프스레드 통보는 마샬링** | 감시 이벤트는 타이머 스레드에서 온다 → `IUiDispatcher.Post` 로 UI 스레드에 올린 뒤 바인딩 상태를 만진다 |
| **단절을 화면으로 고정** | 표면을 바꾸면 `LinkLossUiTests` 처럼 **VM 값이 아니라 실제로 그려진 컨트롤**(`TextBlock.IsVisible`)까지 단언한다 |

### 1.12 지역화

- WPF 헤드는 `GrblPilot.App/Locale/Strings.<culture>.xaml` 리소스 사전 + `ILocalizationService` 로 전환한다(기본 문화권 `ko-KR`, `en-US` 제공). 새 문구는 반드시 리소스에 추가하고 XAML 에는 키만 둔다.
- **`<sys:String>` 의 값이 `{` 로 시작하면 안 된다.** 그 값은 *요소 콘텐츠*라 `{}` 이스케이프가 적용되지 않는다 — `{}{0}줄…` 로 쓰면 리터럴로 남아 `String.Format` 이 예외를 던지고, 그 예외는 바인딩이 삼켜 **화면에는 빈 값**으로 보인다. 게다가 모든 UI 시나리오가 "바인딩 경고 0" 을 단언하므로 **UI 테스트 전량이 실패**한다(실측: 118건). 포맷 문자열은 `프로그램: {0}줄…` 처럼 단어로 시작하라.
- 새 키는 두 사전(ko-KR·en-US)에 **같은 이름**으로 넣는다 — `LocalizationResourceTests` 가 뷰 키 존재와 문화권 간 키 동일성을 검사한다.

### 1.13 파일 크기 — 이 프로젝트의 문턱값

| 규칙 | 기준 |
|------|------|
| **한 파일 최대 500줄** | 위반 시 경고, 650줄 초과 금지 |
| **한 public 클래스 = 한 파일** | partial·중첩 클래스 지양 |
| **메서드 50줄 이하** | 초과 시 private 메서드로 분할 |

### 1.14 금지 패턴

- ❌ `public static class` + 전역 상태 (Diagnostics, MessageBoxBridge 제외 — 인프라스트럭처)
- ❌ `new` 로 서비스 직접 생성 (예: `new GrblProtocol()`)
- ❌ 블로킹 대기 (`Dispatcher.Invoke`, `DoEvents()`, UI 스레드에서 `Task.GetAwaiter().GetResult()`)
- ❌ 코드비하인드에 비즈니스 로직 작성
- ❌ 500줄 넘는 파일 신규 생성 (기존 파일 분할 시 500줄 이하 목표)

### 1.15 커밋 — 프로젝트 값

| 규칙 | 내용 |
|------|------|
| **커밋 시점** | 빌드·테스트가 통과하고 diff 검토를 마친 뒤 자동으로 커밋한다(허락을 묻지 않는다). 파일이 실제로 바뀌지 않았거나(공백·주석만) 의미 있는 변화가 없으면 커밋하지 않는다 |
| **단위** | 하나의 논리적 변경 = 하나의 커밋. 서로 무관한 수정을 섞지 않는다 |
| **메시지** | Conventional Commits + 한국어: `type(scope): 설명` |
| **타입** | `feat` · `fix` · `refactor` · `test` · `docs` · `build` · `chore` · `perf` · `style` |
| **scope** | `core` · `infra` · `ui` · `app` · `simulator` · `tests` · `docs` |
| **예시** | `fix(ui): SD 카드 버튼이 눌려도 아무 동작도 하지 않던 문제` · `fix(wpf): 프로그램 목록의 우클릭 메뉴가 죽어 있던 문제(팝업이 ElementName을 해석하지 못함)` · `test(ui): 바인딩 경고 0건을 회귀 테스트로 고정` |
| **push** | ❌ 하지 않는다 — 로컬 프로젝트다. `origin` 은 upstream 참조용이므로 push 여부를 묻거나 언급하지 않는다 |

**커밋 금지 대상** (미추적 상태로 남긴다)

- **자체 `.git` 을 가진 벤더 클론** — 그대로 `add` 하면 **깨진 gitlink** 가 된다. 빌드에 필요해 넣어야 하면 먼저 `.git` 을 지운다(미사용 벤더 코드는 넣지 않는다 — `Vector-master/`(RP.Math)가 그렇게 들어왔다가 2026-10 에 미사용으로 판명돼 제거됐다)
- **스크래치/도구 잔해** — `agent/scratch/`, `.reasonix/` (`.gitignore` 에 있다)
- **빌드 산출물** — `bin/`, `obj/` (`.gitignore` 에 포함됨)

### 1.16 에이전트 작업 흐름

```
1. IXxx.cs 인터페이스 읽어 계약 파악    (작은 파일, 즉시 이해 가능)
2. 실패하는 테스트 작성 (Red)            (기대 동작 명시 — 파일은 Tests/ 하위에 만든다)
3. Xxx.cs 구현체 작성/수정 (Green)       (파일이 500줄 넘으면 분할 신호)
4. pwsh agent/tools/build-and-run.ps1 -NoStart → 빌드 오류 0   (실행 중 인스턴스는 스크립트가 먼저 종료한다)
5. dotnet test  → 변경에 관련된 테스트 통과 확인
6. UI 가 바뀌면 in-process 하네스(GrblPilot.UITests)로 검증하고 캡처를 비전 모델로 읽는다(1.10). 실기 창 스크린샷은 사용자 허락 후에만
7. 변경된 파일만 diff 검토
8. 의미 있는 수정이면 커밋 (1.15)
9. 작업을 마치면 pwsh agent/tools/build-and-run.ps1 -Detached 로 새 앱을 띄운다 (옛 인스턴스를 남기지 않는다 — "고쳤는데 그대로다"의 흔한 원인)
```

### 1.17 품질·안전 기준

| | |
|---|---|
| 테스트 | 게이트가 아니라 작업 중 피드백이다 — 변경에 관련된 단위·통합·UI 시나리오를 돌린다 |
| 검증 | 수용 기준은 **바깥에서 관찰 가능한 동작**이어야 한다 (CLI 출력, 파일, 화면) |
| 성능 | 뷰어 FPS 는 1.10 의 실측 기준으로 잰다(다른 화면은 아직 안 본다) |
| 안전 | 기계를 움직이는 경로(잡 스트리밍·조그·홈)는 실기 창을 남기거나 잡 중 강제 종료하지 않는다 — 앱은 송신기다 |

**에이전트가 하면 안 되는 것**: 스펙·테스트 파일을 고쳐서 통과시키기 · 요청 범위 밖의 리팩터링 · 새 의존성 추가 · "일단 다 만들고 나중에 정리".

- **에러 처리 인프라**: `IDiagnosticsService.FatalError(title, ex, message)`(치명적 예외) · `IMessageBoxService`(MessageBox 추상화 — 테스트 시 모의 가능)

### 1.18 참고

- `agent/specs/grbl-protocol.md` — Grbl/grblHAL 프로토콜 명세(GrblPilot 기준). `agent/tools/verify-grbl-protocol.ps1` 이 원문과 대조한다
- `agent/specs/grblhal-protocol.md` — grblHAL 프로토콜 정본(송신기·시뮬레이터 공통)
- `agent/specs/grblhal-gcode.md` — grblHAL 지원 G코드 목록과 드라이버·설정 조건
- **이력·회고 문서는 두지 않는다** — 무엇을 왜 바꿨는지는 git 이력(커밋 메시지)에 있다

## 2. 공통규칙 (이하 절대 수정금지)

<!-- COMMON_RULE:BEGIN version=v0 -->
