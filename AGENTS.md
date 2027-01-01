<!-- pilot-doc: v3 -->
# GrblPilot — Grbl/GrblHAL GCode 송신기

Grbl/GrblHAL CNC 컨트롤러로 GCode를 전송하는 C# / .NET 10 데스크톱 애플리케이션 (UI: WPF — Avalonia 헤드는 2026-10-05에 삭제).

---

## 1. 프로젝트 종속적 규칙

### 1.1 프로젝트·스택

- **제품 정체성·배포 원칙**: `ioSender` 기반으로 수정한 **산업용 제어기(컨트롤러, https://github.com/dahae2077/cnc-controller-6x.git) 전용 조작반(콘솔)**. 전문·비전문가 모두 쉽게 사용할 수 있도록 설계하며, `grblHAL` 프로토콜을 지원하고 **전용 기능은 추후 커스텀 프로토콜**로 동작할 예정이다. **순수 포터블** 배포가 원칙 — 무설치로 동작하며 **레지스트리·`%APPDATA%` 등을 참조하지 않는다**. 또한 로컬 네트워크에서만 제어기에 접속하는 환경을 전제로 하며, 방화벽 수동 설정이나 관리자 권한에 의존하지 않는다 (2026-12-26 사용자 지시)
- **특장점 — 선반 마법사**: 수동 선반을 CNC로 개조한 운용자가 **G코드를 직접 입력하는 대신 한글로 대화하며** 가공을 쌓아 가는 반자동 선반 콘솔(`GrblPilot.Core/Lathe` + `Features/Lathe`). 이 앱의 존재 이유이므로, 선반 화면의 흐름·문구·그림은 "G코드를 아는 사람"이 아니라 **현장 터너**를 기준으로 판단한다 (2026-10-17 사용자 지시)
- **주 고객층·용어 및 디자인 원칙 (일반인·노령 기계공 기준)**: 옵션·설정 화면은 필수 과정이지만, 주 고객층은 **일반인과 노령 기계공**이다. 모든 UI 문구·라벨·설명·가이드라인·디자인 패턴은 개발자·네트워크 전문 용어(예: `호스트명` 등) 대신 **현장에서 직관적으로 이해되는 쉬운 한글 표현**(예: `제어기 이름`, `제어기(컨트롤러)`)과 큰 글씨·명확한 대비·단순한 조작 흐름을 유지한다. **"고급" / "Advanced"** 라는 표현은 **"상세" / "Detail"** 로 통일한다(예: `상세 설정` / `Detail settings`). 새 설정 항목이나 화면을 만들 때도 같은 기준을 적용한다 (2027-01-01 사용자 지시)
- **터치모니터 전제 디자인 원칙 (키보드·마우스는 옵션)**: 콘솔 앱은 **터치모니터를 전제로 개발**한다. 키보드·마우스 입력은 보조 수단(옵션)일 뿐이며, **키보드나 마우스로만 조작하거나 접근할 수 있는 기능은 배제**한다(예: 호버 전용 툴팁, 우클릭 전용 메뉴, 단축키 전용 기능, 마우스 드래그 전용 필수 조작). **툴팁(`ToolTip`)은 사용하지 않는다** — 터치 환경에서는 호버가 없으므로 필요한 안내는 화면에 직접 표시한다 (2027-01-01 사용자 지시)
- **스택**: C# / .NET 10, **WPF 단일 UI 헤드**. FlaUI 기반 자동화는 채택하지 않았다
- **솔루션**: `GrblPilot.slnx` (9개 프로젝트 — 제품 5개: Core · Infrastructure · UI · App · ViewerHarness / **`Tests/` 아래 4개**: UnitTests · IntegrationTests · RealMachineTests · UITests). `GrblPilot.Simulator` 와 그 테스트는 slnx 밖에 있고 테스트만 `Tests/GrblPilot.Simulator.Tests/` 에 있다
- **테스트 스택**: xUnit + NSubstitute + FluentAssertions
- **저장소·원본(upstream)**: 작업 저장소 `origin` 은 https://github.com/dahae2077/cnc-control-panel.git 이다. 원본 `upstream` 은 https://github.com/terjeio/ioSender — BSD 3-clause 귀속 참조용이며 **push 금지**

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

# 실기 grblHAL — 기본은 전부 Skip. GRBLPILOT_REAL_MACHINE=1 일 때만 실제로 움직인다 (1.9)
dotnet test Tests/GrblPilot.RealMachineTests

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
| **에이전트 기본 시퀀스: 종료 → 빌드 → 앱 즉시 실행 → 테스트(`--no-build`) 백그라운드 (암묵적 자동 수행)** | 빌드 중 `GrblPilot.App` 이 실행 중이라 파일이 잠겨 있으면 사용자에게 종료·재실행을 부탁하지 않고 **① 실행 중 앱 자동 종료 + 빌드 + 새 앱 즉시 자동 실행 (`pwsh agent/tools/build-and-run.ps1 -Detached`) → ② `dotnet test --no-build` 를 백그라운드로 실행** 시퀀스를 기본으로 자동 수행한다. `--no-build` 를 쓰면 앱이 떠 있는 상태에서도 exe 파일 잠금(`MSB3027`)에 걸리지 않으며, 테스트가 실패해 수정 후 다시 빌드할 때는 `build-and-run.ps1` 이 실행 중인 앱을 먼저 종료하고 빌드한다 (2026-12-26, 2027-01-01 사용자 지시) |
| **시뮬레이터도 exe 를 잠근다 — 빌드 전에는 떠 있으면 안 된다** | `GrblPilot.Simulator` 는 `GrblPilot.slnx` 밖이지만 **`GrblPilot.UITests` 가 `GrblPilot.Simulator.csproj` 를 참조**하므로 이 빌드가 `GrblPilot.Simulator.exe` 를 쓴다 — 떠 있으면 같은 `MSB3027` 로 **솔루션 전체 빌드가 실패한다**(실측 2026-10-05, 당시 이름 `GrblSimulator`: `파일이 "GrblSimulator (25780)"에 의해 잠겨 있습니다` → exit 1). 그래서 순서는 **빌드 → 시뮬레이터 → 앱**이다(`run-app-with-simulator.ps1` 도 먼저 떠 있는 것을 정리하고 빌드한 뒤 띄운다). 종료 목록(`build-and-run.ps1`)에는 넣지 않는다 — 넣으면 아래 "샘플 G코드" 자동 로드가 함께 사라지고, 빌드는 시뮬레이터가 **떠 있을 때만** 막힌다 |
| **샘플 G코드(`sample_face_100x100.nc`)는 시뮬레이터가 있어야 붙는다** | DEBUG 앱은 시작 **2초 뒤** `appsettings.json` 의 `Simulator` 절로 자동 접속하고, 성공하면 `Simulator:AutoLoadFile`(기본 `sample_face_100x100.nc` — 100×100 지그재그 면치기, 깊이 20 mm, 2,968줄. 밀링 마법사의 생성기로 만든 파일이고 출력 폴더에 복사돼 있다)을 로드한다. 작은 픽스처 `test_gcode.nc` 는 **테스트용**으로 남아 있다(`AppSettingsTests` 가 배포를 고정). 시뮬레이터가 없으면 **접속도 로드도 없이 조용히 지나간다**(로그: `GrblPilot.Simulator is not listening; skipping auto-connect.`) — 뷰어·프로그램 목록이 빈 채로 뜨는 "샘플이 사라졌다" 상태의 정체다. 되돌리려면 시뮬레이터를 먼저 띄운 뒤 앱을 띄운다(자동 접속은 **한 번만** 시도하므로 순서가 중요하다) |
| **앱은 자기 폴더에서 띄운다** | 호스트는 `ContentRoot`(=**작업 디렉터리**)에서 `appsettings.json` 을 읽는다 — 다른 디렉터리에서 띄우면 `Simulator` 설정 자체가 없어져 **아무 오류 없이** 자동 접속·샘플 로드가 꺼진다(실측: 작업 디렉터리를 주지 않고 띄운 앱의 로그에 `Content root path: c:\Windows\System32\spool\drivers\x64\3` 가 찍혔고, 그 인스턴스는 접속도 로드도 하지 않았다). `build-and-run.ps1` 이 작업 디렉터리를 앱의 출력 폴더로 맞춘다 |
| **빌드만 하거나 `--no-build` 없이 테스트할 때는 `-NoStart`** | 앱을 띄워 둔 채 `--no-build` 없이 `dotnet test` 를 돌리면 그 빌드가 다시 exe 에 막힌다. 일반 시퀀스는 위 기본 규칙(`build-and-run.ps1 -Detached` 후 `dotnet test --no-build`)을 따르고, 빌드만 필요할 때 `pwsh agent/tools/build-and-run.ps1 -NoStart` 를 쓴다 |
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
│   ├── Lathe/                     # 선반 대화·프로그램 생성·공중 주행 계약(LatheAirRun)
│   ├── Expressions/               # NGCExpr 분할 구현
│   ├── Communication/             # ICommunicationStream 인터페이스
│   ├── Machine/                   # IMachineState + MachineState
│   ├── Job/                       # IJobRunner
│   ├── Protocol/                  # RealMachineEndpoint — 실기 주소 단일 출처
│   ├── Safety/                    # IMotionSafetyGuard + MotionSafetyGuard — 실기 ±5 mm·영점 강제
│   └── Diagnostics/               # IDiagnosticsService, IMessageBoxService
├── GrblPilot.Infrastructure/       # 통신 구현체 (net10.0)
│   ├── SerialCommunicationStream.cs
│   ├── TelnetCommunicationStream.cs
│   ├── WebSocketCommunicationStream.cs
│   ├── StreamFactory.cs
│   ├── CommunicationService.cs    # Comms.com 대체
│   └── RealMachine/               # RealMachineSession — 실기 접속·영점·가드된 조그·원위치 복귀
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
│   └── appsettings.json           # 배포됨 — App/Simulator/RealMachine/Logging 설정
├── GrblPilot.ViewerHarness/    # 뷰어 단독 하네스 (net10.0-windows) — FPS 계기판, --measure=줄수:초
├── GrblPilot.Simulator/                  # 가상 GrblHAL 컨트롤러 (작업 대상물, slnx 밖) — 그 테스트는 Tests/GrblPilot.Simulator.Tests/
├── Tests/                          # 테스트 (작업 대상물) — 제품 코드와 최상위에서 분리. 새 테스트도 여기에 만든다
│   ├── GrblPilot.UnitTests/       # 단위 테스트
│   ├── GrblPilot.IntegrationTests/ # 순수 통합 테스트 (UI 프레임워크 무의존) — ViewModel·서비스·조합
│   ├── GrblPilot.UITests/          # UI 시나리오 — in-process GrblPilot.Simulator + 실제 TCP + 실제 창
│   │   └── Support/                # UiPlatform(STA 소유)·UiSession·Ui(peer 패턴)·UiArtifacts(번들)
│   ├── GrblPilot.RealMachineTests/ # 실기 grblHAL — 기본 Skip, GRBLPILOT_REAL_MACHINE=1 일 때만 움직인다
│   └── GrblPilot.Simulator.Tests/        # 시뮬레이터 단위 테스트 — GrblPilot.Simulator 는 slnx 밖 독립 구성요소
├── agent/                          # 에이전트가 쓰거나 참고하는 것 전부 — 스크립트·명세·픽스처·스크래치
│   ├── tools/                      # 빌드·실행·디버깅 스크립트
│   ├── specs/                      # 명세 (grbl-protocol.md · grblhal-protocol.md · grblhal-gcode.md · real-machine.md)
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
| `GrblPilot.RealMachineTests` (경로 `Tests/GrblPilot.RealMachineTests`) | `net10.0` | 실기 grblHAL 시험 — Core·Infrastructure 참조, 환경 변수로만 켜진다 |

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
- **테스트 프로젝트 이름** — 앱의 테스트는 종류로: `Tests/GrblPilot.UnitTests`(Core+Infrastructure 단위) · `Tests/GrblPilot.IntegrationTests` · `Tests/GrblPilot.UITests` · `Tests/GrblPilot.RealMachineTests`(물리 기계 — 기본 Skip). 부속 도구의 테스트는 대상으로: `Tests/GrblPilot.Simulator.Tests`. 전부 `Tests/` 아래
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
| **FHD (1920×1080) · 터치모니터 최적화** | 제품 UI는 FHD 해상도와 **터치모니터 운용을 전제**로 설계한다(터치 타깃 최소 높이 44px 이상, `Touch*` 공용 스타일 우선 사용, 키보드·마우스는 옵션이며 전용 기능·우클릭 전용 메뉴·호버 전용 `ToolTip` 배제). 2K 등 고해상도 개발 모니터에서 왜곡 없이 확인하기 위해 앱 기본 시작 상태는 `Normal`(1920×1080, 작업 영역 초과 시 `WindowFitting`으로 축소)로 두고, 현장 최대화 실행은 앱 설정의 `시작 시 최대화`(`StartMaximized`) 옵션으로 전환한다 |
| **기능이 만든 프로그램은 잡 러너에 적재한다** (`IJobRunner.LoadProgram`) | **전송(스트리밍) 경로는 앱에 하나만** 둔다 — 마법사·생성기가 자기 방식으로 라인을 보내면 흐름제어·진행률·뷰어·정지가 전부 우회된다. 실행은 메인 화면의 사이클 시작 (밀링 마법사가 그 예) |

### 1.9 테스트

- **모든 public 메서드에 단위 테스트를 쓴다** — 비즈니스 로직을 고칠 때는 실패하는 테스트(Red)를 먼저 쓰고 구현한다.
- **테스트 파일은 `Tests/` 하위에만 만든다** — `Tests/<프로젝트>/` 에 두고 `GrblPilot.slnx` 에도 `Tests/…` 경로로 등록한다. slnx 밖 구성요소(`GrblPilot.Simulator`)의 테스트도 `Tests/GrblPilot.Simulator.Tests/` 로 모은다.
- **View 배선도 테스트로 고정한다** — "무반응 버튼" 같은 무음 실패는 `surface-wired` 감사가 활성 버튼 전수 검사로 막는다.
- **돌릴 대상은 변경에 관련된 테스트뿐이다** — 프로젝트를 전부 도는 규칙은 없다(사용자 확인 2026-10-09). `dotnet test GrblPilot.slnx` 는 편의 명령일 뿐이고, 넓히는 것은 여러 계층에 걸친 변경이나 마무리 때만이다.

**실기 테스트(`GrblPilot.RealMachineTests`) — 물리 기계 운용 계약**

기계는 하나이고, 계약의 정본은 `agent/specs/real-machine.md` 다. 코드보다 먼저 알아야 하는 것만 여기 적는다.

| 규칙 | 내용 |
|------|------|
| **주소는 코드가 유일한 출처** | `GrblPilot.Core/Protocol/RealMachineEndpoint.cs` 의 `Host`·`Port`·`ConnectionString`·`StreamType`. 환경 변수·인자·설정으로 바꾸는 경로를 만들지 않는다. `GrblPilot.App/appsettings.json` 의 `RealMachine` 절은 배포용 사본이며 `AppSettingsTests` 가 코드 상수와의 일치를 고정한다 |
| **게이트 없이는 움직이지 않는다** | `[RealMachineFact]` 는 `GRBLPILOT_REAL_MACHINE=1` 이 없으면 Skip 사유와 함께 건너뛴다. 프로그램 전체를 흘리는 공중 주행은 `[RealMachineAirRunFact]` 로 `GRBLPILOT_REAL_AIRRUN=1` 까지 있어야 한다(두 번째 게이트) |
| **한 번에 한 세션** | `Tests/GrblPilot.RealMachineTests/AssemblyInfo.cs` 가 어셈블리를 직렬화한다 — 두 세션이 동시에 조그하면 서로의 원점이 틀어진다(실측 2026-11-13: 가드는 X 2.530 mm 이탈을 보고했지만 실제 `MPos` 는 0.000) |
| **가드는 코드에 있다** | `MotionSafetyGuard` 가 X/Y/Z 만 · 1회 조그 ≤ 5 mm · 시작점 기준 ±5 mm · 영점(`MarkWorkZero`) 전 모션 거부 · 원시 모션 GCode(`G0/G1/G2/G3/G10/G28/G29/G30/G38/G53/G90/G91/$J=/$H`, 영점 `G10 L20` 블록만 예외) 거부를 강제한다. `GrblProtocol` 이 가드를 쥐고 있어 `RealMachineSession` 을 거치지 않아도 우회할 수 없다. 가드는 **실기 시험 세션**(`RealMachineSession.OpenAsync`)에서만 무장된다 — 앱의 일반 조그에는 ±5 mm·영점 선행 제약이 없다 |
| **세션 표면은 작다** | `RealMachineSession` 의 **공개** 표면에는 홈·리셋·언록·프로그램 스트리밍이 없다 — 필요한 시험은 손으로 돌린다. 실시간 명령 시험은 `internal Controller`(같은 링크·같은 가드, `InternalsVisibleTo`)로 프로토콜을 직접 쓴다(`RealtimeTests`, 2026-11-14 실기 5/5). 접속은 `$I+` 식별 → `Idle` 확인 → `G54` + `G10 L20 P0 X0 Y0 Z0` 영점, 종료는 원위치 복귀·검증(`ReturnToleranceMm` 0.05 mm) → G54 복원 → 링크 종료 |
| **공중 주행도 같은 조립** | 앱과 같은 `CommunicationService` + `GrblProtocol` + `GCodeStreamer` + `JobRunner` 하나로 보내고, 보내기 전에 `LatheAirRun.Refusals`(상자 밖 이동·다른 축·G53·G28/G30·G91·스핀들·쿨런트)로 거부한다. `$32` 는 원래 값으로 되돌린다 |
| **공중 주행은 절삭이 아니다** | t4 는 공중 주행으로 종결됐다(2026-11-13, 실기 6/6). 이 컨트롤러는 `[AXS:4:XYZA]` 라우터라 선반 절삭이 성립하지 않는다 — 실제 절삭(소재 제거·치수·표면)과 선반 좌표계 전제는 **확인되지 않았고**, 공중 주행의 green 을 「실기 절삭 검증됨」으로 쓰지 않는다. 선반 구조 컨트롤러가 생기면 다시 연다 |
| **운용자가 있어야 한다** | 소재·공구를 빼고, G54 X0/Z0 여유를 확인하고 비상정지 앞에 선다 — 실기 시험은 사용자 확인 없이 돌리지 않는다(1.17 안전) |

**UI 시나리오 하네스(`GrblPilot.UITests`) — 실기 경로**

`GrblPilot.Simulator`를 테스트 프로세스 안에서 임시 포트로 띄우고, 실제 앱 호스트(`AddGrblPilotApp()`)의 창을 **실제로 띄우되 화면 밖에 주차하고 활성화하지 않고**(`WpfHost.ShowOffscreen`) 렌더한 뒤 **실제 TCP**로 연결한다. 통신 모의는 `GrblPilot.IntegrationTests`에만 둔다.

| 규칙 | 내용 |
|------|------|
| 시나리오 작성 | `UiTestBase.RunScenario("이름", (session, artifacts) => { ... })` — 시나리오 클래스는 `[Collection(UiCollection.Name)]`으로 직렬화(정의에 `DisableParallelization = true`) |
| **창 표시** | 창은 `WpfHost.ShowOffscreen(window, 폭, 높이)` 하나로 띄운다 — 가상 화면 밖에 주차하고 비활성·비작업표시줄로 세운다(`Support/WpfHost.cs`). 테스트 파일의 직접 `window.Show()` 는 UI 계약 감사의 위반이다(허용은 `WpfHost.cs` 한 파일) |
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
| **대기는 보이게** | `ILinkWatchdog` 가 침묵을 감시한다 — **10초 → 상태 표시줄 경고**, **60초 → `JobRunner` 가 `Error`**(리셋은 보내지 않는다: 끊긴 링크는 명령도 못 받는다). 실행 중에는 `GCodeStreamer` 의 ack 타임아웃(30초)이 먼저 `Error` 를 내고, 60초 문턱은 홀드·공구교체 대기에서 유효하다(실측: `agent/specs/real-machine.md`). 새 대기 지점을 만들면 이 계약에 연결한다 |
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
| **메시지** | **한글** 작성 원칙: 커밋 제목·본문·파일별 수정사항을 모두 한글로 작성한다 (`type(scope): 한글 요약` 형식) |
| **릴리즈·이력** | 릴리즈 노트·태그 메시지·변경 내역(체인지로그)·PR 제목/본문 등 모든 이력·배포 문구도 **한글**로 작성한다. **릴리즈할 때는 에이전트가 직전 태그 이후 변경 사항을 분석해 `기능 추가` / `버그 수정` / `개선` 등 요약본을 릴리즈 본문에 한글로 자동 작성한다** (2026-12-30 사용자 지시) |
| **타입** | `feat` · `fix` · `refactor` · `test` · `docs` · `build` · `chore` · `perf` · `style` |
| **scope** | `core` · `infra` · `ui` · `app` · `simulator` · `tests` · `docs` |
| **예시** | `fix(ui): SD 카드 버튼 명령 핸들러 연결` · `fix(app): 프로그램 목록 팝업 컨텍스트 메뉴 ElementName 오류 수정` · `test(ui): 바인딩 경고 0건 회귀 테스트 추가` |
| **push** | `origin`(`dahae2077/cnc-control-panel`, `master`)으로 push 한다. **`upstream`(`terjeio/ioSender`)에는 절대 push 하지 않는다** |

**커밋 금지 대상** (미추적 상태로 남긴다)

- **자체 `.git` 을 가진 벤더 클론** — 그대로 `add` 하면 **깨진 gitlink** 가 된다. 빌드에 필요해 넣어야 하면 먼저 `.git` 을 지운다(미사용 벤더 코드는 넣지 않는다 — `Vector-master/`(RP.Math)가 그렇게 들어왔다가 2026-10 에 미사용으로 판명돼 제거됐다)
- **스크래치/도구 잔해** — `agent/scratch/`, `.reasonix/`, `.pilot/`, `.deck/` (`.gitignore` 에 있다)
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
- `agent/specs/real-machine.md` — 실기 grblHAL(`192.168.0.17:8887`)의 접속·모션 안전·공중 주행 계약. `RealMachineSession`·`MotionSafetyGuard`·`GrblPilot.RealMachineTests` 가 구현하고, 주소·게이트·심볼은 그 문서와 코드가 함께 움직인다
- **이력·회고 문서는 두지 않는다** — 무엇을 왜 바꿨는지는 git 이력(커밋 메시지)에 있다

## 2. 공통규칙 (이하 절대 수정금지)

<!-- COMMON_RULE:BEGIN version=v28 -->

---

## 1. 적용 범위와 두 층 (Scope)

1. **거는 자리**: 프로젝트 `AGENTS.md` 의 꼬리(§15), Deck 세션의 첫 문장·프롬프트, 사람과 에이전트가 함께 쓰는 코드·문서·커밋.
2. **정하는 것**: 자리와 원칙. 경로·명령·시험 필터·프로세스명·계획 파일 이름·스크래치·캡처 자리·잠정값처럼 프로젝트마다 다른 값은 프로젝트 머리가 정한다(§15-3).
3. **값이 없을 때**: 파일은 프로젝트 루트, 스크래치·캡처는 저장소 밖 임시 폴더(Windows `$env:TEMP`, POSIX `$TMPDIR`), 계획은 프로젝트가 정한 계획 파일 하나 — 정한 사실은 머리에 한 줄 적는다.
4. **충돌하면 머리가 이긴다**: 같은 자리에 대해 머리(프로젝트 고유 값)와 꼬리가 다르게 말하면 머리가 이긴다.

---

## 2. 미디어·에셋 (`.assets/`)

- 사진·도면·캡처·생성 SVG·PDF 등 모든 미디어는 프로젝트 루트 `.assets/` 에 두고, 문서에서는 `.assets/파일명.확장자` 상대 경로로 가리킨다. 파일명은 영문 소문자와 `_`.

---

## 3. 문서 서식·링크 (Docs Format)

1. **상단 관리용 표 금지**: 문서 번호·판본·발행 기관·개정일 같은 표 없이 제목 뒤에 곧바로 본문 절(`## 1. 개요`)로 들어간다.
2. **개정 이력 금지**: 본문 상·하단에 버전 표나 «개정 이력» 절을 두지 않는다 — 추적은 git 로그와 스크래치(§6)가 진다.
3. **`.md` 노출 금지**: 링크 텍스트·표·본문에 `.md` 를 보이지 않는다 — 링크는 `[문서 제목](./파일명.md)` 꼴로 쓴다.
4. **원시 URL·퍼센트 인코딩 금지**: `file:///`·`http://`·`%20` 을 쓰지 않고 의미가 드러나는 텍스트에 표준 상대 경로를 건다.
5. **Mermaid**: 세로형(`flowchart TD`/`direction TB`)과 `subgraph` 로 묶어 가로 퍼짐을 막고, 투명 배경에서 선이 묻히지 않게 `classDef`·`style` 로 배경·테두리를 준다.
6. **중복 금지**: 이 문서의 원칙을 프로젝트 머리에 되풀이하지 않는다 — 자동 주입되므로 중복은 컨텍스트를 두 배로 쓴다. 머리에는 고유 값만 적고 공통규칙은 `vN §N 「절 제목」` 한 줄로 인용한다. 파일 끝의 `COMMON_RULE` 꼬리는 코드가 관리하는 사본이라 예외다(§15).
7. **문서는 모델을 위해 쓴다**: 문서의 독자는 **에이전트**다(2026-11-10 사용자 지시). 사람이 읽는 설치법·버튼 설명·조작 예시·단계별 작업 이력·개정 연혁·배경 서술은 문서가 아니다 — 그 사실은 화면·코드·주석·git 이력이 진다. 문서에 쓰는 것은 ① 어디에 무엇이 있는가(경로·역할) ② 코드만 읽어서는 비싸게 알 수 있는 계약·불변식·판(版)·설정 키 ③ 무엇을 바꾸면 무엇을 어떻게 검증하는가 셋뿐이고, 문장은 사람을 설득하는 글이 아니라 사실을 찾아 쓰는 표·목록으로 짧게 쓴다. 새 사람용 문서를 만들지 않는다.

---

## 6. 스크래치와 수치 검증 (Scratch & Numeric Verification)

1. **스크래치 자리**: 검증 코드·프로브·중간 계산·로그는 프로젝트가 정한 스크래치 폴더에만 둔다(정하지 않았으면 §1-3). 수명은 에이전트가 관리하고 사용자 문서 트리를 오염시키지 않는다. 저장소가 그 자리를 정했다면 `.gitignore` 로 막고(§12-4), 저장소 밖이면 아무것도 남기지 않으며, 남길 근거는 시험 코드나 문서로 옮긴다.
2. **수치는 코드로 검증**: 모든 수치와 공학적 결과는 스크래치 검증 코드로 정합성을 확인한 뒤 문서에는 요약 수치와 표만 적는다.

---

## 8. 문서 체계와 계약 (Contract Specification)

1. **`docs/` 는 구현된 것만, 모델이 읽는 것만**: 구현·검증된 실체(As-Is)만 나눠 기술하고, 그중에서도 에이전트가 코드를 읽는 비용을 줄이는 사실만 남긴다(§3-7). 사람이 읽는 안내서·매뉴얼·연혁은 `docs/` 에 두지 않는다.
2. **계획은 한 파일로 (Single Plan File)**: 앞으로 할 일(To-Be)은 프로젝트가 정한 계획 파일 한 자리에 모은다 — 이름·판·필드·자리는 머리가 정한다(§1-2). `docs/` 에 계획 절을 두거나 여러 파일로 흩지 않고, 사람용 사본 없이 화면이 그린다.
   - **항목은 «파일 묶음» 하나를 끝낼 크기**로 쪼갠다 — 같은 파일을 만지는 요구는 한 항목에 모아 순서대로(검증이 다르면 항목에 모두 적는다), 다른 파일이면 묶음마다 세운다. 선행은 순서로 잇고 별도 로드맵·마일스톤 파일을 만들지 않는다.
   - `docs/`(As-Is)와 계획(To-Be)의 경계를 지킨다 — 구현하지 않은 기능을 구현된 것처럼 쓰지 않는다.
3. **계약(Contract)**: 기술 문서는 에이전트가 딛는 범위·품질 기준을 담은 계약서다. 경로·심볼·인터페이스·파라미터·프로토콜·설정 키·시험 이름이 바뀌면 그 사실을 인용한 문서를 그 턴에 동기화해 Drift 를 막는다 — 고칠 문서가 없으면 사람용 문서를 새로 만들지 않는다(§8-5).
4. **검증된 내용만**: 문서의 수식·알고리즘·성능 수치는 단위 테스트나 스크래치 검증으로 입증된 것만 쓴다.
5. **남길 것과 걷을 것**: 문서를 새로 쓰기 전에 ① 이 사실을 코드가 이미 말하는가 ② 에이전트가 틀리면 무엇이 깨지는가 를 묻는다. 둘 다 «아니오» 면 쓰지 않는다. 사람용이거나 낡은 서술은 그 턴에 지운다 — 남겨 두면 다음 세션이 그것을 읽고 비용을 다시 낸다.

---

## 9. UI 애플리케이션 작업 규칙 (UI Work)

1. **UI 변경은 앱 실행 확인까지가 완료 조건**: 빌드·단위 테스트 통과로 끝내지 않고 앱을 직접 실행해 화면을 확인하고 캡처를 보고한다. 캡처는 프로젝트가 정한 스크래치 자리(§6-1)에 남기고 `docs/` 의 As-Is 와 화면이 맞는지도 본다.
2. **착수 전 프로세스 종료**: 이전 빌드의 앱 프로세스가 남아 있으면 강제 종료한다 — 파일 잠금으로 빌드가 실패하거나 구버전 화면을 최신으로 오인한다. 순서는 종료 → 빌드 → 실행이고, 종료 뒤 잔여 프로세스를 확인한다. 프로세스명·경로는 머리에 적는다.
3. **캡처는 비파괴 방식만**: 창의 크기·위치·Z 순서·최소화 상태와 마우스 커서를 바꾸지 않고, 다른 창에 가려져 있어도 성립해야 한다 — `PrintWindow` + `PW_RENDERFULLCONTENT`, DWM/Windows Graphics Capture 같은 오프스크린 캡처를 쓴다.
4. **포커스·커서를 건드리는 UI 테스트 금지**:
   - 자동화가 입력 포커스를 빼앗거나 커서를 움직이거나 Z 순서를 바꾸면 안 된다 — 다른 창에서 타이핑 중이어도 그대로여야 한다.
   - **금지**: `SetForegroundWindow`, `ShowWindow`(복원·최대화·전면화), `Window.Activate()`·`BringIntoView()`, 전역 입력 주입(`SendInput`·`keybd_event`·`mouse_event`, AutoHotkey), 커서를 옮기는 모든 호출(`SetCursorPos`·`Cursor.Position`), 합성 `WM_MOUSEMOVE`, 커서 이동을 동반하는 좌표 클릭, 전면화 없이는 안 되는 `CopyFromScreen`.
   - **허용**: 비파괴 캡처(3항), UIA 의 `InvokePattern`·`TogglePattern`·`SelectionItemPattern` 처럼 포커스 이동 없이 자동화 피어를 직접 부르는 조작, 헤드리스 단위 테스트.
   - 호버 효과는 커서를 옮겨 확인하지 않는다 — 로직은 뷰모델 단위 테스트로 재고, 화면 확인이 꼭 필요하면 사용자에게 요청해 그 사실을 보고에 적는다. 포커스 없이는 확인할 수 없는 항목도 같다.
5. **생성 이미지의 완결성 검증**: 제출 전 PNG 의 `IEND` 청크와 마지막 픽셀까지의 전체 디코드 성공을 확인한다. 클라우드 동기화 폴더에 바로 쓰면 잠금으로 **4 KiB·64 KiB 경계에서 잘린 파일**이 남고, 잘린 이미지는 일부만 디코딩돼 정상처럼 보여 육안으로 검출되지 않는다. 손상 이미지는 즉시 지우고 다시 만든 뒤에만 붙인다 — 한 번 붙이면 이후 모든 요청이 `HTTP 400 unsupported image` 로 거부되고 새 세션 없이는 복구되지 않는다. 절차는 메모리 인코딩 → 바이트 검증 → 파일 기록 → 재검증이고, 실패하면 «저장 성공» 으로 보고하지 않는다.

---

## 10. 작업 마무리와 다음 할 일 (Next-Action Hand-off)

1. **마무리 의무**: 요청이 끝나면 다음 할 일 후보를 제시하며 보고를 마친다 — 요청받지 않았어도 생략하지 않는다. 보고는 ① 완료·변경 요약 ② 검증 결과를 본문에, ③ 후보는 **본문**에, ④ 결정 항목은 덱 마무리 카드(7항)로 낸다 — 카드는 **결정만** 싣고 후보를 싣지 않는다. 카드가 없으면 ④도 본문에 5항 형식으로 적는다.
2. **후보는 이번 작업의 보완만**: 바꾼 파일·고친 절·돌린 검증에서 드러난 보완·개선이 후보이고, 판정은 «이 후보가 이번 세션에서 바꾼 것을 가리키는가?» 한 줄이다. 그 밖의 문제는 «발견 사항» 한 줄로만 적고, 등재를 지시받을 때 계획 파일에 넣는다.
   - **문서 동기화는 대상이 좁다 — 그 턴에, 모델이 읽는 문서만**(§8-3·§8-5) — 바뀐 경로·심볼·계약·설정 키·판·시험 이름을 인용한 문서를 같은 턴에 맞추고, 어느 문서인지 서지 않으면 바꾼 심볼을 인용하는 문서를 찾아 확인한다. 화면 모양·사용법·작업 이력처럼 모델의 판단을 바꾸지 않는 것은 문서에 쓰지 않는다. 없으면 «문서 동기화 없음» 한 줄.
   - 계획 파일에 이미 있는 항목은 빼고(못 읽으면 그 사실을 적는다), 후보가 없으면 **«다음 할 일 없음»**.
3. **다음 세션이 조사 없이 착수하게 인계**: 후보마다 무엇을·왜·어디서·어떻게 확인을 본문에 적는다(`제목`·`왜`·`착수 지점`·`검증`). 인계 글은 대화를 가리키지 않고 파일 경로·문서 절·심볼·관찰한 현상으로 쓴다. **후보는 카드로 옮기지 않는다** — 카드 스키마에 후보 칸(`items`·`preset`)이 없다(7항).
4. **결정 위임 경계 — 정해도 되는 값은 묻지 않고, 비가역 작업·외부 사실만 묻는다**:
   - **묻지 않고 정한다**: 공학·프로토콜 기본값, 드라이버·라이브러리 선택, 파일·디렉터리 편제, 브링업용 가상 사양. `잠정` 으로 표시하고 바꾸는 경로(빌드 플래그·설정 키·NVM·프로필)를 문서에 남긴다.
   - **묻는다**: ① 비가역 작업(대량 삭제·태그·force push·히스토리 재작성) ② 에이전트가 알 수 없는 외부 사실(실기 사양·현장 조건·법규·인증) ③ 범위·일정·중단/재개 ④ 동결된 계약·정본을 깨는 파괴적 개정.
   - **판단 기준은 «내가 정하면 되돌릴 수 있는가?»** — 되돌릴 수 있으면 정하고 기록하며, 불가역이거나 내가 모르는 사실이면 묻는다. «모르는 사실» 과 «정해도 되는 값» 을 혼동하지 않는다.
   - **디팩토 값 우선**: 공학 기본값·업계 통용 사양이면 디팩토 값을 정해 지금 적용하고 `디팩토(잠정)` 과 교체 경로를 남긴다 — «실측 대기» 로 작업을 멈추거나 ④로 올리지 않는다.
   - **잠정값은 옵션으로**: 조건에 따라 달라지는 값(지터·재시도·타임아웃·주기·디바운스·여유율)은 디팩토 기본값 + 사용자 옵션으로 만들고, 조정 경로는 ① 설정 파일 ② 장치 설정(NVM 등) ③ 화면 옵션 창 순이다 — ③이 없으면 그 창을 만드는 일을 후보로 등재하고, 값 하나에 소스 수정·재빌드를 요구하는 하드코딩을 금지한다.
   - **실측이 진짜 필요한 항목**: 보유 장비·공구 실물에 종속되어 공개 자료로 확정할 수 없는 것만 데이터 입력 그리드(§14)로 받는다 — 나머지는 디팩토 값으로 확정하고 수치 질문으로 대체하지 않는다.
5. **본문 형식 — 후보와 결정**: 후보는 번호를 붙여 한 줄에 하나씩 적고(본문 `① ② ③ ④`, 목록 `1)` `2)`) 한 줄은 `1) **제목** — 무엇을 · 착수 지점 · 검증 명령` 꼴로 쓴다 — `▶`·`★`·`→` 로 순위를 흉내 내지 않고 서술로만 드러내며, 하위 설명은 그 줄 아래 들여쓰기로 붙인다. 결정 항목은 카드가 없을 때만 `항목`·`내용`·`판단(에이전트)` 세 열의 표로 적고 `판단` 을 비우거나 «사용자 판단» 으로 미루지 않는다 — 확정 사항은 ①로 옮기고, 결정 항목이 없으면 «사용자 결정 필요 없음» 한 줄. 후보가 없으면 «다음 할 일 없음».
7. **덱 마무리 카드**: Deck 이 `deck.card`(도구 이름에 `deck`·`card`)를 내주면 **사람의 결정**(`decisions`)만 그 도구로 턴마다 한 번 내고 답을 기다리지 않는다 — 같은 결정을 본문에 되풀이하지 않는다.
   - 스키마에는 `decisions` 하나뿐이다 — 다음 할 일 후보(`items`·`title`·`why`·`start`·`verify`·`preset`)는 카드에 넣을 수 없고, 넣어 보내도 파서가 카드로 읽지 않는다. 후보는 본문이 진다(1항·3항·5항).
   - `decisions` 는 객관식 우선 — 셀 수 있으면 `options` 에 넣고 권장에 `recommended: true`, `recommendation` 에 판단과 근거를 한 줄. 열린 물음만 `options` 없이 낸다(5항).
   - **카드는 답을 기다리지 않는다**: 사람이 고르거나 적으면 `결정: <물음> → <답>` 한 문장으로 **다음 턴**에 온다. 모델은 계획 파일·예약 파일을 직접 쓰지 않는다.
   - 결정이 없으면 카드를 부르지 않는다 — 카드는 사람만 답할 수 있는 것(4항의 «묻는다» 넷)에만 내고, 그때는 본문 목록·«결정 필요» 표·결론 글 대신 카드를 쓴다.
   - 후보가 없으면 본문에 `다음 할 일 없음` — 카드와 무관하다.

---

## 11. 커밋 — 백업 지점 (Commit Discipline)

1. **커밋은 백업·되돌리기 지점이다**: 작업 단위를 깔끔하게 나누려고 커밋을 쪼개거나 미루지 않는다 — 한 커밋에 여러 주제·여러 세션의 변경·잡무가 섞여도 된다. «한 주제 = 한 커밋» 은 목표가 아니다.
2. **남기는 때는 프로젝트가 정한다**: 자동 커밋 기계(앱·훅·스크립트)가 있으면 그 단위를 따르고 에이전트는 커밋을 부르지 않는다 — 사람이 명시적으로 시킨 경우만 예외다. 기계가 없으면 사람이 고른 때나 세션이 끝날 때 한 번이면 충분하다.
3. **섞임은 문제가 아니다**: 다른 작업자의 변경·아직 검증하지 않은 변경이 함께 담겨도 그대로 둔다 — 커밋은 무엇이 어디서 왔는지를 가르는 장부가 아니라 되돌릴 지점이다. **비밀값·빌드 산출물·대용량 생성물**만 담지 않는다(그것은 백업이 아니라 사고다).
4. **검증 — 커밋이 검증을 대신하지 않는다**: 커밋을 «검증된 상태» 라 부르려면 변경 영역의 최소 검증을 실제로 돌린다 — 코드는 빌드 + 해당 시험, 문서는 서식·링크·`git diff --check`. 검증하지 않은 상태를 «검증됨» 으로 문서·보고에 쓰지 않는다.
5. **메시지**: 프로젝트가 형식을 정했으면 그것을 쓰고, 없으면 한 줄 요약이면 된다 — 형식·scope·본문 항목을 맞추려고 커밋을 미루지 않는다.
6. **히스토리는 사람 몫**: 히스토리 재작성·force push·태그·대량 삭제처럼 되돌릴 수 없는 git 작업은 사람이 시켰을 때만 한다. 커밋 하나에 무엇이 섞였는지는 사후에 고치지 않고 보고에 한 줄로 적는다.
7. **프로젝트 적용**: 프로젝트 가이드라인은 이 절을 되풀이하지 않고 고유 값(자동 커밋 단위·제외 대상·메시지 접두)만 적는다.

---

## 12. 빌드 산출물 격리 (Build Output Isolation)

1. **단일 루트**: 모든 빌드 산출물(`bin`·`obj`·중간 파일·생성물)은 프로젝트 루트의 단일 폴더(기본 `.bin/`) 아래에만 만든다 — 소스 옆에 `bin/`·`obj/`·`build/` 를 만들지 않는다.
2. **구조**: `<프로젝트>/<구성>/`(출력)·`obj/<프로젝트>/<구성>/`(중간)처럼 같은 루트 아래로 나누고, 출력 경로는 루트 공통 설정(`Directory.Build.props` 등) 한 곳에서 정한다.
3. **동기화·버전관리 제외**: 그 폴더는 `.gitignore` 와 동기화 클라이언트 제외 목록에 한 경로만 등록하고, 새 빌드 시스템도 이 폴더로 출력을 돌린다.
4. **예외**: 전역 패키지 캐시(NuGet `~/.nuget/packages`)·SDK·툴체인 경로는 대상이 아니지만 소스 트리 안으로 복제하지 않는다.
   - **잠금 파일·임시 짝은 추적하지 않는다**: `<파일>.lock`·`<파일>.<pid>.<guid>.tmp`·`*.save.tmp` 는 코드가 만드는 실행 상태라 지움이 미뤄지거나 교체 도중 죽으면 남아 `git status` 를 오염시킨다. 어느 폴더에서든 같은 이름을 막는 무늬(`*.lock`·`*.tmp`)나 상태 폴더를 통째로 빼는 한 줄(`.deck/*`)로 끝내고 — 둘 다 허용하며 같은 상태를 두 번 적지 않는다 — 확인은 `git check-ignore -v <파일>`.
5. **검증**: 새 프로젝트·빌드 스크립트를 추가했으면 빌드 뒤 `git status --short -uall` 과 폴더 검사로 단일 루트 밖에 산출물이 없음을 확인한다.
6. **WPF 마크업 컴파일 예외**: `BaseIntermediateOutputPath` 를 옮기면 XAML 마크업 컴파일이 만드는 `<프로젝트>_<랜덤>_wpftmp.csproj` 가 자기 이름으로 obj 경로를 잡아 부모의 `project.assets.json` 을 못 찾고 `NETSDK1004` 로 실패한다 — 이름에서 `_<랜덤>_wpftmp` 접미사를 떼어 부모와 같은 obj 경로를 쓰게 한다(예: 루트 `Directory.Build.props`). 검증은 WPF 프로젝트가 든 빌드 1회.

---

## 13. 검증 범위 — 필요한 것만 (Targeted Verification)

1. **전수 테스트 기본 금지**: 전체 빌드·전 테스트 스위트는 게이트 판정·릴리스·광범위 계약 변경처럼 근거가 있을 때만 돌린다.
2. **변경 영역 우선**: 단일 프로젝트 코드 → 그 프로젝트 빌드 + 해당 테스트 프로젝트 · 문서 전용 → `git diff --check` + 링크·절 번호 대조 · 여러 계층을 건드릴 때만 통합 게이트.
3. **게이트는 커밋 단위당 1회**: 같은 변경에서 반복 실행하지 않고, 실패해 고쳤으면 실패한 영역만 다시 본 뒤 마지막에 1회.
4. **기록**: 완료 보고에 ① 실행한 명령 ② 결과 ③ 실행하지 않은 검증과 이유를 적고, 실행하지 않은 것을 «전부 통과» 로 암시하지 않는다.
5. **비용 인지**: 범위를 좁히는 것은 품질을 낮추는 것이 아니라 같은 시간에 더 많이 검증하는 방법이다.

---

## 14. 실물 종속 값 입력 규격 (Data Input Grid)

1. **그리드를 만드는 조건**: 값이 보유 장비·공구·치공구·소모품 실물에 종속되어 공개 자료로 확정할 수 없을 때만 만든다(§10-4).
2. **표 모양**: 행 1개 = 실물 1개. 열은 `id`(바뀌지 않는 식별자)·`이름`·실측 열·`비고` 이고, 모든 행에 공통인 설정은 표 밖 단일 입력으로 둔다.
3. **값은 선택 행 한 곳에서 읽는다**: 계산·가공은 선택 행의 값만 쓰고 같은 값을 입력창·표·계산 코드에 복제하지 않는다. 선택·행 편집은 즉시 계산 입력에 반영한다.
4. **범위 조정은 말하고 남긴다**: 상·하한과 상호 제약을 코드에 두고 범위 밖 입력은 경계로 맞춘다. 조용히 자르지 말고 `조정 전 → 조정 후 (허용 범위)` 를 화면에 남기며 조정 순서는 주석으로 고정한다.
5. **저장은 전부 아니면 전무**: JSON 은 `{ "version": n, "rows": [...] }` 로 쓰고 행 `id` 를 유지한다. 빈 문서·JSON 오류·모르는 `version`·필수 열 누락·중복 `id` 는 파일 전체를 거부하고 기존 표를 그대로 두며 사유를 상태줄에 적는다. 저장 직전 내용은 `<파일>.bak` 1세대로 남기고, 쓸 수 없으면 `저장 폴더에 쓸 수 없습니다: <경로>` 로 알린다.
6. **선택이 없을 때**: 값을 바꾸지 않고, 마지막 값을 유지하면 유지한다고·계산을 끄면 껐다고 문구로 적는다.
7. **완료 조건(시험 3개)**: ① 편집 → 저장 → 새로 읽기 왕복에서 모든 열이 같다 ② 선택 행 변경·행 편집이 계산 입력에 즉시 반영된다 ③ 손상·중복 `id` 는 오류 문구를 남기고 기존 표를 유지한다.

---

## 15. 공통규칙과 프로젝트 종속 규칙의 분리 (Common Rule/Project Separation)

1. **파일 하나가 두 층 — 머리(사람) + 꼬리(코드)**: 머리에는 그 프로젝트에서만 참인 값을, 꼬리에는 이 공통규칙 전문을 그대로 싣는다. 머리는 사람과 에이전트가 쓰고 꼬리는 코드가 붙이고 갈아 끼운다 — 사람이 꼬리를 고쳐도 다음 병합에서 사라지고, 갱신은 요약·누락·창작 없이 텍스트 자르기·붙이기가 된다.

2. **경계 표식 — `BEGIN` 한 줄, 코드 펜스 밖, 줄 전체**:

   ```text
   <!-- COMMON_RULE:BEGIN version=vN -->
   …(이 공통규칙 전문이 그대로)…
   ```

   - `BEGIN` 이 버전(`version=vN`)을 싣고 줄 전체가 표식이어야 한다. **닫는 표식은 없다** — `BEGIN` 줄 앞까지가 머리, 그 줄부터 파일 끝까지가 꼬리다.
   - 병합은 코드 펜스 밖에서 처음 나온 `BEGIN` 줄을 찾아 그 앞을 머리로 남기고, 그 줄부터 파일 끝을 버린 뒤 정본 전문(표식 줄 + 본문)을 그대로 붙인다. 꼬리에 `BEGIN` 은 한 줄만 남는다.
   - 옛 표식 `BASE-GUIDELINE` 은 읽기만 한다(2026-10-31 개명) — 다음 병합이 새 이름으로 고쳐 쓴다.
   - **코드 펜스 안의 같은 문자열은 표식이 아니다** — 그래서 이 문서가 형식을 예시로 보여 줄 수 있다. 대신 이 문서의 펜스는 짝을 맞춘다(홀수로 열어 두면 표식 판정이 어긋난다).

3. **무엇이 머리로, 무엇이 꼬리로**: 이 프로젝트에서만 참인 값(프로세스명·실행 경로·전용 명령·시험 필터·장비 치수·적용 표·게이트 이름·설치 위치)은 머리, 모든 프로젝트에 참인 원칙(문서 서식·에셋·시각화·계산 검증·커밋·검증 범위·포커스·마우스)은 꼬리다. 판단은 한 줄이다 — **다른 프로젝트에 그대로 복사해도 참인가?** 참이면 꼬리, 아니면 머리. 머리에 공통규칙을 다시 쓰지 않고 `vN §N 「절 제목」` 한 줄로 인용한다(§3-6).

4. **버전 자리는 꼬리 표식 — 머리 첫 줄이 아니다**: 프로젝트 버전은 꼬리 시작 표식이 싣고, 코드는 코드 펜스 밖 첫 `BEGIN` 표식 하나만 읽는다(`CommonRule.ProjectVersion`). 에이전트는 머리 첫 줄을 버전 자리로 쓰지 않는다 — 정본을 고친 사람(또는 그 턴의 에이전트)이 **같은 편집에서** `vN` 을 `v(N+1)` 로 올린다. 숫자는 하나다 — 규정 신설·수정·삭제·오탈자 모두 1 올린다.
   - 정본(`COMMON_RULE.md`)의 첫 줄은 `BEGIN` 표식이다. 옛 정본이 `**Common Rule Version: vN**` 로 시작해도 첫 줄이면 읽는다(`CommonRuleVersion.Parse`).
   - 옛 표기 `Base Guideline Version` 과 옛 3자리 표기(`vX.Y.Z`)는 읽지 않는다 — 3자리는 미상이 되어 뱃지가 서고 병합이 `vN` 으로 고친다.
   - 꼬리 표식의 버전이 꼬리에 실린 공통규칙 버전이다 — 다르거나 표식이 없으면 옛 문서다(뱃지 → 7항). 병합은 머리에 사람이 읽는 표기가 있으면 그 값도 정본 버전으로 맞춘다(`CommonRuleVersion.Retarget`).

6. **거부 조건 — 하나라도 걸리면 아무것도 쓰지 않는다**: 파일이 없거나 비었음 · 읽거나 쓸 수 없음 · 정본 첫 줄이 `BEGIN` 표식이 아니거나 `version=vN` 을 못 읽음 · 머리가 비었거나 `## 1. 프로젝트 종속적 규칙` 절이 없음(이때는 머리 정리 세션으로 넘긴다). 꼬리 표식이 없는 것은 거부 사유가 아니다 — 옛 문서로 보고 7항의 전환을 한다. 거부할 때는 사유 한 줄만 보고하고 파일·`.bak` 을 건드리지 않는다.

7. **표식이 없는 옛 문서 — 한 번만 전환한다**: 코드 펜스 밖에 `BEGIN` 줄이 없고 머리에 `## 1. 프로젝트 종속적 규칙` 절이 있으면 파일 전체를 머리로 보고 정본을 이어 붙인다. 그 절이 없으면 6항의 머리 정리 세션으로 넘긴다. 전환은 사람이 뱃지를 눌러 한 번 실행하고 결과를 커밋 1건으로 남긴다(§11-2).

8. **꼬리 검사**: 갱신 뒤 꼬리(표식 줄 포함)는 정본과 줄 단위로 같아야 한다(줄바꿈 문자 차이는 허용). 다르면 병합이 실패한 것이므로 파일을 되돌리고 보고한다 — 사람이 꼬리에 손으로 덧붙인 문장은 다음 병합에서 사라지므로 프로젝트 사정은 머리에 적는다.

9. **템플릿**: 새 프로젝트는 `guidelines\templates\PROJECT-AGENTS.md`(머리 골격 + 표식)로 시작하고, 템플릿은 형식만 담는다 — 값을 채우는 일은 사람이 그 프로젝트에서 한다.

---

## 16. 적정 파일 크기 유지 (File Size Discipline)

1. **크기는 토큰으로 잰다 — 줄 수가 아니다**: 줄 수는 포맷에 종속된다(XAML·JSON 은 속성 하나가 한 줄이라 C# 대비 3~6배). 파일 크기는 토큰 추정으로 말하고, 추정식은 앱이 이미 쓰는 엔진 식(`TokenEstimate.Of`) 하나만 쓴다 — 두 번째 식은 화면마다 다른 숫자를 낳는다.
2. **재는 때는 파일이 바뀐 직후**: 엔진이 `edit`/`write` 로 바꾼 직후 디스크의 실제 파일을 다시 읽어 잰다 — 도구 결과가 아니라 결과물을 잰다. 읽기 도구는 재지 않고, 사람이 편집기로 저장한 자리를 잴지는 프로젝트가 정한다.
3. **알리는 곳은 사람과 모델 — 스트림 한 줄과 그 자리에서의 지시**: 임계를 넘으면 스트림에 한 줄(세션에 파일당 1회, 판정이 더 나빠지면 다시)을 남기고 그 줄이 뜬 자리에서 분할을 지시한다(steer). 턴이 돌지 않거나 steer 가 닿지 못하면 다음 턴 프롬프트에 `[파일 크기]` 블록으로 싣는다. 턴 끝 카드에 «분할» 후보를 덧붙이지 않고(§10-2 의 자리), 게이트는 쓰기를 거부하거나 커밋을 차단하지 않는다 — 알림과 지시까지가 몫이다.
4. **임계값은 설정으로 낸다**: 기본값(조금 큼 8,000 · 경고 15,000 · 분할 25,000 토큰 추정)은 잠정값이고 조정 경로는 ① 설정 파일 ② 화면 옵션 창 순이다(§10-4). 셋은 `ok < warn < split` 이고 서로 1,000 이상 벌어진다 — 화면은 저장 전에 막고 파일·인자로 들어온 값은 경계로 당긴다(§14-4).
5. **이미 넘은 파일은 지금 쪼개지 않는다**: 게이트는 새로 커지는 것을 막는 장치다 — 옛부터 길던 파일은 그 파일을 고칠 때 함께 나눈다(2026-11-01 사용자 결정). 게이트를 끄는 것으로 회피하지 않는다 — 끄면 신호가 사라지고 파일은 계속 커진다.
6. **측정 실패는 조용히 물러난다**: 없는 파일·바이너리·권한·잠금으로 읽지 못하면 아무 말도 하지 않는다 — 게이트의 실패가 작업을 멈추면 그것은 게이트가 아니라 장애다.

---

## 17. 세션 간 상태 인지와 쓰기 차례 (Cross-Session Awareness & Write Order)

1. **세 도구의 역할**: `deck.sessions` 는 읽기 전용 조회, `deck.wait` 는 쓰기 claim 이 풀릴 때까지의 대기, `deck.slot` 은 쓰기 차례다. 후행 세션이 둘 이상이면 `wait` 만으로는 같은 순간 깨어나 엔진 claim 에서 다시 경쟁하므로 차례가 필요하면 `slot` 이 먼저다. 도구가 없으면 이 절차는 성립하지 않는다 — 보고에 적고 사람에게 묻는다.
2. **`self` 는 첫 문장 `[세션]` 줄의 sessionId**: 서버는 자기 세션을 모른다 — 빠뜨리면 «내 세션» 표시·«슬롯 N번째»·닫을 때의 즉시 반납이 서지 않는다(프로세스가 끝나야 반납된다). `self` 없이 잡은 티켓은 `self` 없이 반납한다.
3. **쓰기 전 순서는 조회 → 차례 → 확인 → 쓰기 → 반납**: ① `deck.sessions`(`self`, 필요하면 `path`) ② 필요하면 `deck.slot` `acquire`(`self`·`note`·`paths`·`maxSeconds`) ③ `holding` 이면 `deck.wait`(`self`·`waitFor`) ④ 쓰기 ⑤ `release`. `queued` 면 쓰지 않고, `timeout` 은 자리를 잃은 것이 아니라 같은 인자로 이어서 기다린다. 쓰고 나면 바로 반납하고 잡은 채 턴을 끝내지 않는다 — 1번 티켓을 쥔 채 유휴가 옵션 값(기본 2분)을 넘으면 덱이 그 티켓을 큐 뒤로 옮긴다. 큐만 보려면 `action=status`. `workspace.write_conflict` 가 보유 세션 id 를 말하면 그 id 를 `deck.wait` 의 `waitFor` 로 넘겨 그 턴이 끝날 때까지 기다린다 — 세션 보드는 엔진이 쥔 claim 을 다 보지 못해 `free` 라고 답할 수 있다.
4. **`acquire` 의 `paths` 는 쓰려는 파일의 신고**: 아직 쓰지 않았어도 되고(최대 8개, 넘치면 앞의 것만), 주지 않으면 앞선 신고가 남고 빈 배열이면 지운다. `note`(한 줄 사유)를 실어 다른 세션이 무엇을 기다리는지 알게 한다.
5. **관측 경로와 신고 경로는 다르다**: `paths` 는 `edit`/`write` 를 관측한 경로(최근 8개, 셸로 고친 파일은 안 보인다)이고 `declaredPaths` 는 티켓의 신고다 — `path` 거르기는 둘을 함께 본다. 줄에는 `state`(`idle`·`running`·`waiting`·`writing`)·`topic`·`todo`·`heartbeat` 가 온다.
6. **기다릴 대상은 살아 있는 `writing` 줄 — 지목한 `running` 줄도 기다린다**: heartbeat 가 30초 넘게 낡은 줄은 `stale` 로 빠진다(앱은 10초마다 찍고, 슬롯 티켓의 죽은 소유자 판정은 `SlotLimits.StaleAfter`, 기본 10분). `self` 를 넘겨 자기 줄을 빼고 `waitFor` 로 특정 세션만 본다. «쓰기 중» 은 엔진이 claim 문장을 보내거나 파일 도구가 파일을 쥐는 동안에만 서므로 지목 없는 `running` 줄은 기다리지 않고, `waitFor` 로 지목한 `running` 줄은 그 턴이 끝날 때까지 기다린다. `waiting` 은 지목돼도 기다리지 않는다 — 서로 기다리는 고리가 된다.
7. **대기는 쓰기 차례의 한 칸 — 부르는 자리 셋**: `deck.wait` 는 부르는 동안 턴이 멈추므로(다른 줄도 못 읽는다) «혹시나» 로 미리 부르지 않는다. 부르는 자리는 ① 쓰기 차례의 한 칸(3항 ③) ② 사람이 «준비만 하고 기다려» 라고 했을 때 ③ 쓰기가 거부됐을 때다. `maxSeconds` 는 옵션 「세션 → 슬롯」 값이다 — `wait` 120·600(0 이면 한 번만), `slot` `acquire` 는 주지 않으면 0·상한 900. `free`·`timeout` 은 실패가 아니라 상태이고 `timeout` 은 같은 인자로 이어서 기다린다. 사람에게 알릴 시점은 프로젝트 규칙이 정하고, 정하지 않았으면 상한을 두 번 넘겼을 때 한 번 알린다.
8. **파일이 없거나 깨진 것은 오류가 아니다**: `sessions.json` 이 없거나 깨졌거나 판·필수 열·중복 sessionId 가 어긋나면 파일 전체를 거부하고 빈 목록과 사유(`note`)로 답한다. `slots.json` 을 못 읽은 사유도 `note` 에 싣는다 — «신고가 없다» 와 «못 읽었다» 를 같은 답으로 내지 않는다.
9. **«이미 열린 세션 주제» 는 `deck.sessions` 로 확인한다**: 후보를 내기 전에 `self` 를 넘겨 `topic`·`todo`·경로를 읽고, 같은 일이 보이면 후보를 올리지 않고 무엇이 겹쳤는지 한 줄 적는다(§10-2).

---

## 18. 한 폴더 동시성 — 레인 없음 (Single-Folder Concurrency)

1. **작업 자리는 워크스페이스 한 폴더**: 모든 세션은 프로젝트 루트 하나에서 돈다 — 워크트리·브랜치로 격리하는 레인과 그 도구(`deck.lane`·`deck.plan`·`deck.group`·`deck.lanes`)는 없다. «어느 워크트리에서 도나» 는 물음이 서지 않고, 세션 사이의 갈래는 브랜치가 아니라 **경로**다.
2. **동시성은 네 장치가 진다**: ① 파일 claim(`deck.claim`) — 쓰려는 경로를 신고해 겹치는 세션만 줄 세운다(서로소는 함께 간다) ② 빌드 차례(`deck.build`) — 산출물·이력을 쓰는 명령을 워크스페이스 하나로 직렬화한다 ③ 턴 끝 자동 커밋 — 되돌림 지점은 턴 하나다(§11-2) ④ 지시사항 수납함 — 아직 하지 않은 일은 글로 남겨 세션이 끊겨도 남는다(§10). 차례를 잡고 기다리는 순서는 §17 이 진다. 새 장치를 세우기 전에 이 넷으로 되는지 먼저 본다.
3. **경계는 파일이 나눈다**: 같은 파일을 만지는 요구는 한 세션 안에서 순서대로 처리하고(검증이 다르면 요구마다 모두 적는다), 다른 파일이면 세션을 나눈다. 한 파일을 두 세션이 고치는 일은 만들지 않는다 — 턴 끝 커밋의 지문이 파일 단위라 hunk 로 가를 수 없다.
4. **빌드 차례는 명령 하나에 한 번**: 빌드·시험·커밋처럼 산출물이나 이력을 쓰는 명령은 차례를 잡고(잡은 뒤에는 잔여 시험 호스트·덱이 띄운 앱 같은 잠금을 걷는다) 끝나면 반납한다. 읽기만 하는 명령(`--no-build` 시험·`git add`)은 묻지 않고, 한 절이라도 쓰면 묻는다 — 판정은 인용문이 아니라 실행되는 절의 머리를 본다. 상한을 두 배 넘겨 기다렸으면 티켓을 놓고 명령을 그대로 돌리되 그 사실을 한 줄 남긴다 — 조용히 규칙을 어기지 않는다.
5. **계획의 단위는 파일 묶음이다**: 레인 장부·레인 보드 칸은 없다 — 항목 하나는 «끝나면 빌드가 green 인 파일 2~4개 묶음» 이고, 같은 파일을 만지는 요구는 한 항목에 모으며, 선행은 순서로 적는다(§8-2). 계획의 자리(계획 파일·지시사항 수납함)는 프로젝트가 정한다(§1-2).
6. **레인 기계를 다시 세우지 않는다**: 착지·`git merge --ff-only`·워크트리 정리·충돌 해소 세션은 이 계약과 함께 없어졌다. 브랜치나 워크트리를 만드는 일은 사람이 시켰을 때만 하고, 세션이 스스로 격리하지 않는다 — 합치기가 필요하면 트렁크에서 그대로 커밋한다.
7. **상태 파일은 실행 기록이다**: claim·차례·턴 저널 같은 실행 상태는 앱이 사는 동안 계속 바뀌므로 저장소 색인에서 빼고 커밋에 섞지 않는다(§12-4).

---

## 19. 웹 조사와 브라우저 정리 (Web Research & Browser Cleanup)

1. **조사는 가벼운 도구부터**: 검색은 검색 도구로, 정적 문서·API·원문은 `web_fetch` 로 끝낸다. 브라우저(`browser_open`·`browser_read`·`browser_act`)는 JS 로 그려지는 문서·로그인·클릭·폼·스크린샷이 필요할 때만 연다 — 브라우저는 프로세스를 띄우므로 «일단 열어 보기» 로 쓰지 않는다.
2. **연 탭은 같은 턴에서 닫는다**: 다 쓴 탭은 브라우저 열기 도구의 `close` 로 닫고, 탭 목록을 읽어 «열린 탭 없음» 을 확인한다 — 턴을 끝낼 때 남은 탭은 실패다.
3. **탭을 닫아도 브라우저 프로세스는 남는다 — 그것까지 닫는다**: 탭을 다 닫은 뒤에도 에이전트가 띄운 브라우저 프로세스가 살아 있으면 같은 턴에서 닫는다. 프로세스 이름만 보고 닫지 않는다 — 사람이 쓰는 브라우저와 실행 파일이 같으므로 **전용 프로필(사용자 데이터 폴더)로 갈라** 에이전트 몫만 닫고, 사람의 브라우저·탭은 건드리지 않는다.
4. **닫았는지 확인하고 보고한다**: 보고에 «브라우저 정리: 탭 0개 · 프로세스 0개» 처럼 한 줄로 남긴다 — «알아서 정리되겠지» 로 넘기지 않는다.
5. **도구가 없으면 그 사실을 적는다**: 브라우저·검색 도구가 없는 세션이면 못 연 것을 «조사했다» 로 쓰지 않고, 확인한 경로와 확인하지 못한 것을 함께 적는다.

---

## 20. 테스트 설계와 수명 (Test Design & Lifespan)

1. **재는 것은 계약뿐**: 공개 경계·불변식·관찰 가능한 결과만 잰다. 내부 함수·호출 순서·private 상태·캐시 내부를 재지 않는다 — 판정은 «이름을 바꾸고 내부를 재배치해도 이 시험이 살아남는가».
2. **가장 싼 층에서 먼저**: 단위(in-process) → 통합 → 게이트 순으로 내려가고, 위층은 아래층으로 표현할 수 없을 때만 쓰며 근거 한 줄을 남긴다.
3. **새로 쓰기보다 확장**: 같은 경로를 덮는 시험이 이미 있으면 새 시험을 만들지 않고 그 시험에 케이스를 더한다(파라미터화).
4. **결정성**: 시간·난수·네트워크·전역 상태에 직접 기대지 않는다 — 주입한다.
5. **계측은 시험 본문 밖**: 시험은 단언만 한다. 실패 흔적은 하네스가 실패할 때에만 남기고, 소요 시간·재시도·깜빡임(flaky) 같은 통계는 실행 계층이 센다 — 같은 수치를 두 번 세지 않는다.
6. **수명과 삭제**: 다른 시험이 같은 실패를 잡으면 병합하고, 구현 세부만 재면 경계로 다시 쓰거나 지우며, flaky 는 재시도로 통과시키지 않고 격리한 뒤 고치거나 지운다 — 삭제도 작업이다.
7. **예산은 시간**: 매 턴 실행·전체 스위트·단일 시험의 시간 상한과 느린 층 비중 상한은 프로젝트 머리가 정한다(§13·§16 과 같은 자리 — §13 은 «무엇을 돌릴까», 이 절은 «어떻게 쓰고 유지할까»).
8. **관찰**: 개수가 아니라 실행 시간·첫 실행 green 비율·같은 시험 재수정 횟수·flaky 수를 본다.
