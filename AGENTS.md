# ioSender — Grbl/GrblHAL GCode 송신기

Grbl/GrblHAL CNC 컨트롤러로 GCode를 전송하는 C# WPF 데스크톱 애플리케이션.

---

## 에이전트 코딩 원칙 (최우선 행동강령)

> 모든 AI 코딩 에이전트는 작업 시작 전 이 섹션을 필독하고 무조건 준수해야 한다.
> 이 원칙들은 DeepSeek 등 컨텍스트 윈도우 제약이 있는 LLM의 생산성을 극대화하기 위해 설계되었다.

### 파일 크기 — 절대 원칙

| 규칙 | 기준 | 근거 |
|------|------|------|
| **한 파일 최대 500줄** | 위반 시 경고, 650줄 초과 금지 | DeepSeek 컨텍스트에서 여러 파일 동시 로드 가능 |
| **한 public 클래스 = 한 파일** | partial·중첩 클래스 지양 | 에이전트가 파일명만으로 책임 파악 |
| **메서드 50줄 이하** | 초과 시 private 메서드로 분할 | 단일 책임 + 테스트 용이 |

### 의존성 — 컴파일러보다 엄격하게

| 규칙 | 근거 |
|------|------|
| **모든 서비스는 인터페이스로만 소비** (`IXxx` → 생성자 주입) | NSubstitute 모의 생성 가능, 구현 교체 용이 |
| **정적 싱글톤 절대 금지** (`Comms.com`, `GrblSettings.xxx` 등) | DI 컨테이너가 수명주기 관리 |
| **`Microsoft.Extensions.DependencyInjection` 사용** | 업계 표준 DI |
| **`EventUtils.DoEvents()` 완전 금지** | 재진입 버그 원인, async/await으로 대체 |

### 플랫폼 의존성 격리

| 계층 | TFM | 허용 의존성 |
|------|-----|------------|
| `ioSender.Core` | `net9.0` | **순수 .NET만** (WPF·WinForms·System.Drawing 금지) |
| `ioSender.Infrastructure` | `net9.0` | System.IO.Ports, System.Net.Sockets |
| `ioSender.UI` | `net9.0-windows` | CommunityToolkit.Mvvm |
| `ioSender.App` | `net9.0-windows` | WPF Views + Generic Host |

### WPF / MVVM

| 규칙 | 근거 |
|------|------|
| **코드비하인드는 `InitializeComponent()`만** (15줄 이하) | ViewModel이 모든 로직 소유 |
| **`CommunityToolkit.Mvvm` 필수 사용** | `[ObservableProperty]`, `[RelayCommand]` 소스 제너레이터 |
| **XAML 바인딩만 사용** (`{Binding ...}`) | 코드비하인드에서 컨트롤 참조 금지 |
| **ViewModel은 생성자 주입으로 모든 의존성 획득** | `new` 키워드로 ViewModel 생성 금지 |

### 테스트 — 필수

| 규칙 | 근거 |
|------|------|
| **모든 public 메서드에 단위 테스트 작성** | xUnit + NSubstitute + FluentAssertions |
| **비즈니스 로직 수정 시 테스트 먼저 작성** (Red → Green) | 회귀 방지 |
| `dotnet test` 통과 후에만 작업 완료 | CI 파이프라인 |

### 에이전트 작업 흐름

```
1. IXxx.cs 인터페이스 읽어 계약 파악    (작은 파일, 즉시 이해 가능)
2. 실패하는 테스트 작성 (Red)            (기대 동작 명시)
3. Xxx.cs 구현체 작성/수정 (Green)       (파일이 500줄 넘으면 분할 신호)
4. dotnet build → 오류 0 확인
5. dotnet test  → 전량 통과 확인
6. 변경된 파일만 diff 검토
```

### 금지 패턴

- ❌ `public static class` + 전역 상태 (Diagnostics, MessageBoxBridge 제외 — 인프라스트럭처)
- ❌ `new`로 서비스 직접 생성 (예: `new GrblProtocol()`)
- ❌ `Dispatcher.Invoke` / `DoEvents()` 블로킹 호출
- ❌ 코드비하인드에 비즈니스 로직 작성
- ❌ 500줄 넘는 파일 신규 생성 (기존 파일 분할 시 500줄 이하 목표)

### 네이밍

