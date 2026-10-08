# GrblPilot — 에이전트 친화적 아키텍처 재설계

> **목표**: DeepSeek 등 AI 코딩 에이전트가 이해·수정·테스트하기 쉬운 구조로 전면 재작성.
> **전략**: CNC Core 완전 재작성 → UI 레이어를 새 코어에 점진적 연결.
> **스택**: .NET 10 (LTS), WPF, CommunityToolkit.Mvvm, Microsoft.Extensions.DI, xUnit + NSubstitute.

> **⚠️ 2026-10-05 갱신 — UI 헤드를 WPF(.NET 10)로 전환 결정**: 위 "Avalonia 단일 헤드" 결정을
> **번복**한다. 최신 .NET WPF로 전환하며 Avalonia 헤드(`GrblPilot.Avalonia.App`)는 이식 완료 후
> 삭제하고 **크로스플랫폼 실행은 포기**한다. UI 실기 검증은 **in-process UI 하네스**(`AutomationId` +
> `AutomationPeer`, 창은 `ShowActivated=false`로 띄운다)로 한다 — FlaUI는 채택하지 않았다(오프스크린
> 의존·프로세스 경계). **UI 외형 판정은 비전 모델로 한다**: 픽셀 계수는 "그려졌나"까지만 답한다(`AGENTS.md`).
> `GrblPilot.Core`/`Infrastructure`/`UI`는 계속 UI 프레임워크 무의존으로 유지된다(UI만 `net10.0`).
> 설계·API 매핑·테스트 전략·단계별 계획은 **`docs/wpf-migration-design.md`**,
> 파일별 작업 목록은 **`docs/wpf-migration-file-map.md`** 참조.

> **2026-10-02 (역사 기록)**: 재설계 초기에는 WPF(`ioSender.App`)와 Avalonia 헤드를 병행했으나
> Avalonia 단일 헤드로 전환했고, WPF 헤드와 FlaUI 기반 `ioSender.UITests`를 삭제했다.
> 그 근거는 위 2026-10-05 결정으로 번복된다. 조치 배경은 `docs/avalonia-app-review.md` 참조.

---

## 1. 설계 원칙 — "에이전트 퍼스트"

### 1.1 파일 크기

| 기준 | 값 | 이유 |
|------|-----|------|
| 파일 최대 | **500줄** | DeepSeek 컨텍스트 윈도우에서 여러 파일을 동시에 로드 가능 |
| 권장 | **200~300줄** | 한 화면에서 전체 파악 가능 |
| 메서드 최대 | **50줄** | 단일 책임, 테스트 용이 |

### 1.2 관심사 분리

- **한 파일 = 한 public 클래스** (partial 제거, 중첩 클래스 지양)
- **인터페이스와 구현 분리**: `IXxx.cs` + `Xxx.cs` 각각 독립 파일
- **데이터 타입과 로직 분리**: DTO/POCO는 순수 데이터, 서비스는 로직만
- **플랫폼 의존성 분리**: UI(WPF), 통신(IO), 비즈니스 로직은 서로 다른 프로젝트

### 1.3 의존성

- **DI 전면 도입**: `Microsoft.Extensions.DependencyInjection`
- **정적 싱글톤 금지**: `Comms.com`, `GrblSettings.xxx` 등 제거
- **인터페이스 기반**: 모든 서비스는 인터페이스로 소비

### 1.4 테스트 가능성

- **모든 public 메서드**는 단위 테스트 대상
- **통신/IO는 인터페이스 뒤에 숨겨** NSubstitute로 모의 가능
- **순수 함수 지향**: 같은 입력 → 같은 출력

---

## 2. 솔루션 구조

```
ioSenderMod/
├── GrblPilot.Core/                    # 순수 비즈니스 로직 (.NET 9, WPF/WinForms 의존성 없음)
│   ├── GrblPilot.Core.csproj
│   ├── GCode/                        # GCode 도메인
│   ├── Grbl/                         # Grbl 프로토콜
│   ├── Communication/                # 통신 추상화 (인터페이스만)
│   ├── Machine/                      # 머신 상태 모델
│   ├── Job/                          # 작업 관리
│   ├── Expressions/                  # NGC 표현식 평가기
│   └── Diagnostics/                  # 진단/로깅
│
├── GrblPilot.Core.Tests/              # 단위 테스트
│   ├── GrblPilot.Core.Tests.csproj
│   ├── GCode/
│   ├── Grbl/
│   ├── Communication/
│   ├── Machine/
│   ├── Job/
│   └── Expressions/
│
├── GrblPilot.Infrastructure/          # 통신 구현체 (Serial/TCP/WS)
│   ├── GrblPilot.Infrastructure.csproj
│   ├── SerialPort/
│   ├── Telnet/
│   └── WebSocket/
│
├── GrblPilot.UI/                      # WPF ViewModels + Converters (View 없음)
│   ├── GrblPilot.UI.csproj
│   ├── ViewModels/
│   └── Converters/
│
├── ioSender.App/                     # WPF Views + App 진입점
│   ├── ioSender.App.csproj
│   ├── Views/
│   └── App.xaml
│
└── ioSender.sln
```

### 2.1 프로젝트 의존성 그래프

```
ioSender.App ──────── GrblPilot.UI ──────── GrblPilot.Core
    │                      │                      │
    │                      └── GrblPilot.Infrastructure
    │                                 │
    └─────────────────────────────────┘
```

- `GrblPilot.Core`: 어떤 UI/통신 프레임워크에도 의존하지 않음 (pure .NET 9, `net9.0` TFM)
- `GrblPilot.Infrastructure`: `GrblPilot.Core` + `System.IO.Ports` + TCP/WS 라이브러리
- `GrblPilot.UI`: `GrblPilot.Core` + `CommunityToolkit.Mvvm`
- `ioSender.App`: `GrblPilot.UI` + `GrblPilot.Infrastructure` + WPF

---

## 3. 네임스페이스 & 폴더 구조 (상세)

### 3.1 `GrblPilot.Core` — 순수 비즈니스 로직

```
GrblPilot.Core/
├── GCode/
│   ├── Tokens/
│   │   ├── GCodeToken.cs                  # abstract 베이스 클래스
│   │   ├── GCLinearMotion.cs              # G0, G1
│   │   ├── GCArc.cs                       # G2, G3
│   │   ├── GCCubicSpline.cs              # G5
│   │   ├── GCQuadraticSpline.cs          # G5.1
│   │   ├── GCPlane.cs                     # G17, G18, G19
│   │   ├── GCDistanceMode.cs             # G90, G91
│   │   ├── GCFeedRate.cs                 # G93, G94, G95
│   │   ├── GCUnits.cs                    # G20, G21
│   │   ├── GCCoordinateSystem.cs         # G54-G59
│   │   ├── GCSpindleState.cs             # M3, M4, M5
│   │   ├── GCCoolantState.cs             # M7, M8, M9
│   │   ├── GCToolChange.cs               # M6, T
│   │   ├── GCCannedCycle.cs              # G73, G81-G89 베이스
│   │   ├── GCStop.cs                     # M0, M1, M2, M30
│   │   ├── GCProgramFlow.cs              # O, M98, M99
│   │   ├── GCUserCommand.cs              # 사용자 정의 M-code
│   │   └── GCComment.cs                  # 주석
│   ├── Enums/
│   │   ├── MotionMode.cs                 # 모든 G-code 모션 모드
│   │   ├── AxisFlags.cs                  # 축 비트 플래그
│   │   ├── IJKFlags.cs
│   │   ├── Plane.cs
│   │   ├── DistanceMode.cs
│   │   ├── FeedRateMode.cs
│   │   ├── SpindleState.cs
│   │   ├── CoolantState.cs
│   │   ├── Units.cs
│   │   ├── ToolLengthOffset.cs
│   │   └── Commands.cs                   # G/M code 식별자 enum
│   ├── Parsing/
│   │   ├── IGCodeParser.cs               # 파서 인터페이스
│   │   ├── GCodeParser.cs                # 파서 오케스트레이터 (≤300줄)
│   │   ├── GCodeTokenizer.cs             # 텍스트 → 원시 토큰 (≤300줄)
│   │   ├── GCodeModalState.cs            # 모달 그룹 상태 관리 (≤200줄)
│   │   ├── GCodeValidator.cs             # 블록 유효성 검사 (≤200줄)
│   │   └── GCodeWordFlags.cs             # Word 플래그 / GCValues
│   ├── Data/
│   │   ├── AxisSetting.cs
│   │   ├── AxisOffset.cs
│   │   └── Point6D.cs
│   └── GCodeUtils.cs                     # 유틸리티 (StripSpaces 등)
│
├── Expressions/
│   ├── INGCExpressionEvaluator.cs        # 표현식 평가기 인터페이스
│   ├── NGCExpressionEvaluator.cs          # 메인 평가기
│   ├── NGCExprTokenizer.cs               # 어휘 분석
│   ├── NGCExprParser.cs                  # 구문 분석 → AST
│   ├── NGCExprAst.cs                     # AST 노드 타입
│   └── NGCExprBuiltins.cs                # 내장 함수 (SIN, COS 등)
│
├── Grbl/
│   ├── IGrblProtocol.cs                  # Grbl 명령/질의 인터페이스
│   ├── GrblProtocol.cs                   # 구현 (상태 머신 없음, 순수 명령 빌드)
│   ├── GrblFirmwareInfo.cs               # $I / $I+ 응답 파싱 (≤300줄)
│   ├── GrblFirmwareOptions.cs            # [OPT] / [NEWOPT] 파싱 (≤200줄)
│   ├── GrblSettings.cs                   # 설정 저장소 (인스턴스, ObservableCollection)
│   ├── GrblSettingDetail.cs              # 개별 설정 모델
│   ├── GrblSettingSerializer.cs          # 설정 Export/Import
│   ├── GrblStateReport.cs                # <?> 상태 보고 파싱 결과
│   ├── GrblStateParser.cs                # <...|...> 파서
│   ├── GrblAlarmCodes.cs                 # 알람 코드
│   ├── GrblErrorCodes.cs                 # 에러 코드
│   ├── GrblRealTimeCommands.cs           # ?, !, ~, 0x18 등 실시간 명령
│   ├── GrblLegacy.cs                     # 레거시 명령 변환
│   └── GrblConstants.cs                  # 상수
│
├── Communication/
│   ├── ICommunicationStream.cs           # 통신 스트림 인터페이스 (StreamComms 대체)
│   ├── IStreamFactory.cs                 # 스트림 생성 팩토리
│   ├── ICommunicationService.cs          # 상위 레벨 통신 서비스
│   └── CommunicationEnums.cs             # StreamType, ResetMode, CommandState
│
├── Machine/
│   ├── IMachineState.cs                  # 머신 상태 인터페이스
│   ├── MachineState.cs                   # 구현
│   ├── CoordinateSystem.cs               # 좌표계 (G54-G59, G28, G30, G92)
│   ├── ToolOffset.cs                     # 공구 오프셋
│   └── ToolTable.cs                      # 공구 테이블
│
├── Job/
│   ├── IGCodeJob.cs                      # 작업 인터페이스
│   ├── GCodeJob.cs                       # 구현
│   ├── GCodeFile.cs                      # 파일 로딩/저장
│   ├── GCodeBlock.cs                     # 단일 GCode 라인
│   ├── IJobRunner.cs                     # 작업 실행기 인터페이스
│   ├── JobRunner.cs                      # FSM 기반 스트리밍
│   └── JobTimer.cs                       # 경과 시간 측정
│
├── Emulation/
│   ├── IGCodeEmulator.cs                 # 에뮬레이터 인터페이스
│   ├── GCodeEmulator.cs                  # 토큰 → 3D 좌표 변환
│   └── ProgramLimits.cs                  # 프로그램 한계 계산
│
├── Diagnostics/
│   ├── IDiagnosticsService.cs
│   ├── DiagnosticsService.cs
│   ├── IMessageBoxService.cs             # MessageBox 추상화
│   └── MessageBoxService.cs
│
└── Extensions/
    └── ServiceCollectionExtensions.cs    # AddGrblPilotCore() DI 등록
```