- 네임스페이스: `ioSender.Core.GCode`, `ioSender.Infrastructure`, `ioSender.UI.ViewModels`, `ioSender.App.Views`
- 인터페이스: `IXxx` (예: `IGCodeParser`, `IGrblProtocol`)
- 구현체: `Xxx` (예: `GCodeParser`, `GrblProtocol`)
- ViewModel: `XxxViewModel` (예: `JobViewModel`)
- View: `XxxView` (예: `JobView`)

---

## 프로젝트

- **스택**: C# / .NET 9.0, WPF (Windows 전용)
- **새 솔루션**: `ioSender.slnx` (6개 프로젝트, 재작성 완료)
- **구 솔루션**: `ioSender/ioSender.slnx` (10개 프로젝트, 레거시)
- **소스**: https://github.com/terjeio/ioSender

## 명령어

```bash
# 새 솔루션 빌드
dotnet build ioSender.slnx

# 새 솔루션 테스트 실행 (단위 테스트)
dotnet test ioSender.Core.Tests

# 구 메인 솔루션 빌드 (레거시)
dotnet build ioSender/ioSender.slnx

# 구 메인 앱 실행
dotnet run --project ioSender/ioSender/ioSender.csproj
```

## 새 아키텍처 (v3.0)

```
ioSender.slnx                      # 새 솔루션
├── ioSender.Core/                 # 순수 비즈니스 로직 (net9.0)
│   ├── GCode/                     # Enums, Data, Tokens(36종), Parsing
│   ├── Grbl/                      # 프로토콜, 설정, 상태파싱
│   ├── Expressions/               # NGCExpr 분할 구현
│   ├── Communication/             # ICommunicationStream 인터페이스
│   ├── Machine/                   # IMachineState + MachineState
│   ├── Job/                       # IJobRunner
│   └── Diagnostics/               # IDiagnosticsService
├── ioSender.Infrastructure/       # 통신 구현체 (net9.0)
│   ├── SerialCommunicationStream.cs
│   ├── TelnetCommunicationStream.cs
│   ├── WebSocketCommunicationStream.cs
│   ├── StreamFactory.cs
│   └── CommunicationService.cs    # Comms.com 대체
├── ioSender.UI/                   # ViewModels (net9.0-windows)
│   ├── ViewModels/                # Main, Connection, Status, Jog, Job, MDI, Settings
│   └── Converters/
├── ioSender.App/                  # WPF Views + DI Host (WinExe)
│   ├── Views/                     # MainWindow, ConnectionView, StatusView, ...
│   ├── App.xaml(.cs)              # Generic Host 구성
│   └── appsettings.json
└── ioSender.Core.Tests/           # 단위 테스트 (93+ tests)
```

### 의존성 그래프

```
ioSender.App ──────── ioSender.UI ──────── ioSender.Core
    │                      │                      │
    └──────────────────────┼── ioSender.Infrastructure
                           │         │
                           └─────────┘
```

## 구 아키텍처 (v2.0, 레거시)

```
ioSender/                         # 구 메인 솔루션 루트
├── ioSender.slnx
├── ioSender/                     # 메인 WPF 앱 (WinExe)
├── CNC Core/                     # 코어 라이브러리 (비대 파일 다수)
├── CNC Controls/                 # 공통 UI 컨트롤
├── CNC GCodeViewer/              # 3D GCode 뷰어
├── ... (10개 프로젝트)
```

## 규칙

- **라이선스**: BSD 3-clause — 수정 시 저작권 헤더를 유지해야 함
- **파일 헤더**: 모든 소스 파일은 `/* Name.cs - part of ioSender Core library * vX.XX / YYYY-MM-DD / Io Engineering (Terje Io) */`로 시작하며 BSD 라이선스 블록이 뒤따름
- **네이밍**: 타입/메서드는 PascalCase, private 필드는 `_` 접두어
- **조건부 컴파일**: `USEWEBSOCKET`, `ADD_CAMERA`, `RESPONSELOG` (Debug 전용, 구 프로젝트만)
- **지역화**: `Locale/` 디렉터리의 리소스 파일, 기본 문화권 `ko-KR`
- **에러 처리 인프라**:
  - `IDiagnosticsService.FatalError(title, ex, message)` — 치명적 예외 처리
  - `IMessageBoxService` — MessageBox 추상화 (테스트 시 모의 가능)

## 참고

- 저장소 루트의 `changelog.md`가 버전을 추적하며, 최신 릴리스: 2.0.47
- `docs/architecture-redesign.md` — v3.0 전체 재설계 문서
- 새 아키텍처로의 마이그레이션은 점진적 진행 중