### 3.2 `GrblPilot.Infrastructure` — 통신 구현

```
GrblPilot.Infrastructure/
├── SerialPort/
│   └── SerialCommunicationStream.cs
├── Telnet/
│   └── TelnetCommunicationStream.cs
├── WebSocket/
│   └── WebSocketCommunicationStream.cs
├── StreamFactory.cs                      # IStreamFactory 구현
├── CommunicationService.cs              # ICommunicationService 구현
└── Extensions/
    └── ServiceCollectionExtensions.cs    # AddGrblPilotInfrastructure()
```

### 3.3 `GrblPilot.UI` — ViewModel

```
GrblPilot.UI/
├── ViewModels/
│   ├── MainViewModel.cs                  # 메인 윈도우 ViewModel
│   ├── ConnectionViewModel.cs            # 연결 관리
│   ├── StatusViewModel.cs                # 상태 표시줄
│   ├── JogViewModel.cs                   # 조그 제어
│   ├── JobViewModel.cs                   # 작업 뷰
│   ├── MDIViewModel.cs                   # MDI 입력
│   ├── SettingsViewModel.cs              # Grbl 설정
│   ├── OffsetsViewModel.cs              # 좌표계 오프셋
│   ├── ToolsViewModel.cs                 # 공구 관리
│   ├── ProbingViewModel.cs              # 프로빙
│   └── GCodeViewerViewModel.cs          # 3D 뷰어
├── Converters/
│   └── ValueConverters.cs                # WPF 값 변환기
└── Extensions/
    └── ServiceCollectionExtensions.cs    # AddGrblPilotUI()
```

### 3.4 `ioSender.App` — WPF Views

```
ioSender.App/
├── Views/
│   ├── MainWindow.xaml(.cs)
│   ├── ConnectionView.xaml(.cs)
│   ├── StatusBarView.xaml(.cs)
│   ├── JogControlView.xaml(.cs)
│   ├── JobControlView.xaml(.cs)
│   ├── MDIView.xaml(.cs)
│   ├── SettingsView.xaml(.cs)
│   ├── OffsetsView.xaml(.cs)
│   ├── ToolsView.xaml(.cs)
│   └── GCodeViewer3D.xaml(.cs)
├── Controls/                             # 재사용 가능 커스텀 컨트롤
│   ├── DROControl.xaml(.cs)
│   ├── SignalIndicator.xaml(.cs)
│   └── ...
├── Themes/
│   └── ...
├── App.xaml(.cs)
├── appsettings.json
└── Host.cs                               # Generic Host 구성
```

---

## 4. 핵심 인터페이스 설계

### 4.1 `ICommunicationStream` — 통신 추상화

```csharp
// GrblPilot.Core/Communication/ICommunicationStream.cs
namespace GrblPilot.Core.Communication;

public enum StreamType { Serial, Telnet, WebSocket }
public enum CommandState { AwaitAck, DataReceived, ACK, NAK }

public interface ICommunicationStream : IDisposable
{
    bool IsOpen { get; }
    int OutCount { get; }
    StreamType Type { get; }
    CommandState State { get; set; }

    // 동기 저수준 I/O (하드웨어 제어용)
    int ReadByte();
    void WriteByte(byte data);
    void WriteBytes(byte[] bytes, int length);

    // 고수준 명령
    void WriteCommand(string command);
    void PurgeQueue();

    // 이벤트
    event EventHandler<string> DataReceived;
}
```

> `EventUtils.DoEvents()`는 제거. `AwaitAck()` 동기 대기도 모두 `async`/`Task`로 전환.

### 4.2 `IGrblProtocol` — Grbl 명령 프로토콜

> **2026-10-09 갱신 — 이 인터페이스는 중립 `GrblPilot.Core.Protocol.IControllerProtocol` 로 승격되었다.**
> Grbl 어휘(실시간 바이트, `$` 명령, `GrblStateReport`)는 `GrblProtocol` 내부로 들어가고, 소비자는 의미
> 단위 메서드(조그·워크제로·스핀들/쿨런트·오버라이드 스텝·워크오프셋)와 중립 상태(`ControllerState`)만
> 본다. 아래 본문은 설계 당시의 기록이다.

```csharp
// GrblPilot.Core/Grbl/IGrblProtocol.cs
namespace GrblPilot.Core.Grbl;

public interface IGrblProtocol
{
    // 펌웨어 정보
    Task<GrblFirmwareInfo> GetFirmwareInfoAsync(CancellationToken ct = default);

    // 설정
    Task<GrblSettings> LoadSettingsAsync(CancellationToken ct = default);
    Task SaveSettingAsync(int index, double value, CancellationToken ct = default);

    // 실시간 명령
    Task SendRealTimeCommandAsync(byte command, CancellationToken ct = default);
    Task SoftResetAsync(CancellationToken ct = default);
    Task FeedHoldAsync(CancellationToken ct = default);
    Task CycleStartAsync(CancellationToken ct = default);
    Task StatusReportAsync(CancellationToken ct = default);

    // GCode 전송
    Task SendLineAsync(string line, CancellationToken ct = default);
    Task<string> SendAndWaitAsync(string command, CancellationToken ct = default);
}
```

### 4.3 `IMachineState` — 머신 상태

```csharp
// GrblPilot.Core/Machine/IMachineState.cs
namespace GrblPilot.Core.Machine;

public interface IMachineState
{
    // 좌표
    Point6D MachinePosition { get; }
    Point6D WorkPosition { get; }
    CoordinateSystem ActiveCoordinateSystem { get; }
    IReadOnlyList<CoordinateSystem> CoordinateSystems { get; }

    // 모달 상태
    MotionMode MotionMode { get; }
    DistanceMode DistanceMode { get; }
    FeedRateMode FeedRateMode { get; }
    Plane Plane { get; }
    IJKMode IJKMode { get; }
    Units Units { get; }
    SpindleState SpindleState { get; }
    CoolantState CoolantState { get; }

    // 오프셋 / 스케일
    Point6D GetG92Offset();
    Point6D GetToolOffset();
    Point6D GetScaleFactors();
    double GetRotation();

    // 상태 변경
    void SetCoordinateSystem(int index);
    void SetG92Offset(Point6D offset);
    void SetToolOffset(Point6D offset);
    void SetScaleFactors(Point6D scale);
    void Reset();
}
```

### 4.4 `IGCodeParser` — GCode 파싱

```csharp
// GrblPilot.Core/GCode/Parsing/IGCodeParser.cs
namespace GrblPilot.Core.GCode.Parsing;

public interface IGCodeParser
{
    ParseResult ParseBlock(string line);
    void Reset();
    IMachineState MachineState { get; set; }
}

public class ParseResult
{
    public bool Success { get; init; }
    public IReadOnlyList<GCodeToken> Tokens { get; init; }
    public bool IsComment { get; init; }
    public string ErrorMessage { get; init; }
}
```

### 4.5 `IJobRunner` — 작업 실행기

```csharp
// GrblPilot.Core/Job/IJobRunner.cs
namespace GrblPilot.Core.Job;

public enum JobState { Idle, Running, Paused, AwaitingToolChange, Completed, Error }

public interface IJobRunner
{
    JobState State { get; }
    IGCodeJob Job { get; }
    int CurrentLine { get; }

    Task LoadFileAsync(string path, CancellationToken ct = default);
    Task StartAsync(CancellationToken ct = default);
    Task PauseAsync(CancellationToken ct = default);
    Task ResumeAsync(CancellationToken ct = default);
    Task StopAsync(CancellationToken ct = default);
    Task SkipToLineAsync(int line, CancellationToken ct = default);

    event EventHandler<JobState> StateChanged;
    event EventHandler<int> LineCompleted;
}
```

### 4.6 `IDiagnosticsService` & `IMessageBoxService`

```csharp
// GrblPilot.Core/Diagnostics/IDiagnosticsService.cs
public interface IDiagnosticsService
{
    void LogTrace(string message);
    void LogWarning(string message);
    void FatalError(string title, Exception ex, string message);
    IReadOnlyList<DiagnosticEntry> GetEntries();
}

// GrblPilot.Core/Diagnostics/IMessageBoxService.cs
public interface IMessageBoxService
{
    bool Show(string message, string title, MessageBoxButton buttons, MessageBoxImage icon);
    void ShowError(string message, string title);
}
```

---

## 5. 클래스 분할 맵 — 기존 → 새 파일

### 5.1 Grbl.cs (3,906줄) → 10개 파일

| 기존 영역 | 줄 | 새 파일 | 예상 줄 |
|-----------|-----|---------|----------|
| `GrblInfo` + `Process()` | ~550 | `GrblFirmwareInfo.cs` + `GrblFirmwareOptions.cs` | 300 + 200 |
| `GrblSettings` 정적 클래스 | ~600 | `GrblSettings.cs` | 250 |
| `GrblSettingDetails` | ~100 | `GrblSettingDetail.cs` | 100 |
| 설정 Export/Import | ~300 | `GrblSettingSerializer.cs` | 200 |
| `PollGrbl` | ~160 | `Grbl/` 제거 (통신 계층 통합) | — |
| `GrblLegacy` | ~200 | `GrblLegacy.cs` | 200 |
| `JobTimer` | ~70 | `Job/JobTimer.cs` | 70 |
| `CoordinateValues<T>` | ~100 | `Machine/CoordinateValues.cs` | 100 |
| `Position`, `CoordinateSystem` | ~250 | `Machine/CoordinateSystem.cs` (통합) | 200 |
| `Tool`, `Probe`, `Axis`, `AxisLetter` | ~200 | 각각 독립 파일 | 각 50-100 |
| 상태 enum | ~200 | `GrblConstants.cs` | 200 |
| 기타 유틸 | ~200 | 분산 | — |

### 5.2 GCodeParser.cs (3,680줄) → 7개 파일

| 기존 영역 | 줄 | 새 파일 | 예상 줄 |
|-----------|-----|---------|----------|
| `GCodeToken` 계층 (20+ 클래스) | ~1,450 | `Tokens/*.cs` (16개 파일) | 각 30-150 |
| `ParseBlock()` 메서드 | ~900 | `GCodeTokenizer.cs` + `GCodeParser.cs` | 300 + 300 |
| 모달 그룹 검증 | ~300 | `GCodeValidator.cs` | 200 |
| 모달 상태 관리 | ~200 | `GCodeModalState.cs` | 200 |
| `GCValues`, `WordFlags` | ~200 | `GCodeWordFlags.cs` | 150 |
| `ModalGroups` enum | ~150 | 이미 존재, 유지 | 150 |
| `G65VarMap`, `StrReplace` | ~80 | `GCodeTokenizer.cs` 내부 | — |
| `GCParameters` | ~80 | `GCodeTokenizer.cs` 내부 | — |
| 기타 헬퍼 | ~320 | 분산 | — |

### 5.3 GrblViewModel.cs (1,436줄) → 6개 ViewModel

| 기존 영역 | 새 ViewModel | 책임 |
|-----------|-------------|------|
| 연결/상태 프로퍼티 | `StatusViewModel.cs` | 연결 상태, Grbl 상태 |
| 위치/모달 프로퍼티 | `StatusViewModel.cs` | 위치, 모달 |
| `DataReceived()` / `ParseStatus()` / `Set()` | `GrblStateParser.cs` (Core) | 상태 파싱 |
| 오버라이드/스핀들/신호 | `StatusViewModel.cs` | 제어 |
| 파일/작업 | `JobViewModel.cs` | 작업 상태 |
| MDI | `MDIViewModel.cs` | MDI 명령 |
| 스트림 커맨드 | `JobViewModel.cs` | StartFromBlock 등 |

### 5.4 NGCExpr.cs (1,529줄) → 5개 파일

| 기존 영역 | 새 파일 | 예상 줄 |
|-----------|---------|----------|
| AST 노드 + 연산자 | `NGCExprAst.cs` | 200 |
| 토큰화 | `NGCExprTokenizer.cs` | 300 |
| 구문 분석 | `NGCExprParser.cs` | 400 |
| 평가 | `NGCExpressionEvaluator.cs` | 400 |
| 내장 함수 | `NGCExprBuiltins.cs` | 200 |

---

## 6. DI 구성

### 6.1 서비스 등록

```csharp
// GrblPilot.Core/Extensions/ServiceCollectionExtensions.cs
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddGrblPilotCore(this IServiceCollection services)
    {
        // GCode
        services.AddSingleton<IGCodeParser, GCodeParser>();
        services.AddSingleton<IGCodeEmulator, GCodeEmulator>();
        services.AddSingleton<INGCExpressionEvaluator, NGCExpressionEvaluator>();

        // Machine
        services.AddSingleton<IMachineState, MachineState>();

        // Job
        services.AddTransient<IGCodeJob, GCodeJob>();
        services.AddTransient<IJobRunner, JobRunner>();
        services.AddSingleton<JobTimer>();

        // Grbl
        services.AddSingleton<IGrblProtocol, GrblProtocol>();

        // Diagnostics
        services.AddSingleton<IDiagnosticsService, DiagnosticsService>();
        services.AddSingleton<IMessageBoxService, MessageBoxService>();

        return services;
    }
}
```

```csharp
// GrblPilot.Infrastructure/Extensions/ServiceCollectionExtensions.cs
public static IServiceCollection AddGrblPilotInfrastructure(this IServiceCollection services)
{
    services.AddSingleton<IStreamFactory, StreamFactory>();
    services.AddSingleton<ICommunicationService, CommunicationService>();
    return services;
}
```

```csharp
// GrblPilot.UI/Extensions/ServiceCollectionExtensions.cs
public static IServiceCollection AddGrblPilotUI(this IServiceCollection services)
{
    services.AddSingleton<MainViewModel>();
    services.AddSingleton<ConnectionViewModel>();
    services.AddSingleton<StatusViewModel>();
    services.AddSingleton<JogViewModel>();
    services.AddTransient<JobViewModel>();
    services.AddSingleton<MDIViewModel>();
    services.AddSingleton<SettingsViewModel>();
    services.AddSingleton<OffsetsViewModel>();
    services.AddSingleton<ToolsViewModel>();
    services.AddTransient<ProbingViewModel>();
    services.AddSingleton<GCodeViewerViewModel>();
    return services;
}
```

### 6.2 App 구성 (Generic Host)

```csharp
// ioSender.App/Host.cs
public static class HostConfig
{
    public static IHost BuildHost(string[] args)
    {
        return Host.CreateDefaultBuilder(args)
            .ConfigureServices((ctx, services) =>
            {
                services.AddGrblPilotCore();
                services.AddGrblPilotInfrastructure();
                services.AddGrblPilotUI();
            })
            .Build();
    }
}
```

### 6.3 ViewModel에서 DI 사용 예시

```csharp
// CommunityToolkit.Mvvm ObservableObject 사용
public partial class JobViewModel : ObservableObject
{
    private readonly IJobRunner _jobRunner;
    private readonly IGrblProtocol _grbl;
    private readonly IGCodeParser _parser;

    public JobViewModel(IJobRunner jobRunner, IGrblProtocol grbl, IGCodeParser parser)
    {
        _jobRunner = jobRunner;
        _grbl = grbl;
        _parser = parser;
    }

    [ObservableProperty]
    private JobState _state;

    [RelayCommand]
    private async Task StartJobAsync(CancellationToken ct)
    {
        await _jobRunner.StartAsync(ct);
    }
}
```

---

## 7. 테스트 전략

### 7.1 프로젝트 구조

```
GrblPilot.Core.Tests/
├── GrblPilot.Core.Tests.csproj
├── Usings.cs
├── GCode/
│   ├── Parsing/
│   │   ├── GCodeTokenizerTests.cs
│   │   ├── GCodeParserTests.cs
│   │   ├── GCodeModalStateTests.cs
│   │   └── GCodeValidatorTests.cs
│   └── Tokens/
│       ├── GCodeTokenTests.cs
│       └── GCodeTokenSerializationTests.cs
├── Expressions/
│   ├── NGCExprTokenizerTests.cs
│   ├── NGCExprParserTests.cs
│   └── NGCExprEvaluatorTests.cs
├── Grbl/
│   ├── GrblFirmwareInfoTests.cs
│   ├── GrblStateParserTests.cs
│   ├── GrblProtocolTests.cs
│   └── GrblSettingSerializerTests.cs
├── Machine/
│   └── MachineStateTests.cs
├── Job/
│   └── JobRunnerTests.cs
├── Emulation/
│   └── GCodeEmulatorTests.cs
└── TestData/
    ├── sample_gcode.nc
    └── grbl_responses.txt
```

### 7.2 테스트 패턴

```csharp
// xUnit + NSubstitute 예시
public class GCodeParserTests
{
    private readonly IGCodeParser _parser;
    private readonly IMachineState _machineState;

    public GCodeParserTests()
    {
        _machineState = Substitute.For<IMachineState>();
        _machineState.Units.Returns(Units.Metric);
        _machineState.DistanceMode.Returns(DistanceMode.Absolute);

        _parser = new GCodeParser(
            Substitute.For<INGCExpressionEvaluator>(),
            _machineState
        );
    }

    [Fact]
    public void ParseBlock_G0X10Y20_ReturnsLinearMotionToken()
    {
        var result = _parser.ParseBlock("G0 X10 Y20");

        result.Success.Should().BeTrue();
        result.Tokens.Should().ContainSingle()
            .Which.Should().BeOfType<GCLinearMotion>()
            .Which.MotionMode.Should().Be(MotionMode.G0);
    }

    [Fact]
    public void ParseBlock_ParameterExpression_EvaluatesCorrectly()
    {
        // #1 = 5.0 으로 설정된 상태
        var result = _parser.ParseBlock("G0 X[#1 * 2]");

        result.Success.Should().BeTrue();
        var token = result.Tokens.OfType<GCLinearMotion>().Single();
        token.X.Should().Be(10.0);
    }

    [Theory]
    [InlineData("G90", DistanceMode.Absolute)]
    [InlineData("G91", DistanceMode.Incremental)]
    public void ParseBlock_DistanceModeCommands_UpdatesModalState(
        string input, DistanceMode expected)
    {
        _parser.ParseBlock(input);
        _machineState.DistanceMode.Should().Be(expected);
    }
}
```

### 7.3 통신 모의 테스트

```csharp
public class GrblProtocolTests
{
    [Fact]
    public async Task GetFirmwareInfoAsync_SendsDollarI_ReturnsParsedInfo()
    {
        var stream = Substitute.For<ICommunicationStream>();
        stream.WriteCommand("$I");

        // DataReceived 이벤트 발생 시뮬레이션
        stream.When(s => s.WriteCommand("$I"))
              .Do(_ => stream.DataReceived += Raise.EventWith(
                  "[VER:1.3b.20201109:someid][OPT:V,15,128][AXS:3:XYZ]"));

        var protocol = new GrblProtocol(stream);
        var info = await protocol.GetFirmwareInfoAsync();

        info.Version.Should().Be("1.3b.20201109");
        info.NumAxes.Should().Be(3);
        info.AxisLetters.Should().Be("XYZ");
    }
}
```

### 7.4 테스트 실행

```bash
# 모든 테스트 실행
dotnet test GrblPilot.Core.Tests

# 특정 카테고리
dotnet test GrblPilot.Core.Tests --filter "Category=GCode"

# 커버리지 리포트 (Coverlet)
dotnet test GrblPilot.Core.Tests /p:CollectCoverage=true
```

---

## 8. 마이그레이션 로드맵

### Phase 1: 기반 구축 (Week 1-2)

1. 새 솔루션 `ioSender.sln` 생성
2. `GrblPilot.Core` 프로젝트 생성, `net9.0` 타겟
3. 공통 enum/데이터 타입 이전 (GCode enums, Point6D, AxisFlags 등)
4. `GrblPilot.Core.Tests` 프로젝트 생성
5. CI 파이프라인 구성 (`dotnet test`)

### Phase 2: GCode 도메인 (Week 2-4)

1. `GCodeToken` 계층 이전 (파일 분할)
2. `NGCExpr` 이전 (토큰화→파싱→평가 3단계로 분리)
3. `IGCodeParser` / `GCodeParser` 구현
4. `GCodeTokenizer` → `GCodeParser` → `GCodeValidator` 파이프라인
5. 모든 GCode 파싱 단위 테스트 통과

### Phase 3: Grbl 프로토콜 (Week 4-6)

1. `ICommunicationStream` 인터페이스 정의
2. `GrblFirmwareInfo` / `GrblFirmwareOptions` 이전
3. `GrblStateParser` 이전
4. `GrblSettings` 인스턴스화
5. `IGrblProtocol` / `GrblProtocol` 구현
6. Grbl 관련 단위 테스트 통과

### Phase 4: 통신 + 머신 + 작업 (Week 6-8)

1. `GrblPilot.Infrastructure` 프로젝트 생성
2. Serial/TCP/WS 스트림 구현체를 새 인터페이스에 맞게 포팅
3. `IMachineState` / `MachineState` 구현
4. `IJobRunner` / `JobRunner` FSM 구현
5. 통합 테스트

### Phase 5: UI (Week 8-10)

1. `GrblPilot.UI` 프로젝트 생성
2. CommunityToolkit.Mvvm으로 ViewModel 구현
3. XAML View를 단순 렌더링으로 축소 (코드비하인드 최소화)
4. `ioSender.App` 프로젝트에서 DI Host 구성

### Phase 6: 안정화 + 나머지 (Week 10-12)

1. 기존 ioSender.App과 새 App 병행 운영 (feature flag)
2. GCodeViewer, Probing, Lathe 등 플러그인 이전
3. ioSender XL 마이그레이션
4. 성능 튜닝, 메모리 최적화
5. 문서화

---

## 9. 아키텍처 결정 기록 (ADR)

### ADR-1: `net9.0` vs `net9.0-windows`

**결정**: Core는 `net9.0` (순수 .NET), Infrastructure/UI는 `net9.0-windows`.

**이유**: Core가 WPF/WinForms에 의존하면 단위 테스트가 무거워지고, 크로스 플랫폼 확장이 막힘. `System.IO.Ports`는 `net9.0`에서도 사용 가능 (`[SupportedOSPlatform]` 애트리뷰트만).

### ADR-2: `async/await` vs 동기 + `DoEvents()`

**결정**: 모든 I/O를 `async/await`로 전환. `EventUtils.DoEvents()` 제거.

**이유**: `DoEvents()`는 재진입 문제, 디버깅 어려움, UI 스레드 블로킹을 유발. .NET 9의 `async/await`은 충분히 성숙.

### ADR-3: `CommunityToolkit.Mvvm` 소스 제너레이터

**결정**: `[ObservableProperty]`, `[RelayCommand]` 등 소스 제너레이터 사용.

**이유**: 보일러플레이트를 80% 이상 줄이고, 에이전트가 ViewModel을 이해하기 쉬워짐. `partial` 클래스로 생성 코드와 수동 코드 분리.

### ADR-4: 파일 크기 500줄 제한

**결정**: CI에서 `warning`으로 500줄 초과 파일 감지 (`.editorconfig` + analyzer).

**이유**: DeepSeek 컨텍스트 윈도우 최적화. 파일이 작을수록 에이전트가 여러 파일을 동시에 로드해 전체 맥락을 파악할 수 있음.

### ADR-5: 인터페이스는 서비스당 1개

**결정**: 모든 서비스 클래스는 최소 1개의 인터페이스를 구현하며, 소비자는 인터페이스에만 의존.

**이유**: NSubstitute 모의 생성을 가능하게 하고, 구현 교체를 용이하게 함.

---

## 10. 부록: 에이전트 코딩 워크플로우

이 아키텍처에서 에이전트가 따를 표준 워크플로우:

```
1. 요구사항 이해
   └→ 관련 인터페이스(IXxx.cs)를 읽어 계약 파악

2. 테스트 작성
   └→ XxxTests.cs에 실패하는 테스트 추가 (Red)

3. 구현
   └→ Xxx.cs 구현체 작성/수정 (Green)
   └→ 파일이 500줄 넘으면 리팩토링 신호

4. 검증
   └→ dotnet build  (컴파일)
   └→ dotnet test   (단위 테스트)
   └→ IO_MODE=test dotnet run  (헤드리스 통합)

5. 리뷰
   └→ 변경된 파일만 diff 검토
```

---

*문서 버전: 1.0 — 2025-06-20*
*대상: GrblPilot v3.0 완전 재작성*
