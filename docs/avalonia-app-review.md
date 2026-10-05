# GrblPilot Avalonia 앱(`GrblPilot.Avalonia.App`) 코드 평가 보고서

> **⚠️ 2026-10-05 — 이 문서는 이력이다.** 평가 대상인 GrblPilot.Avalonia.App은 WPF 이행이 끝나면서
> 삭제됐다(Avalonia 코드 전부 삭제). 여기 적힌 결함(D-1~D-7 등)은 그 헤드에서 발견·수정된 기록이며,
> 그 교훈은 wpf-migration-file-map.md의 규칙 R1~R35와 wpf-migration-design.md로 이어졌다.


> **평가 리비전**: `master` @ `1c5df33` (평가 시점 워크트리: `GrblPilot.Core/Expressions/NGCExpr*.cs` 2건 수정 + 신규 테스트 2건 미추적)
> **평가 일자**: 2026-10-02
> **평가 범위**: `GrblPilot.Avalonia.App` (65 파일 / 3,847 LOC) + 이 앱이 소비하는 공유 계층 `GrblPilot.UI` (48 파일 / 6,942 LOC)
> **평가 방법**: 빌드·테스트 실행, 정적 구조 대조, **기계적 바인딩 감사 도구**(직접 작성) 실행, **headless 런타임 프로브**(Avalonia.Headless.XUnit) 실행
> **근거 등급**: `[실측]` 실행 결과로 확인 · `[정적]` 소스/구조 대조로 확인 · `[추정]` 코드 근거 기반 추론(미실행)

---

## 0. 종합 평가

| 항목 | 평가 |
|------|------|
| 종합 등급 | **B+** — 구조·계약 설계는 상위권, 실사용 결함 1건과 검증/배선 공백이 등급을 제한 |
| 빌드 | ✅ `GrblPilot.slnx` 오류 0 / 경고 2 (모두 `ioSender.App`의 `NU1701`) `[실측]` |
| 테스트 | ✅ Core 231/231, IntegrationTests 106/106 (1 skip) `[실측]` |
| 바인딩 정합성 | ✅ 감사 대상 294개 경로 중 미해결 **0건** `[실측]` |
| 런타임 바인딩 경고 | ✅ MainWindow 전체 렌더 + 쓰기 유발 시 Warning+ **0건** `[실측]` |
| 아키텍처 규칙 준수 | 🟡 파일 500줄 초과 0개, DI 전용 — 단 **메서드 50줄·네임스페이스 규칙 위반 각 1건** `[정적]` |
| 실사용 결함 | 🔴 **1건 확정** — 시리얼 보레이트 콤보가 ViewModel과 연결되지 않음 (§4 F-01) `[실측]` |
| 최대 구조 리스크 | 컴파일타임 바인딩 검증 부재(§4 F-03), 앱 부팅 DI 3중 중복(§4 F-04) |

**핵심 3줄 요약**

1. **기반은 건강하다.** 계층 분리(프레임워크 비의존 `GrblPilot.UI` 공유), DI 전용 구성, 코드비하인드 최소화, headless E2E 인프라까지 갖춰져 있고, 수치로 확인 가능한 바인딩 정합성은 실제로 0건이다.
2. **그러나 "무결"은 아니다.** 감사 도구가 잡지 못하는 유형(컴파일 검증·타입 불일치)에 실제 결함이 남아 있다. 보레이트 콤보는 UI에서 값을 고르지도, 고른 값을 전달하지도 못한다(재현 확정).
3. **다음 단계의 값어치는 "결함 수정"보다 "재발 방지 장치"에 있다.** `AvaloniaUseCompiledBindingsByDefault=false`를 끄는 것 하나가 이 프로젝트가 이미 겪은 "없는 바인딩 30건" 부류의 문제를 컴파일 타임으로 끌어올린다.

---

## 1. 평가 범위와 방법

### 1.1 대상 구성

```
GrblPilot.Avalonia.App (net9.0, WinExe, Avalonia 11.2.3)
├─ Program.cs / App.axaml(.cs)     진입점 + Generic Host DI
├─ Views/        26 axaml + 26 코드비하인드
├─ Converters/   ValueConverters(4종) + Converters.axaml
├─ Services/     AppConfigService, MessageBoxService, MacroEditorService,
│                ThemeService, UrlService, WindowService
└─ appsettings.json
```

참조: `GrblPilot.Core`(순수 .NET) · `GrblPilot.Infrastructure` · `GrblPilot.UI`
즉 **ViewModel/서비스 계약은 WPF 헤드(`ioSender.App`, 53 파일)와 공유**하고, View만 프레임워크별로 이중 구현하는 구조다.

### 1.2 수행한 검증

| # | 검증 | 방법 |
|---|------|------|
| V1 | 솔루션 빌드 | `dotnet build GrblPilot.slnx` |
| V2 | 단위/통합 테스트 | `dotnet test GrblPilot.Core.Tests`, `dotnet test GrblPilot.IntegrationTests` |
| V3 | **바인딩 경로 전수 감사** | XAML에서 `{Binding}` 추출 → View↔ViewModel 이름 규약 매핑 → 리플렉션으로 경로 해석 (임시 도구, 저장소 외부) |
| V4 | **런타임 바인딩 경고 수집** | Avalonia Headless + `Avalonia.Logging.Logger.Sink` 커스텀 싱크로 Warning+ 전량 수집 |
| V5 | **의심 결함 재현** | `ConnectionView`를 headless 창에 올리고 콤보 상태·VM 값·로그를 실측 |

---

## 2. 검증 결과 (실측)

| 항목 | 결과 |
|------|------|
| `GrblPilot.slnx` 빌드 | **오류 0**, 경고 2 — 둘 다 `ioSender.App`의 `NU1701: HelixToolkit.Wpf 2.27.3`(net9.0-windows7.0 미지원 → .NETFramework 복원). Avalonia 앱 자체 경고는 0 |
| `GrblPilot.Core.Tests` | **231 통과 / 0 실패** (문서 기재 187건은 스냅샷 이후 갱신 필요) |
| `GrblPilot.IntegrationTests` | **106 통과 / 0 실패 / 1 skip** (`SettingsViewModelTests.HasCommands`) |
| 바인딩 감사 | 검사 294 · 미해결 **0** · 템플릿 내부로 제외 25 (§8 한계) |
| 런타임 경고 | MainWindow 렌더 + `ToggleButton.IsChecked` 쓰기 유발 → **0건** |
| 의심 결함 재현 | 보레이트 콤보 **읽기 실패 + 쓰기 실패** (§4 F-01) |
| `StreamType` 콤보(enum↔int) | **정상 동작** — `SelectedIndex`가 `Tcp`에서 2로 반영 `[실측]` |
| 500줄 초과 파일 | **0개** (`GrblPilot.Avalonia.App`, `GrblPilot.UI` 전체). 최대는 `Views/MainWindow.axaml` 496줄 |

---

## 3. 아키텍처·규칙 준수 평가

### 3.1 잘 지켜진 것

| 규칙(AGENTS.md) | 평가 |
|---|---|
| 계층 격리 (Core 순수 .NET) | ✅ `GrblPilot.Core`는 Avalonia/WPF 무의존. `GrblPilot.UI`도 Avalonia/WPF 무의존(net9.0) — 덕분에 두 헤드가 ViewModel을 공유 |
| 인터페이스 기반 소비 + DI | ✅ 앱의 모든 서비스가 `IXxx` + 생성자 주입. `new`로 서비스 생성하는 곳 없음 |
| 정적 싱글톤 금지 | ✅ `Comms.com`류 전역 상태 없음. `NullWindowService` 폴백까지 계약으로 처리 |
| 코드비하인드 최소화 | ✅ 26개 코드비하인드 중 **24개가 헤더 + `InitializeComponent()`뿐**. 실제 로직은 `ConsoleView`(77줄), `GCodeListView`(173줄) 2곳 |
| ViewModel 로직 소유 | ✅ 바인딩 294개 전량 해석 성공, QuickPanel/탭 전환/미터 오버라이드 등 모두 VM 상태 기반 |
| 테스트 | ✅ Avalonia 헤드를 대상으로 하는 headless E2E 106건 + ViewModel 단위 테스트 다수 |

### 3.2 규칙 위반·드리프트 `[정적]`

| ID | 내용 | 근거 |
|----|------|------|
| R-1 | **메서드 50줄 초과** — `App.OnFrameworkInitializationCompleted`가 **126줄** (69~194행). 호스트 빌더 구성, DEBUG 자동연결, 종료 핸들러가 한 메서드에 뒤섞임 | 규칙 "메서드 50줄 이하" |
| R-2 | **네임스페이스 규칙 위반** — `OffsetViewModel`이 **전역 네임스페이스**에 선언됨(`OffsetViewModel.cs`에 `namespace` 선언 없음). UI 계층에서 유일 | 규칙 "네임스페이스: `GrblPilot.UI.ViewModels`". 도구·감사·정적 필터가 네임스페이스 기준일 때 **이 타입을 조용히 건너뛴다**(본 감사 1차 실행에서 실제로 누락됨) |
| R-3 | **문서 드리프트** — `AGENTS.md`는 `GrblPilot.UI`를 `net9.0-windows`/CommunityToolkit.Mvvm으로 기술하나 실제는 `net9.0`. 현재 구성이 Avalonia 이식에 유리하므로 **문서를 코드에 맞춰 갱신**해야 함 | `GrblPilot.UI/GrblPilot.UI.csproj` |
| R-4 | **고아 뷰 3개 잔존** — `PIDLogView`, `StepperCalibrationView`, `TrinamicView`: XAML 호스트도, `WindowService` 매핑도 없어 **도달 불가** (해당 VM은 DI에 등록되어 있음) | `views:*` 참조 전수 확인 |

---

## 4. 결함 목록

### F-01 🔴 보레이트 콤보가 ViewModel과 연결되지 않음 (재현 확정)

| 항목 | 내용 |
|---|---|
| 위치 | `Views/ConnectionView.axaml:30-37` ↔ `GrblPilot.UI/ViewModels/ConnectionViewModel.cs:66` |
| 코드 | `<ComboBox SelectedItem="{Binding BaudRate}">` + 항목이 **문자열 `ComboBoxItem`** / VM 속성은 **`int BaudRate`** |
| 재현 | headless 창에 `ConnectionView`를 올린 뒤 실측 `[실측]` |
| 실측 결과 | ① 초기 상태: `SelectedIndex=-1, SelectedItem=null` 인데 `VM.BaudRate=115200` → **현재 값이 화면에 표시되지 않음**<br>② UI에서 `"9600"` 선택: `VM.BaudRate`가 **115200 그대로** → **선택이 반영되지 않음**<br>③ 위 두 실패 동안 Avalonia 로그 **0건**(Warning 이상) → **완전 무음 실패** |
| 영향 | 시리얼 연결 시 보레이트를 바꿀 수 없고, 현재 값도 확인 불가. 통신 실패의 원인을 UI에서 찾을 수 없는 형태의 결함 |
| 권고 | `SelectedItem` 대신 `SelectedIndex`+정수 목록, 또는 `ComboBox`에 `int` 바인딩 아이템(`ItemTemplate`/`SelectedItem="{Binding BaudRate}"` + `ItemsSource` 정수 배열) 사용. **동일 유형 검사(§7 P0-2)와 함께 처리 권장** |

> 참고: 같은 화면의 `SelectedIndex="{Binding StreamType}"`(enum↔int)은 실측 결과 **정상 동작**했다. 컴파일 검증이 없어 "우연히 되는" 형태이므로 함께 명시적 형태로 정리하는 편이 좋다(F-13).

### F-02 🟠 매크로 편집이 아무 동작도 하지 않음

| 항목 | 내용 |
|---|---|
| 위치 | `Services/MacroEditorService.cs:50-54` (상시 `null` 반환 스텁) ↔ `GrblPilot.UI/ViewModels/MacroExecuteViewModel.cs:136` |
| 근거 | `_macroEditor.ShowEditor(Macros);` — **반환값을 사용하지 않음**. 스텁이 `null`만 반환하므로 사용자 관점에서 "편집" 버튼이 무반응 |
| 권고 | (a) 실제 편집기 창 포팅, 또는 (b) 미구현이면 `IMessageBoxService`로 "미지원" 안내 + 버튼 비활성화. **"눌러도 아무 일이 없는 버튼"은 이 앱이 이미 정리한 결함 유형**(문서 §2.4) |

### F-03 🟠 컴파일타임 바인딩 검증 부재 (구조 리스크)

| 항목 | 내용 |
|---|---|
| 위치 | `GrblPilot.Avalonia.App.csproj:8` → `<AvaloniaUseCompiledBindingsByDefault>false</AvaloniaUseCompiledBindingsByDefault>` |
| 근거 | 모든 XAML에 `x:DataType`이 없어 **바인딩 오타·경로 오류·타입 불일치가 컴파일에서 잡히지 않는다**. 이 프로젝트는 실제로 "없는 바인딩 경로 30건"과 "런타임 오류 17건"(docs/project-status.md §2.1)을 겪었고, 그 잔여 위험이 F-01과 같은 형태로 남아 있다 |
| 반증 아님 | 현재 런타임 경고가 0건이라는 점은 **현재 코드가 맞다**는 뜻일 뿐, 회귀 방지 장치가 있다는 뜻은 아니다 |
| 권고 | `AvaloniaUseCompiledBindingsByDefault=true` + 각 뷰에 `x:DataType="vm:XxxViewModel"`. 이 과정에서 F-01이 컴파일 오류/경고로 즉시 드러난다 |

### F-04 🟠 앱 부팅 DI가 3곳에 중복되고, E2E 테스트는 프로덕션과 다른 컨테이너를 쓴다

| 항목 | 내용 |
|---|---|
| 위치 | `App.axaml.cs:79-101`(프로덕션) · `GrblPilot.IntegrationTests/UI/MainWindowE2ETests.cs:33-45`(E2E) · `ioSender.App/App.xaml.cs:75-85`(WPF) |
| 근거 | E2E는 `IWindowService` / `IThemeService` / `IUrlService`를 **등록하지 않는다**. 따라서 테스트의 다이얼로그 호출은 `NullWindowService`(no-op)로 흡수되어 **`WindowService` 매핑·실제 창 표시·테마/링크 경로를 전혀 검증하지 못한다** |
| 부작용 | 프로덕션에는 있고 테스트에는 없는 서비스가 생기면(또는 반대) 테스트가 통과해도 앱이 깨질 수 있다. WPF 헤드는 `IWindowService`를 아예 등록하지 않아 **공유 ViewModel의 다이얼로그 커맨드가 무반응**(별도 헤드 이슈) |
| 권고 | `AddGrblPilotAvaloniaApp()` 확장 메서드 하나로 부팅 구성을 단일화하고, 프로덕션·E2E·(가능하면) WPF가 이를 공유 |

### F-05 🟠 `appsettings.json`이 배포되지도, 읽히지도 않는다

| 항목 | 내용 |
|---|---|
| 근거 | `[실측]` `bin/Debug/net9.0/`에 `appsettings.json` 없음(csproj에 `Content`/`CopyToOutputDirectory` 항목 없음). `[정적]` 앱 전체에 `IConfiguration`/`GetSection` 사용처 **0건** |
| 불일치 | 파일에는 `Simulator.AutoConnect: true`, `Host: localhost`, `Port: 2324`, `AutoLoadFile: test_gcode.nc`, `App.Locale: ko-KR`, `Connection.DefaultBaudRate: 115200`이 선언돼 있으나, 실제 동작은 `App.axaml.cs`의 DEBUG 블록에 **하드코딩**(`"localhost:2324"`, `"..\..\..\..\..\test_gcode.nc"`) |
| 영향 | ① 설정 파일이 죽은 자산 → 값 변경이 무효 ② 기본 로케일/보레이트/시뮬레이터 설정이 연결되지 않음 ③ 상대경로 5단계 상향은 디렉터리 구조/실행 위치가 바뀌면 조용히 실패 |
| 권고 | (a) csproj에 `<Content Include="appsettings.json" CopyToOutputDirectory="PreserveNewest">` 추가, (b) 자동연결 코드를 `IConfiguration` 기반으로 전환(및 `#if DEBUG` + 환경변수 게이트 유지), (c) 픽스처 경로는 `AppContext.BaseDirectory` 기준이 아니라 설정값/`FilePicker`로 |

### F-06 🟠 `WindowService`에 매핑 없는 ViewModel은 예외를 던진다

| 항목 | 내용 |
|---|---|
| 위치 | `Services/WindowService.cs:54-71` — `switch`로 4개 VM만 매핑(`About/ErrorsAndAlarms/Connection/Language`), 그 외 `NotSupportedException` |
| 근거 | `[정적]` 현재 `ShowDialogAsync` 호출 지점은 매핑된 4개뿐이라 **잠재 위험**. 그러나 DI에는 창/다이얼로그 성격 VM이 17개 등록돼 있고(`MacroEditorViewModel`, `CameraViewModel`, `PortDialogViewModel`, `LatheWizardsViewModel`, `GCodeViewerConfigViewModel`, `JobParametersViewModel` …), 그중 하나를 메뉴/버튼에 연결하는 순간 런타임 예외가 된다 |
| 권고 | 미매핑 VM에 대해 `NullWindowService`와 동일하게 **로그 + 사용자 안내로 강등**하고, 매핑 누락을 테스트로 고정(등록된 VM ↔ View 매핑 전수 검사 1건) |

### F-07 🟠 앱 부팅 코드의 품질 문제 (F-04와 동일 위치)

| 항목 | 근거 |
|---|---|
| 동기 블로킹 | `_host.StartAsync().GetAwaiter().GetResult()` (`App.axaml.cs:103`) — 시작 경로의 sync-over-async. 현재는 디스패처 루프 이전이라 실패가 관측되지 않지만, `IDiagnosticsService`/호스트 서비스가 UI 스레드를 요구하는 순간 교착으로 바뀐다 |
| `async void` 핸들러 | `desktop.Exit += async (s, e) => { ... }` (`:170-180`) — 예외가 관측되지 않는다 |
| 예외 삼킴 | DEBUG 자동연결의 `catch { }` (`:166`) 및 내부 `catch (Exception ex) { diag.LogTrace(...) }` — 오류를 Trace로만 남겨 진단 경로에서 사라짐 |
| 관심사 혼합 | 126줄 메서드(R-1) + 하드코딩 시뮬레이터 접속(F-05) |

**권고**: 부팅 로직을 `AvaloniaAppBootstrapper`(호스트 구성) / `DebugAutoConnect`(개발 편의) / `ExitHandler`로 분리하고, `StartAsync`는 `OnFrameworkInitializationCompleted`에서 블로킹하지 않는 방식(예: `desktop.ShutdownMode` 조정 후 `StartAsync()` 결과를 `Exit`에서 정리)으로 정리.

### F-08 🟡 `ConsoleView` 코드비하인드가 이벤트 구독을 해제하지 않는다

- 위치: `Views/ConsoleView.axaml.cs:58-64` — `DataContextChanged`에서 `vm.OutputLog.CollectionChanged += ...`만 하고 `-=`가 없다.
- 근거: `[정적]` Avalonia 앱 Views 전체에서 `-=` 사용처 **0건**.
- 영향: `ConsoleViewModel`은 싱글톤이고 `ConsoleView`는 탭 전환/재생성 시 여러 번 만들어질 수 있으므로 **중복 구독 → 중복 스크롤** 및 뷰 수명 누수.

### F-09 🟡 `GCodeListView` 드래그 오버레이 구현의 취약점

| 항목 | 근거 |
|---|---|
| `Content` 런타임 교체 | `ShowDropOverlay()`가 `Content`를 새 `Panel`로 갈아끼우고 `HideDropOverlay()`가 `host.Children[0]`을 복원 (`:130-172`). 중첩/중복 호출이나 상위 XAML 재구성 시 원본 트리와 어긋난다. XAML 선언적 오버레이(`IsVisible` 바인딩)가 안전 |
| 데드 필드 | `_isDragOver` (`:53`)는 대입만 되고 읽히지 않는다. `partial` 클래스라 컴파일러 경고(CS0414)도 억제되어 조용히 남는다 |
| `async void` | `OnDrop` (`:99`) — 예외가 관측되지 않음. `HandleFileDrop` 내부가 자체 `try/catch`를 갖고 있어 실위험은 낮음 |
| 지역화 불일치 | 오버레이 문구만 영어(`"📁 Drop GCode file here"`) — 나머지 UI는 한국어 |

### F-10 🟡 서비스 계층 세부 결함

| ID | 위치 | 내용 |
|----|------|------|
| F-10a | `Services/MessageBoxService.cs:100-101` | `((StackPanel)window.Content!).Children[1]` 캐스팅으로 버튼을 찾아 클릭을 연결 — 레이아웃을 한 줄만 바꿔도 즉시 깨진다. 버튼 인스턴스를 변수로 잡아 연결할 것 |
| F-10b | `Services/AppConfigService.cs:110-121` | `Save()`에 예외 처리가 없다(디스크/권한 실패 시 앱 크래시). `_data`는 무잠금 `Dictionary`이며 UI/백그라운드에서 동시 접근 시 위험 |
| F-10c | `Services/AppConfigService.cs:123-139` | 손상된 JSON을 `catch {}`로 **로그 없이 폐기** → 사용자 설정이 조용히 초기화된다. 백업/로그 필요 |
| F-10d | `Converters/ValueConverters.cs` | `BoolToLedConverter`와 `BoolToColorConverter`가 색만 다른 중복 구현. 두 `ConvertBack`은 의미 없는 역변환(브러시 동등 비교). `BoolToVisibilityConverter`는 **XAML 사용처 0건(죽은 리소스)** |
| F-10e | 다수 XAML | `StringFormat={}`(no-op) 8곳, `ToggleButton.IsChecked`와 `Command`를 동시에 쓰는 이중 상태 패턴(동작 무해, 가독성 저하) |

### F-11 🟡 지역화 미적용

- `[정적]` 모든 사용자 문구가 XAML/코드에 한국어로 하드코딩되어 있고 `Locale/` 리소스를 쓰지 않는다. `LanguageView`/`LanguageViewModel`과 메뉴는 존재하므로 **화면은 바뀌지만 문자열은 바뀌지 않는다.**
- 권고: 최소한 Avalonia 앱의 View 문자열을 리소스 사전으로 승격(또는 언어 메뉴를 "미지원"으로 숨김) — 미완성 UI를 노출하는 것보다 낫다.

### F-12 🟡 `MainWindow.axaml` 496줄 (규칙 한계까지 4줄)

- 상한 500줄 규칙은 지켰지만 여유가 4줄이다. 파일 하나가 메뉴/툴바/좌측 DRO·Signals/우측 퀵패널 + 조그(상시)/하단 제어바/상태바를 모두 담는다.
- 권고: `StatusBarView`, `GrblTabView`, `QuickPanelHost` 정도로 분할 — 후속 기능 추가 시 즉시 규칙 위반이 되므로 **선제 분할** 권장.

### F-13 🟡 죽은 테스트 프로젝트 / 검증 공백

- `ioSender.UITests`(FlaUI WPF 자동화)는 **솔루션에 포함되지 않았고** Avalonia 헤드를 대상으로 하지 않는다 → 실질적으로 사장된 자산.
- Avalonia 앱의 **서비스 5종**(`AppConfigService`/`MessageBoxService`/`MacroEditorService`/`ThemeService`/`UrlService`/`WindowService`)에 대한 단위 테스트가 없다(F-06의 예외 경로가 그래서 남아 있다).

---

## 5. 강점 (유지해야 할 자산)

1. **ViewModel 공유가 실제로 성립한다.** `GrblPilot.UI`가 `net9.0`(프레임워크 비의존)이고 Avalonia/WPF 참조가 없어, 두 헤드가 6,942 LOC의 UI 로직을 그대로 공유한다. 이 결정이 WPF → Avalonia 이행 비용을 View 계층으로 국한시켰다.
2. **headless E2E 인프라가 이미 제대로 만들어져 있다.** `TestAppBuilder`/`TestApp`이 **프로덕션 `Converters.axaml`을 `avares://`로 공유**해 `StaticResource` 해석까지 실제와 동일하게 검증한다(`GrblPilot.IntegrationTests/TestAppBuilder.cs:31`). 106건이 실패 없이 돌아간다는 것은 이 앱이 "기동만 되는 상태"가 아님을 뜻한다.
3. **계약 우선 설계.** `IWindowService`/`IThemeService`/`IUrlService` + `NullWindowService` 폴백으로 헤드 미등록 상황을 안전하게 흡수한다. `IClosableDialog`로 창 닫기 요청을 ViewModel에서 분리한 것도 좋다.
4. **바인딩 정합성 유지.** 감사 294개 경로 미해결 0건 + 런타임 경고 0건. `docs/project-status.md`가 주장한 수치를 **독립적으로 재현**했다.
5. **코드비하인드 규율.** 26개 중 24개가 순수 부트스트랩이며, 실로직 2곳 모두 View 전용 관심사(스크롤, 드래그&드롭)에 한정된다.
6. **500줄 규칙 준수.** Avalonia 앱·UI 계층 전체에서 초과 파일 0개.

---

## 6. 이식 완성도 (기능 격차)

| 영역 | 상태 | 근거 |
|------|------|------|
| Grbl 탭 (DRO/Signals/MDI/스핀들/급이송/쿨런트/THC/작업 파라미터) | ✅ 구현 | `MainWindow.axaml` 인라인 + `views:*` |
| 프로그램 목록 / 콘솔 | ✅ 구현 (드래그&드롭, 필터, 자동스크롤) | `GCodeListView`, `ConsoleView` |
| 좌표계 오프셋 / 공구 / 설정(Grbl·앱) | ✅ 구현 | 탭 배선 확인 |
| 다이얼로그 4종 (정보/에러코드/연결/언어) | ✅ 구현 | `WindowService` 매핑 |
| **3D 뷰어** | ⛔ 자리표시자 | `MainWindow.axaml:409-415` "추후 이식" (`GCodeViewerViewModel.Render` 호출자 없음) |
| **매크로 편집기** | ⛔ 무동작 스텁 | F-02 |
| **프로빙** | ⛔ 정적 스텁 | 컨트롤은 그리나 바인딩 0건, 버튼 `IsEnabled="False"` |
| **SD 카드** | ❌ **UI 제거** (2026-10-02, §12) | 뷰·탭·리소스 삭제. Core의 `$F*` 프로토콜/상태 파싱은 유지 |
| **선반 마법사(Lathe)** | ⛔ 자리표시자 | `MainWindow.axaml:433-439` |
| **카메라** | ⛔ 비활성 | 메뉴/툴바 하드코딩 `IsEnabled="False"` |
| PID 로그 / 스텝 보정 / Trinamic | ⛔ 도달 불가 | 고아 뷰 3개 (R-4) |
| 지역화 | 🟡 화면만 존재 | F-11 |

---

## 7. 권고 로드맵

### P0 — 실사용/재발 방지 (1일 이내)

1. **F-01 수정**: 보레이트 콤보를 `int` 바인딩으로 교정하고 회귀 테스트 추가(현재 값을 화면에 표시하고, 선택이 VM에 반영되는지 검증). `StreamType`도 같은 형태로 명시화.
2. **F-03 조치**: `x:DataType` + 컴파일 바인딩 활성화. 이 작업만으로 §4의 나머지 바인딩 부류 결함이 컴파일 오류로 승격된다.
3. **F-04 조치**: `AddGrblPilotAvaloniaApp()` 단일 부팅 확장 도입 → 프로덕션/E2E가 같은 컨테이너를 쓰도록 변경(E2E에 `WindowService`/`ThemeService`/`UrlService` 등록).
4. **R-2 조치**: `OffsetViewModel`에 `namespace GrblPilot.UI.ViewModels;` 추가(1줄).

### P1 — 신뢰성·일관성 (2~3일)

5. F-06: `WindowService` 미매핑 VM 강등 처리 + "등록된 VM 전부 View 매핑 보유" 테스트.
6. F-05: `appsettings.json` 배포 + 자동연결/기본값을 설정 기반으로 전환, 픽스처 상대경로 제거.
7. F-07 + R-1: 부팅 로직 3분할, `StartAsync` 비블로킹화, `async void` 핸들러 정리.
8. F-02 + F-13: 미구현 기능의 **명시적 비활성화/안내**(무반응 버튼 제거), 사장된 `ioSender.UITests` 정리 또는 Avalonia 대응으로 전환.

### P2 — 품질 (여유 시)

9. F-08(구독 해제), F-09(오버레이 XAML화·데드 필드·문구), F-10(서비스 견고화·컨버터 중복 제거), F-12(`MainWindow.axaml` 분할), F-11(지역화 또는 메뉴 숨김), R-3(문서 갱신).
10. WPF 헤드(`ioSender.App`)의 `IWindowService` 미등록 문제 해결 또는 **폐기 결정** — 두 View 계층을 계속 유지할지에 대한 방침을 먼저 정하는 것이 장기 비용에 가장 크게 작용한다.

---

## 8. 부록 — 재현 방법과 감사 한계

### 8.1 재현 명령

```bash
dotnet build GrblPilot.slnx
dotnet test GrblPilot.Core.Tests
dotnet test GrblPilot.IntegrationTests
```

### 8.2 이번 평가에 쓴 추가 검증(저장소 외부 임시 프로젝트)

- **바인딩 감사 도구**: `GrblPilot.UI`를 ProjectReference로 참조하는 콘솔 앱.
  ① XAML에서 `x:Class`로 View 이름 추출 → ② 규약(`XxxView`→`XxxViewModel`, `MainWindow`/`DROControl`/`SignalsControl`은 명시 매핑)으로 VM 결정 → ③ `{Binding}` 확장을 중괄호 깊이 기반으로 추출(`StringFormat` 내부 중괄호 안전) → ④ 리플렉션으로 경로 세그먼트 해석 → ⑤ 루트에서 실패한 경로는 다른 VM에서 성공하면 `DataContext="{Binding X}"` 오버라이드로 분류.
- **런타임 프로브**: `Avalonia.Headless.XUnit` + `AvaloniaTestApplication`, `Logger.Sink`에 커스텀 `ILogSink`(Warning+) 장착, `MainWindow` 렌더 및 `ToggleButton.IsChecked` 쓰기 유발 후 로그 0건 확인. `ConnectionView`를 headless 창에 올려 콤보 `ItemCount/SelectedIndex/SelectedItem`과 VM 값을 출력(F-01의 근거).
- 위 도구는 저장소를 오염시키지 않도록 작업 후 삭제했으며, 본 보고서에 방법을 남긴다.

### 8.3 감사가 놓친 영역(한계 명시)

| 한계 | 설명 |
|------|------|
| 템플릿 내부 25건 | `DataTemplate`/`DataGrid` 컬럼 내부 바인딩은 아이템 타입 기준으로 해석해야 하므로 기계 검사에서 제외(수동 확인 결과 `GCodeBlock` 3개 컬럼은 정상) |
| **타입 불일치 미검출** | 경로 해석만 하므로 **F-01(문자열 아이템 ↔ int 속성)을 잡지 못했다.** 그래서 별도 런타임 프로브로 확인했다 — 이 유형은 사람 리뷰 또는 컴파일 바인딩(F-03)으로만 잡힌다 |
| 검증 범위 | 정적/headless 검증이며 실물 Grbl 컨트롤러 연결, 실제 창 표시(모달 동작), 시리얼 포트 열기 경로는 미검증 |
| 리비전 | 평가 시점 워크트리에 `GrblPilot.Core/Expressions` 수정이 있어, 해당 파일은 평가 대상 밖이다 |

---

## 9. 조치 이력 (2026-10-02) — P0~P2 전량 수행

확정된 방향: ① Avalonia 단일 헤드(WPF 헤드·FlaUI UI 테스트 폐기), ② 지역화를 리소스 사전으로 승격(ko-KR/en-US), ③ `ioSender.UITests` 삭제.

### 9.1 조치 후 실측

| 항목 | 조치 전 | 조치 후 |
|------|--------|--------|
| `GrblPilot.slnx` 빌드 | 오류 0 / 경고 2 (`NU1701`) | **오류 0** (WPF 제거로 `NU1701` 소멸) |
| `GrblPilot.Core.Tests` | 231 통과 | **231 통과** |
| `GrblPilot.IntegrationTests` | 106 통과 / 1 skip | **141 통과 / 1 skip** (+35: 회귀·배선·서비스·지역화 테스트) |
| 솔루션 프로젝트 수 | 7 | **6** (Avalonia 단일 헤드) |
| `MainWindow.axaml` | 496줄 | **116줄** (`GrblTabView` 353 + `StatusBarView` 44로 분리) |
| 컴파일 바인딩 | 비활성 | **활성** (`x:DataType` 27개 뷰) |
| 지역화 | 하드코딩 | **리소스 사전 201키 × 2언어**, 재시작 없이 전환 |
| 런타임 바인딩 경고 | 0건 | **0건** (headless 재측정) |

### 9.2 항목별 결과

| ID | 조치 | 검증 근거 |
|----|------|-----------|
| F-01 보레이트 콤보 | 항목을 `int`로, `SelectedItem` 바인딩 교정 | `ConnectionViewTests` — 값 표시 + 선택 반영 왕복 |
| F-02 매크로 편집 무동작 | `IMacroEditorService.IsAvailable` 도입, 미지원 시 버튼 비활성 + 툴팁 | `MacroExecuteViewTests` 2건 |
| F-03 컴파일 바인딩 | 플래그 활성 + `x:DataType` 전 뷰 적용 | 빌드가 오류 1건을 즉시 검출(매크로 `$parent` 바인딩) → 수정 |
| F-04 부팅 DI 중복 | `AddGrblPilotAvaloniaApp()` 단일 컴포지션 루트, E2E도 동일 사용 | E2E가 실제 `WindowService`/`ThemeService`/`UrlService`로 동작 |
| F-05 appsettings | `<None CopyToOutputDirectory>` + `Simulator` 섹션 기반 자동연결, 픽스처 상대경로 제거 | `App.axaml.cs`/`DebugAutoConnect` |
| F-06 WindowService 예외 | 미매핑 VM은 로그 후 무시(강등) | `WindowServiceTests` 3건 |
| F-07/R-1 부팅 코드 | 50줄 이하 메서드로 분리, 호스트 비블로킹 시작, `async void` 제거 | `App.axaml.cs` |
| F-08 ConsoleView 구독 | attach/detach + DataContext 변경 시 해제 | 코드 리뷰 |
| F-09 GCodeListView | 오버레이 XAML 선언, 데드 필드 제거, 문구 한국어화, 컨텍스트 메뉴 배선 | DataGrid 렌더링 테스트, 컨텍스트 메뉴 커맨드 연결 |
| F-10 서비스 견고화 | `ConfirmAsync` 재설계(버튼 인스턴스 사용), `AppConfigService` 잠금 + 저장 실패 로그 + 손상 파일 `.invalid` 보존, 컨버터 중복 제거 | `AppConfigServiceTests` 3건, `MessageBoxService` 재작성 |
| F-11 지역화 | `Locale/Strings.{ko-KR,en-US}.axaml` + `ILocalizationService` + `AppThemes`/`LocalizationService` 단일 설치 | `LocalizationServiceTests` 3건, 리소스 정합성 3건 |
| F-12 MainWindow 비대 | `GrblTabView`/`StatusBarView` 분리 | E2E 21건 전량 통과 |
| F-13 죽은 테스트 자산 | `ioSender.UITests` 삭제, 미테스트 서비스에 테스트 추가 | 서비스 테스트 12건 신규 |
| R-2 전역 네임스페이스 | `OffsetViewModel`에 네임스페이스 추가 | 바인딩 감사에서 정상 해석 |
| R-3 문서 드리프트 | `AGENTS.md`/`project-status.md`/본 문서 갱신 | 문서 diff |
| R-4 고아 뷰 | 의도된 "추후 구현" 스텁으로 유지(삭제 대신 명시) | `project-status.md` §3.1 |

### 9.3 조치 중 **새로 발견**한 결함 (감사가 놓친 유형)

| ID | 증상 | 근거 | 조치 |
|----|------|------|------|
| N-1 | **프로그램 목록이 빈 화면** — `Avalonia.Controls.DataGrid` 컨트롤 테마가 App.axaml에 없어 DataGrid가 아무것도 그리지 않음 | headless 렌더링 테스트가 `TextBlock` 0개를 반환 → 테마 추가 후 통과 | `AppThemes.Install()`로 Fluent + DataGrid 테마 단일 설치, `GCodeListViewTests`로 고정 |
| N-2 | 매크로 실행 확인창이 **결과와 무관하게 실행** (`ShowError`로 질문, 반환값 무시) | `MacroExecuteViewModel.ExecuteMacroAsync` | `IMessageBoxService.ConfirmAsync` 신설 + 거절 시 중단 |
| N-3 | "여기서부터 실행"이 확인 콜백 미설정 시 **확인 없이 실행** | `GCodeListViewModel.StartFromHereAsync`. 결함 | 메시지박스 폴백으로 변경, 거절 테스트 추가 |
| N-4 | GCode 목록의 전송/복사/중단점 커맨드가 **UI에서 도달 불가**(컨텍스트 메뉴 주석만 존재) | `GCodeListView.axaml` | 컨텍스트 메뉴 4개 배선 |
| N-5 | 앱 설정의 언어 목록이 ViewModel 배열(8개)과 ComboBox 항목(6개)이 **순서·개수 불일치** | `AppConfigViewModel.AvailableLanguages` vs `AppConfigView.axaml` | `SupportedCultures` 기반 `ItemsSource`로 일원화 |
| N-6 | 테스트 클래스 7곳이 `public Dispose()`를 두고 `IDisposable` 미구현 → **xUnit이 정리 로직을 호출하지 않음** | 빌드 경고 `xUnit1013` | `: IDisposable` 추가(경고 소멸, 정리 실제 수행) |

**N-1~N-6 검증 중 추가로 드러난 3건** (N-7은 배선 검증 테스트가, N-8·N-9는 그 검증 중 발견):

| ID | 증상 | 근거 | 조치 |
|----|------|------|------|
| N-7 | 컨텍스트 메뉴 4개 항목의 `Command`가 **런타임에 `null`** — `ContextMenu`는 논리 트리에 없어 DataContext를 상속받지 않는다. 즉 **N-4는 "컴파일만 통과한 미해결"이었다** | `ContextMenu_Items_AreBoundToTheViewModelCommands` 최초 실행 실패: `not to contain <null>s, but found several at indices {0,1,2,3}` | `DataContext="{Binding #BlocksGrid.DataContext}"` + `x:DataType` 명시 → 통과. 팝업 계열(`ContextMenu`/`Flyout`) 사용처가 앱 전체에서 이 1곳뿐임을 전수 확인 |
| N-8 | DataGrid가 `SelectionMode="Extended"`인데 선택 목록이 VM에 전달되지 않아 **다중 선택 전송/복사가 항상 1줄만 처리** | `DataGrid.SelectedItems`에는 공개 setter가 없어 바인딩 불가(N-4 조치 중 발견) | `BlocksGrid.SelectionChanged` → `vm.SelectedBlocks` 스냅샷 전달, `SelectedBlocks`를 비제네릭 `IList?`로 변경. 다중 선택 테스트 2건 |
| N-9 | 앱 시작 시 **언어 우선순위 역전** — appsettings를 나중에 적용해 사용자가 저장한 언어 선택을 매번 덮어씀 | `App.axaml.cs` 호출 순서(`ShowMainWindow` → `ApplyConfiguredCulture`) | 기본값(appsettings)을 ViewModel 생성 **이전**에 적용 → 저장된 선택이 최종 승자. `PersistedLanguage_IsApplied_WhenTheViewModelIsCreated` 등 4건 |

### 9.4 의도적으로 남긴 경계

| 항목 | 이유 |
|------|------|
| ViewModel의 `IMessageBoxService` 메시지 문자열(약 20곳)은 C# 리터럴 | 서비스 계약에 키를 넘기려면 인터페이스 변경이 필요하다. 다음 단계에서 `ILocalizationService`를 ViewModel에 주입해 이관하는 것이 자연스럽다 |
| XAML의 기술 토큰(축·프로토콜·단위: `X:`, `G28`, `mm/min`, `WCS:`, `Rx:`, 상태 기호)은 인라인 유지 | 번역 대상이 아니며, 남은 인라인 목록은 `LocalizationResourceTests`가 아니라 §9.4에 명시 |
| `PIDLogView`/`StepperCalibrationView`/`TrinamicView` 3개는 여전히 도달 불가 스텁 | 삭제 대신 "추후 구현"으로 명시 유지(이전 세션 결정 존중) |
| 모달 다이얼로그의 실제 표시·시리얼 포트 열기 | headless로 검증 불가 — 실기 확인 필요 |

---

## 10. 재평가 (2026-10-02, 워킹 트리)

> **대상**: 커밋되지 않은 워킹 트리 (`HEAD = 1c5df33` + §9 조치 미커밋분, `git status` 145건)
> **범위**: `GrblPilot.Avalonia.App` (66 파일) + 소비 계층 `GrblPilot.UI`
> **방법**: `dotnet build`/`dotnet test` 재실행, 소스 전수 대조, 리소스 키 기계 감사, 무반응 컨트롤 스캔
> **근거 등급**: `[실측]` 실행 결과 · `[정적]` 소스 대조 · `[추정]` 추론

### 10.1 실측 재현

| 항목 | 결과 |
|------|------|
| `dotnet build GrblPilot.slnx` | **오류 0** / 경고 **9** — 전체 재빌드(`--no-incremental`) 기준 `[실측]` |
| `dotnet test GrblPilot.Core.Tests` | **231 통과 / 0 실패** `[실측]` |
| `dotnet test GrblPilot.IntegrationTests` | **141 통과 / 0 실패 / 1 skip** `[실측]` |
| 500줄 초과 파일 | **0개** (최대 `Views/GrblTabView.axaml` 353줄) `[실측]` |
| 코드비하인드 실로직 | **2곳** (`ConsoleView` 103줄, `GCodeListView` 130줄) — 나머지 17개는 헤더+부트스트랩 50줄 `[실측]` |
| 리소스 키 정합성 | ko-KR 203 = en-US 203, XAML `{DynamicResource}` 사용 키 **누락 0** `[실측]` |
| DI 단일 컴포지션 루트 | 프로덕션·E2E가 `AddGrblPilotAvaloniaApp()` 공유 `[정적]` |
| `appsettings.json` 배포 | `bin/Debug/net9.0/`에 존재 `[실측]` |

§9의 조치 대부분은 코드에 실제로 살아 있음을 확인했다 — `ConsoleView` 구독 해제, `AppConfigService` 잠금·저장 실패 로그·손상 파일 `.invalid` 보존, 컨버터 중복 제거, 컴파일 바인딩 + `x:DataType`, `AppThemes` DataGrid 테마, `WindowService` 강등, `DebugAutoConnect` 설정 기반화, GCode 컨텍스트 메뉴 4개 배선.

### 10.2 문서 ↔ 코드 불일치 (조치 미반영)

| ID | 내용 | 근거 |
|----|------|------|
| **A-1** | **§9.3 N-5 "수정 완료"가 코드에 없다.** `AppConfigView`의 언어 콤보는 여전히 **6개 하드코딩 `ComboBoxItem` + `SelectedIndex="{Binding SelectedLanguageIndex}"`** 인데, `AvailableLanguages`는 `SupportedCultures`에서 오는 **2개**뿐이다. 결과: ① 인덱스 0 = "English"인데 `AvailableLanguages[0]` = `ko-KR` → **영어를 고르면 한국어가 적용**(앞의 두 항목이 뒤바뀜) ② 인덱스 2~5(日本語/中文/Deutsch/Français)는 `OnSelectedLanguageIndexChanged`의 범위 검사로 **무음 무시**되지만 `SelectedLanguageIndex`는 저장 → 재시작 시에도 무효 인덱스가 복원됨 ③ 뷰를 렌더하는 테스트가 없어 회귀가 고정되지 않음(`AppConfigViewModelTests`는 ViewModel만 검증) | `Views/AppConfigView.axaml:14-21`, `GrblPilot.UI/ViewModels/AppConfigViewModel.cs:62-63,188-193`, `Services/LocalizationService.cs:57` `[정적]` |
| **A-2** | **§6의 "SD 카드 … 버튼 `IsEnabled=\"False\"`"이 사실과 다르다.** `SDCardView`의 버튼 7개에는 `Command`도 `IsEnabled`도 없다 → 탭은 도달 가능하고 **버튼이 눌리지만 아무 일도 일어나지 않는다.** 실제로 비활성인 것은 `ProbingView`뿐 | `Views/SDCardView.axaml:11-13,21-24`, `Views/ProbingView.axaml:33-34` `[정적]` |
| **A-3** | `project-status.md` §4 "워킹트리: 수정·삭제 잔여 0건"은 실제와 다르다 — 현재 145건(수정·삭제·미추적). 본 문서의 §9 조치 전체가 미커밋 상태다 | `git status --short` `[실측]` |

### 10.3 실사용 결함

| ID | 증상 | 근거 | 권고 |
|----|------|------|------|
| **B-1** | **SD 카드 탭의 무반응 버튼 7개** (마운트/새로고침/업로드/실행/중지/삭제/되감기) — 눌러도 완전 무음 | `Views/SDCardView.axaml` `[정적]` | `ProbingView`처럼 `IsEnabled="False"` + "연결 후 활성화" 안내로 통일, 또는 커맨드 배선 |
| **B-2** | **툴바 ⚙(설정) 버튼이 무반응** — `Command` 없음. `MainViewModel`에 메인 탭 선택 커맨드가 없고 메인 `TabControl`도 `SelectedIndex`가 미바인딩이라 현재 상태로는 배선할 대상 자체가 없다 | `Views/MainWindow.axaml:60,73`, `GrblPilot.UI/ViewModels/MainViewModel.cs` `[정적]` | `MainTabIndex`(int) 추가 → `TabControl.SelectedIndex` 바인딩 + ⚙ → 설정 탭 |
| **B-3** | **지역화 누락(코드 생성 UI)** — `en-US`로 전환해도 다이얼로그 제목·버튼이 한국어로 남는다: `WindowService` 제목 "연결 설정"/"언어 설정", `MessageBoxService` 버튼 "확인"/"취소". 대응 리소스 키도 없다 | `Services/WindowService.cs:87,90`, `Services/MessageBoxService.cs:94,116` `[정적]` | `Window_ConnectionSettings` 등 키 추가 후 주입된 `ILocalizationService`로 조회 (§9.4에서 한 번 미룬 항목) |
| **B-4** | **잡 실행 중 메뉴바 전체가 비활성** — `<Menu IsEnabled="{Binding Job.IsNotRunning}">`가 File/Camera/Help/Language를 모두 감싼다 → 실행 중에는 위키·정보·**종료**도 열 수 없다 | `Views/MainWindow.axaml:16` `[정적]` | 비활성 범위를 파일 계열로 좁히고 Exit/Help는 항상 활성 |

### 10.4 검증 공백

| ID | 내용 |
|----|------|
| C-1 | **"런타임 바인딩 경고 0건"이 테스트로 고정되지 않았다** — `Avalonia.Logging.Logger.Sink`/`ILogSink` 검사가 통합 테스트에 없다(§8.2의 프로브는 저장소 밖 임시 도구였다). 컴파일 바인딩이 오타·경로 오류는 막지만, `DataTemplate` 내부(아이템 타입 기준) 경로는 여전히 런타임에만 드러난다 |
| C-2 | **뷰 렌더 테스트 공백** — UI 테스트는 Connection/GCodeList/MacroExecute/MainWindow/WindowService 5종뿐. `AppConfigView`·`SDCardView`·`ProbingView`·`WorkParametersView`·`THCMonitorView`·`MachinePositionView`는 렌더 검증이 없다(A-1·A-2·B-1이 정확히 이 공백에 해당) |
| C-3 | 리소스에는 6개 언어 키(`App_Japanese`/`App_German`/…)가 남아 있는데 서비스 `SupportedCultures`는 2개다 → "지원 언어"의 단일 진실 공급원이 갈렸다(A-1과 같은 뿌리) |

### 10.5 죽은 코드 / 미연결 (기존 문서와 일치)

- `MainViewModel.CurrentView` + `SwitchViewCommand` — Avalonia XAML 사용처 **0건** `[정적]`
- `MainViewModel.GCodeViewer`는 노출되지만 3D 서브탭은 자리표시자(`Render` 호출자 없음) `[정적]`
- 고아 뷰 3개(`PIDLogView`/`StepperCalibrationView`/`TrinamicView`) — XAML·`WindowService` 참조 **0건**, `project-status.md` §3.1 결정대로 유지 `[정적]`

### 10.6 종합

| 항목 | 이전(§9) | 재평가 |
|------|-----------|--------|
| 종합 등급 | B+ | **B+ 유지** — 기반·검증·테스트 수치는 실측 재현되나 "P0~P2 전량 수행"은 과대 기술 |
| 조치 반영률 | 100% (문서 주장) | **N-5 미반영 + §6 서술 오류** (§10.2) |
| 새로 확인된 실사용 결함 | — | **B-1~B-4** (모두 "무반응 컨트롤 / 문자열 고정" 계열) |

**권고 순서**

1. **A-1 (= N-5 실제 적용)**: `AppConfigView` 언어 콤보를 `ItemsSource="{Binding AvailableLanguages}"` + culture→표시명 `ItemTemplate`으로 교체하고, `AppConfigViewTests` 1건(선택 왕복: 인덱스 0 → `ko-KR` 적용, index 0 표시명 = "한국어") 추가.
2. **B-1·B-2**: SD 카드 버튼 비활성화(또는 배선), ⚙ 버튼 → `MainTabIndex` 배선.
3. **B-3**: 다이얼로그 제목/버튼 문자열 리소스화.
4. **C-1**: `ILogSink` 기반 "바인딩 경고 0건" 테스트를 통합 테스트에 고정.
5. **B-4**: 메뉴 비활성 범위 축소, **A-3**: `project-status.md` 워킹트리 상태 갱신.

---

## 11. 재평가 후 조치 이력 (2026-10-02)

§10의 권고를 전량 수행했다. 아래 수치는 조치 후 **재측정**한 값이다.

### 11.1 조치 후 실측

| 항목 | §10 (조치 전) | 조치 후 |
|------|--------------|---------|
| `dotnet build GrblPilot.slnx` | 오류 0 / 경고 9(전체 재빌드) | **오류 0 / 경고 9 — 변동 없음** (기존 `GCodeEmulator.cs`) |
| `GrblPilot.Core.Tests` | 231 통과 | **231 통과** |
| `GrblPilot.IntegrationTests` | 141 통과 / 1 skip | **150 통과 / 1 skip** (+9) |
| 앱 설정 언어 콤보 항목 수 | 6 (지원 2개) | **2 (`SupportedCultures`에서 파생)** |
| SD 카드 탭 활성 버튼 수 | 7 (전부 무반응) | **0** |
| 무반응 툴바 버튼 | 1 (⚙) | **0** |
| 코드 하드코딩 다이얼로그 문자열 | 4 | **0** (리소스 키 조회) |
| 런타임 바인딩 경고 0건 | 수동 프로브만 | **테스트로 고정** (`BindingWarningTests`) |

> ⚠️ **경고 수치 측정 주의** — 증분 빌드는 재컴파일하지 않은 프로젝트의 경고를 보고하지
> 않으므로 "경고 0개"로 보인다. 경고 수는 `dotnet build GrblPilot.slnx --no-incremental`로
> 측정해야 한다. 이번 조치로 경고는 늘지 않았고 줄지도 않았다 — 9건 모두 조치 대상이
> 아닌 `GrblPilot.Core/GCode/Viewer/GCodeEmulator.cs`(2026-09-30 최초 도입, 이후 미수정)의
> CS0649 7건 + CS0414 2건이다(미완성 흐름 제어 필드). §9.1의 "오류 0" 측정도 같은
> 증분 빌드 조건이었을 가능성이 있다.

### 11.2 항목별 결과

| ID | 조치 | 검증 |
|----|------|------|
| A-1 | `LanguageOption`(Code+Name) 신설 → `AppConfigViewModel.Languages`·`LanguageViewModel.Languages`가 `SupportedCultures`에서 파생. `AppConfigView` 콤보를 `ItemsSource="{Binding Languages}"` + `SelectedIndex`로 교체(하드코딩 6개 제거) | `AppConfigViewTests` 3건(항목 수 = 문화권 수, index 0 = "한국어", 선택 왕복 → `Apply("en-US")`), `AppConfigViewModelTests` 3건 |
| A-2 | §6의 SD 카드 서술을 사실로 정정(아래 B-1 조치와 동일 근거) | `SDCardViewTests` |
| A-3 | `project-status.md` §4를 "미커밋 변경 다수"로 정정 | 문서 diff |
| B-1 | `SDCardView` 버튼 7개 + 목록을 `IsEnabled="False"`로 비활성화(미구현 명시 주석) | `SDCardViewTests` — 모든 버튼이 비활성 |
| B-2 | `MainViewModel.MainTabIndex` + `OpenAppSettingsCommand`(=`AppSettingsTabIndex`) 추가, 메인 `TabControl.SelectedIndex` 바인딩, ⚙ 버튼에 커맨드 연결 | `MainWindowE2ETests.ToolbarSettingsButton_Selects_TheAppSettingsTab`(커맨드 비-널 + 실제 탭 전환) |
| B-3 | `ILocalizationService.GetString` 추가(Avalonia 구현은 `TryFindResource`), `WindowService`/`MessageBoxService`가 주입된 서비스로 제목·버튼 문자열 조회. 키 `Window_ConnectionSettings`/`Window_LanguageSettings`/`Common_Ok` 신설 | 두 서비스는 폴백 유지(무 DI 상황 안전), 키는 ko/en 양쪽에 존재 → 리소스 정합 테스트 통과 |
| B-4 | `<Menu IsEnabled=...>`를 제거하고 File 메뉴 항목으로 한정 → 실행 중에도 Help/Language/Exit 사용 가능 | 계획대로 동작(수동 근거: 바인딩 대상 축소) |
| C-1 | `CollectingLogSink`(`ILogSink`) + `BindingWarningTests` — MainWindow의 8개 탭을 모두 렌더하며 `LogArea.Binding` Warning↑ 수집. **자기점검 테스트**(깨진 바인딩을 실제로 잡는지) 포함 | 2건 통과 |
| C-2 | `AppConfigViewTests`(3) / `SDCardViewTests`(1) 신규 — A-1·B-1을 회귀 고정 | 통과 |
| C-3 | 미사용 언어 리소스 키 6개(`App_English`/`App_Korean`/`App_Japanese`/`App_ChineseSimplified`/`App_German`/`App_French`) 제거 → 지원 언어의 단일 진실 공급원은 `SupportedCultures` | `Cultures_Define_The_Same_Keys`·`Every_View_Key_Exists_In_Every_Culture` 통과 |

부수 정리: `Locale/Strings.*.axaml`에서 한 줄에 두 `<x:String>`이 붙어 있던 항목을 분리(가독성).

### 11.3 남긴 것

| 항목 | 이유 |
|------|------|
| `AppConfigViewModel.AvailableThemes`(public static) | 참조 0건인 기존 죽은 멤버. 이번 결함과 무관해 삭제하지 않고 §10.5에 기록만 한다 |
| `MainViewModel.CurrentView`/`SwitchViewCommand` | 동일 — 미연결 상태 유지(§10.5) |
| §9.4의 "ViewModel 메시지 문자열 C# 리터럴" 경계 | 이번 조치 대상은 **서비스 계층** 문자열이었다. ViewModel 계층 문자열 이관은 별도 과제로 남긴다 |
| 워킹트리 커밋 | 이 문서를 포함한 §9·§10·§11 조치 전체가 여전히 미커밋이다(`project-status.md` §4에 명시) |

---

## 12. SD 카드 UI 제거 (2026-10-02)

**결정**: SD 카드 화면은 필요하지 않으므로 **UI 계층에서 전면 삭제**한다(사용자 지시).

### 12.1 삭제 범위

| 대상 | 내용 |
|------|------|
| 뷰 | `Views/SDCardView.axaml` + `SDCardView.axaml.cs` **삭제** |
| 탭 | `MainWindow.axaml`의 `SD 카드` `TabItem` 제거 → 메인 탭 **8개 → 7개** |
| 리소스 | `Main_SDCard`, `SD_Mount`, `SD_Upload`, `SD_Run`, `SD_Stop`, `SD_Rewind`, `SD_EmptyList`, `SD_RequiresConnection` — ko/en 양쪽에서 제거(키 200 → 192, 정합 유지) |
| 테스트 | `GrblPilot.IntegrationTests/UI/SDCardViewTests.cs` **삭제** (IntegrationTests 150 → 149 통과) |
| 인덱스 | `MainViewModel.AppSettingsTabIndex` **7 → 6**, 탭 순서 계약을 XML 주석으로 명시 |

### 12.2 삭제하지 않은 것 (의도)

| 대상 | 이유 |
|------|------|
| `GrblPilot.Core/Grbl/GrblConstants.cs`의 `CMD_SDCARD_*`(`$FM`, `$F`, `$F+`, `$FR`, `$F=`, `$FD=`, `$F<=`) | GrblHAL **프로토콜 명령**이다. UI와 무관하게 유지해야 한다 |
| `GrblStateReport.SDCardStatus` / `SDCardMountStatus`, `GrblStateParser`의 SD 마운트 파싱, `GrblFirmwareInfo.HasSDCard` | 컨트롤러가 **보고하는 상태**를 파싱하는 경로. SD UI가 없어도 응답 파싱은 계속 유효하다 |
| `GrblPilot.Core.Tests/Grbl/GrblFirmwareInfoTests.cs`의 `HasSDCard` 검증 | 위 파싱 계약을 고정하는 테스트 |

> 즉 삭제는 **화면 계층 한정**이다. 실수로 프로토콜/파싱까지 지우면 컨트롤러 응답을
> 놓치게 되므로, `SDCard` 문자열이 Core에 남아 있는 것은 정상이다.

### 12.3 이 절로 대체되는 이전 항목

| 이전 항목 | 상태 |
|-----------|------|
| §10.2 A-2 (`SDCardView` 서술 불일치) | **소멸** — 대상 뷰가 없다 |
| §10.3 B-1 (무반응 버튼 7개) | **소멸** — 뷰 삭제 |
| §10.4 C-2의 `SDCardView` 렌더 테스트 공백 | **소멸** |
| §11.2의 A-2·B-1·C-2 조치(버튼 비활성화 + `SDCardViewTests`) | **폐기** — 삭제가 더 단순한 해결 |

### 12.4 후속 조치 필요

- **메인 탭 인덱스 취약성**: `MainViewModel.AppSettingsTabIndex`와 `MainWindowE2ETests`
  (`SelectedIndex = 5`/`3`, `ItemCount == 7`)가 XAML의 탭 **순서에 의존**한다. 이번에
  숫자를 갱신하고 계약을 주석으로 명시했지만, 탭을 다시 바꾸면 같은 방식으로 깨진다.
  탭 인덱스를 상수로 승격하는 편이 안전하다(사용자 선택에서 제외되어 이번엔 미적용).

### 12.5 조치 후 실측

| 항목 | 결과 |
|------|------|
| `dotnet build GrblPilot.slnx` | **오류 0** / 경고 0 (증분) |
| `GrblPilot.Core.Tests` | **231 통과** |
| `GrblPilot.IntegrationTests` | **149 통과 / 1 skip** (`SDCardViewTests` 1건 감소) |
| 메인 탭 수 | **7** (`MainWindow_Contains_TabControl`이 7로 고정) |
| UI 계층의 SD 참조 | **0건** (`GrblPilot.Avalonia.App`·`GrblPilot.UI`·`GrblPilot.IntegrationTests`) |

---

## 13. Core 경고 정리와 그 과정에서 드러난 결함 (2026-10-02)

**목표**: §11.1이 남긴 Core 빌드 경고 9건(`GrblPilot.Core/GCode/Viewer/GCodeEmulator.cs`)을 정리하고,
참조 0건인 죽은 멤버 3건을 제거한다.

### 13.1 경고 9건의 실제 내용

| 경고 | 대상 | 성격 |
|------|------|------|
| CS0414 ×2 | `_spindleState`, `_retractPosition` | 상수만 대입되고 **읽히지 않음** |
| CS0649 ×7 | `FlowStackEntry.{Label,Op,Expr,Repeats,Skip,Handled}`, `Subroutine.Label` | **한 번도 대입되지 않음** (O-word 흐름 제어 미구현 스캐폴딩) |

> 같은 블록의 `_feedrate`/`_spindleRpm`/`_coolantState`는 경고가 **없었다.** CS0414는
> *상수만* 대입되는 필드에만 발생하고, `_coolantState`는 `|=`(읽기 포함)로만 갱신되기 때문이다.
> 즉 경고는 "죽은 코드"가 아니라 **"읽는 쪽이 없는 상태"**를 가리키고 있었다.

### 13.2 조치

| 대상 | 조치 |
|------|------|
| `_spindleState` | 그대로 두고 **읽는 공개 프로퍼티**를 추가 → 경고 소멸 + 상태가 관측 가능해짐 |
| `_feedrate`, `_spindleRpm`, `_coolantState` | 함께 `Feedrate`/`SpindleRpm`/`CoolantState` 프로퍼티로 노출(집합의 일관성) |
| `_retractPosition` | **삭제** — R-plane 값은 이미 `RunAction.IsRetract`로 전달되며 읽는 곳이 없다. `G80` 케이스는 주석과 함께 no-op으로 정리 |
| `FlowStackEntry`, `Subroutine` | 필드 → **프로퍼티**로 바꾸고 "흐름 제어 미구현" 주석 명시 (값과 의도를 유지하면서 CS0649 제거) |

### 13.3 그 과정에서 **새로 발견한 결함** (테스트가 잡아냄)

| ID | 증상 | 근거 |
|----|------|------|
| **N-10** | **에뮬레이터가 피드·스핀들 속도를 절대 알 수 없었다.** 파서는 F/S에 **기본 `GCodeToken`**을 만들었고(`GCodeParser.cs:140,153`), 에뮬레이터는 **`GCFeedrate`/`GCSpindleRPM` 타입**을 패턴 매칭했다(`GCodeEmulator.cs:239,242`). `new GCFeedrate(...)`/`new GCSpindleRPM(...)` **생성처가 리포지토리에 0건**이라 두 타입은 죽은 코드였고, 매칭은 영원히 실패했다 |

**왜 지금까지 안 보였나**: 기존 에뮬레이터 테스트는 **좌표만** 확인했다
(`Emulator_G1Move_EndsAtRequestedCoordinates`). 피드·스핀들 상태를 확인하는 테스트가 없었다 —
§2.5에서 DRO 위치 결함이 가려졌던 것과 같은 유형이다.

**수정**: 파서가 구체 타입을 생성하도록 변경(`GCFeedrate`/`GCSpindleRPM`). 스핀들 인덱스
(`S…$n`)는 아직 파싱하지 않으므로 `-1`(미지정)을 전달한다.
회귀 테스트 `GCodeEmulatorStateTests` 5건이 `F`/`S`/`M3`/`M4`/`M5`/`M7`/`M8`/`M9`/`G18`/`G91`의
상태 반영과 런 간 초기화를 고정한다.

### 13.4 죽은 멤버 3건 제거

| 대상 | 위치 | 근거 |
|------|------|------|
| `AvailableThemes` (public static) | `AppConfigViewModel` | 리포지토리 전체 참조 0건. 테마 선택은 라디오 버튼(`IsDarkTheme`)이 담당 |
| `CurrentView` | `MainViewModel` | 참조 0건 |
| `SwitchView` → `SwitchViewCommand` | `MainViewModel` | 위 프로퍼티만 갱신하는 폐루프. 호출자 0건 |

### 13.5 조치 후 실측

| 항목 | §12 | §13 |
|------|-----|-----|
| `dotnet build GrblPilot.slnx --no-incremental` | 오류 0 / 경고 9 | **오류 0 / 경고 0** |
| `GrblPilot.Core.Tests` | 231 통과 | **236 통과** (+5: `GCodeEmulatorStateTests`) |
| `GrblPilot.IntegrationTests` | 149 통과 / 1 skip | **149 통과 / 1 skip** |
| Core 500줄 초과 파일 | 0개 | **0개** (`GCodeEmulator.cs` 352줄) |

> §11.1의 "경고 9건, 변동 없음"은 이 절로 대체된다. 이제 전체 재빌드 기준 **경고 0**이다.

---

## 14. 앱 실행 검증에서 발견한 결함 3건 (2026-10-02)

앱을 실제로 띄워(=GrblSimulator를 포트 2324로 기동 + Debug 자동 연결) 확인하는 과정에서
드러난 3건을 수정했다. 모두 **테스트가 없던 곳**에서 나왔다.

### 14.1 발견과 수정

| ID | 증상 | 근거 | 수정 |
|----|------|------|------|
| **D-1** | **File ▸ 열기 / 툴바 📂가 프로그램 목록을 채우지 않는다.** 드래그&드롭으로만 목록이 채워졌다 | `MainWindow.axaml:20,54` → `Job.LoadFileCommand` → `JobRunner.LoadFileAsync`뿐. `GCodeListViewModel.Blocks`는 `HandleFileDrop`(드롭 경로)에서만 채워짐 | 러너를 단일 원본으로: `IJobRunner`에 `Lines`/`TotalLines`/`FileChanged` 추가, `GCodeListViewModel`이 이벤트로 목록 재구성 |
| **D-2** | **진행률이 항상 0%이고 `/0`으로 표시된다** | `JobViewModel.TotalLines`에 값을 넣는 코드가 **없다**(`UnloadFile`의 0 대입뿐). 디버그 로그가 126줄 파일에 대해 `0 lines`를 찍었다 | `FileChanged`에서 러너 값으로 설정 + `ProgressPercent`/`Title` 변경 통지 연결 |
| **D-3** | **상태 폴링이 없다** — DRO·리미트/신호·버퍼가 🔄 수동 새로고침 때만 바뀐다 | `StatusViewModel` 주석은 "the status polling loop"를 갱신원으로 적었지만 **루프가 존재하지 않음**(`DispatcherTimer`/`IHostedService`/`PeriodicTimer` 전무). 시뮬레이터 로그도 최초 1회만 `STATUS_REPORT` | `StatusPollingService`(`BackgroundService`, 250ms, 4 Hz) 추가 → `AddGrblPilotAvaloniaApp()`에 등록 |

부수 정리:

| 대상 | 내용 |
|------|------|
| `JobViewModel.GCodeLines` | 참조 0건인 미사용 컬렉션 — 제거(목록은 `GCodeListViewModel.Blocks`가 담당) |
| `IJobRunner.Unload()` | 추가. 이전에는 파일을 닫아도 러너에 프로그램이 남아 `Start`가 옛 파일을 실행할 수 있었다 |
| `GCodeListViewModel` | `IDisposable` 구현 — 싱글톤 러너에 Transient ViewModel이 구독을 누적하지 않도록 해제 |

### 14.2 실기 검증 (앱 실행 + GrblSimulator:2324)

| 검증 | 결과 |
|------|------|
| 자동 연결 | 시뮬레이터 로그 `Client connected` + TCP `Established` |
| **D-2** | 수정 전 로그 `[DEBUG] GCode loaded: 0 lines` → 수정 후 **`126 lines`** (126줄 픽스처) |
| **D-3** | 시뮬레이터 로그에 **초당 4회 `RT: STATUS_REPORT` 지속**(250ms 주기와 일치) |
| 안정성 | 폴링 도입 후 예외 로그 0건, 창·연결 유지(163 MB) |

### 14.3 회귀 테스트

| 테스트 | 고정하는 것 |
|--------|------------|
| `JobViewModelTests.JobViewModel_LoadFile_SetsTotalLines_FromTheRunner` | 실제 파일 로드 후 `TotalLines` = 4 (이전에는 리플렉션으로 값을 넣어 결함을 가렸다) |
| `JobViewModelTests.JobViewModel_UnloadFile_ClearsTotalLines` | 언로드가 러너까지 비운다 |
| `GCodeListViewModelTests.FileChanged_Rebuilds_The_Listing_From_The_Runner` | 메뉴 열기 경로도 목록을 채운다 |
| `GCodeListViewModelTests.FileChanged_WithNoProgram_Clears_The_Listing` | 언로드 시 목록 비움 |
| `StatusPollingServiceTests` (3건) | 연결 시 폴링·비연결 시 무요청·1회 실패 후 지속 |

### 14.4 조치 후 실측

| 항목 | §13 | §14 |
|------|-----|-----|
| `dotnet build GrblPilot.slnx` | 오류 0 / 경고 0 | **오류 0 / 경고 0** |
| `GrblPilot.Core.Tests` | 236 통과 | **236 통과** |
| `GrblPilot.IntegrationTests` | 149 통과 / 1 skip | **155 통과 / 1 skip** (+6) |
| 실기 확인 | — | 자동 연결·파일 로드(126줄)·상태 폴링 4 Hz |

### 14.5 남은 관찰 (미조치)

| 항목 | 내용 |
|------|------|
| 폴링 주기 | 250ms(4 Hz)로 고정. 사용자 설정(설정 화면 노출)은 아직 없다 |
| `JobViewModel.ConsoleOutput` | 참조 0건인 미사용 컬렉션 — 이번 범위 밖이라 유지 |
| 실기 미검증 | 조그/스핀들/쿨런트 명령의 실제 모션, 잡 실행 중 진행률 갱신, 다이얼로그 모달 동작은 수동 확인 필요 |

---

## 15. E2E 테스트 환경과 디버그 시스템 (2026-10-02)

**목표**: 실제 통신 경로를 도는 자동화 UI 테스트와, 실패를 즉시 진단할 수 있는 디버그 시스템.

### 15.1 확정된 방향

| 결정 | 선택 | 근거 |
|------|------|------|
| E2E 통신 경로 | **in-process 시뮬레이터 + 실제 TCP** | 외부 의존 없이 실제 `TelnetCommunicationStream`·소켓·프로토콜을 검증 |
| 디버그 시스템 | **테스트 아티팩트 + 통합 로그 싱크** | 실패 1건을 파일만 보고 재현 없이 진단 |
| 프로젝트 구성 | **새 `GrblPilot.E2ETests`** | 느린 실기 경로 테스트를 모의 기반 통합 테스트와 분리 |

### 15.2 구성

```
GrblPilot.E2ETests/                      # net9.0, GrblSimulator·앱·UI·Core 참조
├── TestApp.axaml / TestAppBuilder.cs   # headless + Skia(스크린샷용) — 실제 앱과 동일 테마/리소스
├── E2ECollection.cs                    # 시나리오 직렬화 (전역 Logger.Sink·창·호스트 공유)
├── Support/
│   ├── SimulatorFixture.cs             # TcpGrblServer를 임시 포트로 in-process 기동
│   ├── E2ESession.cs                   # 시뮬레이터 + 실제 호스트 + 창, 연결·상태 덤프·스크린샷
│   ├── E2EInput.cs                     # 클릭·타이핑·프레임 펌프·WaitFor
│   ├── VisualQuery.cs                  # 렌더 트리 조회(TextBlock 텍스트 등)
│   ├── LogCapture.cs                   # 통합 로그 싱크(Avalonia 경고↑ + 앱 Trace + 시뮬레이터)
│   ├── CaptureLogger.cs                # 카테고리를 붙이는 MEL 어댑터
│   ├── E2EArtifacts.cs                 # 실패 시 디버그 번들 작성
│   └── E2ETestBase.cs                  # RunScenario — 세션 수명 + 실패 시 번들
└── Scenarios/                          # Connect / ProgramList / Jog / Mdi / Language / Artifact
```

### 15.3 자동화 UI 시나리오 (10건, 약 6초)

| 시나리오 | 검증하는 것 |
|----------|-------------|
| `ConnectE2ETests.ToolbarConnect_…` | 툴바 🔌 **클릭** → 실제 TCP 연결 → 상태 보고 수신 |
| `ConnectE2ETests.ConnectedState_IsRendered…` | 상태 표시줄에 `Idle`이 **렌더**됨 |
| `ConnectE2ETests.DisconnectedRun_…` | 연결하지 않으면 `Unknown` 유지(가짜 활성 상태 방지) |
| `ProgramListE2ETests.LoadingAFile_…` | 파일 로드 → 진행률 총계 + 목록 + **렌더된 그리드에 라인 표시** |
| `ProgramListE2ETests.UnloadingAFile_…` | 언로드가 목록·총계를 함께 비움 |
| `JogE2ETests.JogXPlus_MovesTheMachine_…` | 배선된 누름 명령 실행 → **`$J=` 전송** → DRO가 따라옴 |
| `JogE2ETests.HoldingTheButton_JogsContinuously_…` | 누름 → 상태 `Jog` 유지(연속 이동) → 뗌 명령 → `JOG_CANCEL`로 정지 |
| `JogE2ETests.HoldingTheButton_InStepMode_…` | 1 mm 스텝에서 누름 3회(홀드/키 반복) → 이동은 **1회**, 뗌에도 취소 없음 |
| `JogE2ETests.StepSelector_MapsToTheStepDistances` | 콤보 첫 항목 = 연속, 마지막 항목 = 10 mm |
| `MdiE2ETests.TypingInTheMdiBox_…` | MDI **타이핑** → 전송 클릭 → 시뮬레이터가 라인 수신 + 응답 이력 |
| `LanguageE2ETests.SwitchingLanguage_…` | 언어 전환이 **화면 문자열**을 다시 렌더 |
| `ArtifactE2ETests.Bundle_Contains…` | 디버그 번들에 예외·로그·상태·**실제 PNG** 포함 |
| `ArtifactE2ETests.FailingScenario_…` | 실패 시 번들이 남고 **원래 예외가 그대로** 전파 |

### 15.4 디버그 시스템

**통합 로그 싱크(`LogCapture`)** — 한 파일에 세 스트림을 모은다:
Avalonia 프레임워크(경고↑, Layout/폰트 잡음 제외) · 앱 진단(`IDiagnosticsService`, Trace까지) · 시뮬레이터 프로토콜 로그.
연속 중복은 `(xN)`으로 접는다.

**실패 시 디버그 번들** (`E2ETestBase.RunScenario`가 자동 작성, 경로는 테스트 출력에 표시):

| 파일 | 내용 | 크기 예 |
|------|------|--------|
| `failure.txt` | 예외 전체(스택) | 1 KB |
| `state.txt` | 연결·Grbl 상태·기계/작업 좌표·신호·버퍼·잡 진행·목록 개수·언어 | 0.4 KB |
| `log.txt` | 통합 로그 | ~1 KB (필터링 전 1.8 MB → 노이즈 제거) |
| `screen.png` | 실패 시점의 **실제 렌더 프레임**(Skia) | 56 KB |

위치: `%TEMP%\grblpilot-e2e\<시나리오>-<시각>` (또는 `GRBLPILOT_E2E_ARTIFACTS`), 최신 경로는 `LATEST.txt`.

**수동 디버깅 런처**: `pwsh tools/run-app-with-simulator.ps1` —
시뮬레이터(기본 2324) → 앱 순으로 띄우고 `simulator.log`/`app.log`를 남기며, `-Stop`으로 정리한다.
(§14에서 수동으로 알아낸 "시뮬레이터 먼저 + 앱 stdout 리다이렉트" 절차를 자동화한 것.)

### 15.5 이 환경이 실제로 회귀를 잡는지 검증

`AddHostedService<StatusPollingService>()` 등록을 **일부러 주석 처리**하고 E2E를 실행:

| 상태 | 결과 |
|------|------|
| 폴링 정상 | 10/10 통과 (6초) |
| 폴링 비활성 | **3건 실패** — 연결·상태 렌더·조그(DRO 의존). 각 10초 타임아웃 후 디버그 번들 생성 |

즉 시나리오는 "명령을 호출했는지"가 아니라 **"기계가 움직이고 화면이 바뀌었는지"**를 본다.
복구 후 재실행 10/10 통과.

### 15.6 실행

```bash
dotnet test GrblPilot.E2ETests                 # 외부 준비 없음 (시뮬레이터 in-process)
pwsh tools/run-app-with-simulator.ps1         # 수동 디버깅
pwsh tools/run-app-with-simulator.ps1 -Stop   # 정리
```

### 15.7 남은 것

| 항목 | 내용 |
|------|------|
| 실기 한계 | 시뮬레이터는 이상적 응답만 한다. 실기 펌웨어·시리얼 타임아웃·알람 복구는 여전히 수동 영역 |
| 미검증 UI | 파일 선택 대화상자, 콤보 팝업, 모달 다이얼로그는 headless에서 다루지 않았다 |
| 스크린샷 시각 비교 | PNG를 저장만 하고 기준 이미지와 비교하지 않는다(픽셀 diff는 CI 인프라 필요) |
| 시뮬레이터 위치 | `GrblSimulator`는 여전히 솔루션 미포함(참조로만 빌드). 솔루션 편입 여부는 별도 결정 |

---

## 16. 잡 실행 실기 검증에서 발견한 결함 2건 (2026-10-03)

§14.5가 "실기 미검증"으로 남겨 둔 **잡 실행 경로**를 실제로 돌려 본 결과다.
시뮬레이터를 2324 포트로 띄우고 Debug 자동 연결 후 UI를 직접 클릭·타이핑해 확인했다.

### 16.1 발견과 수정

| ID | 증상 | 근거 | 수정 |
|----|------|------|------|
| **D-4** | **프로그램을 열어도 `▶ 사이클 시작` 버튼이 비활성이라 잡 패널에서 잡을 시작할 수 없다** | 파일 로드 후 UI Automation 실측 `enabled=False`(상태 Idle, 126줄 로드 완료). `Button.IsEnabled`는 `Job.CanStart`(= `State == Idle && FilePath != ""`)에 바인딩되는데, `FilePath`가 `[ObservableProperty]`이면서 **`CanStart` 변경 통지를 갖지 않았다**. 로드는 `FilePath`만 채우고 러너는 Idle 그대로라 `State` setter도 아무것도 올리지 않는다 → 바인딩이 다시 평가되지 않음 | `JobViewModel._filePath`에 `[NotifyPropertyChangedFor(nameof(CanStart))]` 추가 |
| **D-5** | **빈 줄이 있는 프로그램은 그 줄에서 잡이 죽는다**(진행률 5%에서 정지) | 시뮬레이터 로그: 픽스처 6줄(`G0 Z10`까지) 전송 후 **더 이상 `LINE` 없음**. 7번째 줄이 빈 줄인데 `GrblProtocol.SendLineAsync`가 `IsNullOrEmpty`면 **전송하지 않고 반환**한다. 그런데 `GCodeStreamer`는 `ok`를 30초 대기하다 `TimedOut` → `JobState.Error`. 실기 grbl은 빈 줄에도 `ok`를 주므로(동기화 목적) 파일 쪽은 정상이다 | `GCodeStreamer.SendAndAwaitAckAsync`가 공백 줄을 **전송 없이 `Acknowledged`로 처리** |

### 16.2 실기 검증 (앱 실행 + GrblSimulator:2324)

| 검증 | 결과 |
|------|------|
| 자동 연결 | 시뮬레이터 `Client connected` + 초당 4회 `RT: STATUS_REPORT` 유지 |
| MDI 왕복 | UI에 `G0 X10` 입력 → Send → 시뮬레이터 `LINE: G0 X10` → `ok` → **DRO X 0.000 → 10.000** |
| **D-4** | 수정 후 UI Automation `▶ 사이클 시작 enabled=True` |
| **D-5** | 버튼 클릭 → 126줄 전량 스트리밍(시뮬레이터 수신 121줄 = 126 − 빈 줄 5) → 진행률 **126/126**, 마지막 줄 `M30`까지 전송 |
| 최종 상태 | DRO X 24.000 / Y 24.000 / Z 10.000, 주축 1000 RPM, `상태: Idle` (스크린샷으로 확인) |

### 16.3 회귀 테스트

| 테스트 | 고정하는 것 |
|--------|------------|
| `JobViewModelTests.JobViewModel_LoadFile_NotifiesCanStart` | 로드가 `CanStart` 통지를 올린다 |
| `JobViewModelTests.JobViewModel_UnloadFile_NotifiesCanStart` | 언로드가 버튼을 다시 끈다 |
| `MainWindowE2ETests.GrblTab_CycleStartButton_EnablesAfterFileLoad` | 실제 뷰 배선에서 로드 후 `IsEnabled == true` (headless) |
| `GCodeStreamerTests.BlankLine_IsAcknowledged_WithoutWaiting` | 공백 줄은 전송도 대기도 하지 않는다 |
| `JobRunnerTests.StartAsync_BlankLines_DoNotStallTheJob` | 빈 줄 섞인 프로그램이 완주한다 |

### 16.4 조치 후 실측

| 항목 | §14/§15 | §16 |
|------|---------|-----|
| `dotnet build GrblPilot.slnx` | 오류 0 / 경고 0 | **오류 0 / 경고 0** |
| `GrblPilot.Core.Tests` | 236 통과 | **238 통과** (+2) |
| `GrblPilot.IntegrationTests` | 155 통과 / 1 skip | **158 통과 / 1 skip** (+3) |
| `GrblPilot.E2ETests` | 10 통과 | **10 통과** |

### 16.5 남은 관찰 (미조치)

| 항목 | 내용 |
|------|------|
| **공구 교체(M6)** | `JobState.AwaitingToolChange`가 선언만 되어 있고 구현·참조가 없다. 픽스처의 `T1 M6`은 시뮬레이터가 그냥 `ok`로 넘어가지만, 실기에서 수동 공구 교체를 요구하는 펌웨어(`$341`)에서는 같은 방식의 정지가 예상된다 |
| 주석 줄 | 빈 줄과 달리 `( ... )` 주석은 그대로 전송한다. 펌웨어는 `ok`를 주므로 동작하지만, 전송량 절감(§"strip comments") 옵션은 없다 |
| `JobViewModel.State` 표시 | 잡 상태(`Completed`/`Error`)를 화면에 텍스트로 보여 주는 곳이 없다. 진행률·`/126` 표시로만 유추할 수 있다 |
| 실기 한계 | 시뮬레이터는 이상적 응답만 한다. 위 검증도 시뮬레이터 기준이다 |

---

## 17. 수동 공구 교체(M6) 지원 (2026-10-03)

§16.5에 미조치로 남겨 둔 **공구 교체**를 구현하고, 그 과정에서 드러난 결함 2건을 함께 고쳤다.
착수 계기는 E2E로 잡 실행 경로를 돌리면서였다.

### 17.1 만든 것 (D-6)

| 계층 | 내용 |
|------|------|
| Core | `JobRunner`가 상태 보고(`GrblStates.Tool`)를 보면 `JobState.AwaitingToolChange`로 정지. 그 상태에서는 ack 대기를 타임아웃으로 끝내지 않고 계속 기다린다(`keepWaitingWhenLate`). `ResumeAsync`가 이 상태를 처리해 **공구 ack(0xA3, `ToolAckAsync`)** 를 보낸다 |
| UI | 잡 바에 `Job_ToolChangePrompt`("⚠ 공구를 교체한 뒤 사이클 시작을 누르세요") 표시. `CanStart`·`CanStop`이 공구 교체 대기 상태를 포함하고, `IsNotRunning`(파일 메뉴)은 이 상태를 진행 중으로 본다 |
| 시뮬레이터 | M6에서 `Tool` 상태로 들어가 **ok를 보류**하고, 0xA3을 받아야 ok를 보낸다(grblHAL과 동일) |
| 문자열 | `Locale/Strings.ko-KR.axaml`, `Strings.en-US.axaml` |

원리는 실기 grblHAL과 같다: 컨트롤러가 M6 줄을 붙잡고 있는 동안 ack가 오지 않아 stop-and-wait가
자연히 멈추고, 운전자가 공구를 바꾼 뒤 사이클 시작을 누르면 앱이 0xA3을 보내 그 줄이 풀린다.

### 17.2 그 과정에서 나온 결함 2건 (D-6 후속)

| ID | 증상 | 근거 | 수정 |
|----|------|------|------|
| **D-6a** | **공구 교체 중 사이클 시작 버튼이 눌리지 않는다** — 눌러야 ack가 나가는데 그 버튼이 죽는다 | E2E 실측 `IsEnabled=True`인데 `IsEffectivelyEnabled=False`. `StartJobAsync`는 **잡 전체 실행을 await**하는데 `[RelayCommand]`(취소 가능)이라 실행 중에는 `AsyncRelayCommand.CanExecute`가 false → 버튼이 비활성 | `[RelayCommand(AllowConcurrentExecutions = true)]` |
| **D-6b** | **그 버튼을 누르면 재개가 아니라 잡이 중단된다**(정지 후 진행률 40%에서 영구 정지) | `GCodeStreamer` 임시 추적으로 확인: M6 전송 200ms 뒤 `Detach()`가 `JobRunner.RunAsync`의 `finally`에서 실행됨 = **실행 루프가 취소로 종료**. 취소 가능한 `AsyncRelayCommand`는 **다시 호출될 때 이전 실행의 토큰을 취소**하므로, 그 토큰을 그대로 러너에 넘기면 두 번째 사이클 시작(= ack)이 자기가 이어야 할 잡을 죽인다 | 잡 패널 명령(시작·일시정지·정지·되감기)에서 **호출별 토큰을 러너에 넘기지 않는다**(`CancellationToken.None`). 잡 수명은 러너가 소유하고 `StopAsync`가 끝낸다 |

### 17.3 실기 검증 (E2E 시나리오 1건 + 확인용 하네스 개선)

| 검증 | 결과 |
|------|------|
| E2E `ToolChangeE2ETests` | 파일 로드 → 사이클 시작 → **AwaitingToolChange 정지**(상태 `Tool`, 안내 문구 표시, 정지 버튼 사용 가능) → 다시 사이클 시작 → `TOOL_ACK` → **5/5줄 완주** |
| 하네스 | 잡 바 버튼이 시각적 중심과 hit test가 어긋나 클릭이 창에 먹히던 문제를 `E2EInput.HitPoint`(hit test로 클릭 지점 결정)로 해결. 시뮬레이터 로그에 툴 ack 분기 결과를 남긴다 |
| 회귀 테스트 | Core 3건(정지·재개·정지 중 중단), 시뮬레이터 1건(0xA3 전에는 ok 없음), 통합 5건(VM 파생 속성·재개 라우팅·버튼 가용성·실행 취소 금지·프로토콜 스택 시나리오), E2E 1건 |

### 17.4 조치 후 실측

| 항목 | §16 | §17 |
|------|-----|-----|
| `GrblPilot.Core.Tests` | 238 통과 | **241 통과** (+3) |
| `GrblPilot.IntegrationTests` | 158 통과 / 1 skip | **163 통과 / 1 skip** (+5) |
| `GrblSimulator.Tests` | 87 통과 | **88 통과** (+1) |
| `GrblPilot.E2ETests` | 10 통과 | **11 통과** (+1) |

### 17.5 남은 관찰 (미조치)

| 항목 | 내용 |
|------|------|
| **D-7 (조치 완료 2026-10-04)** | **연결 직후 설정 동기화 중에 잡을 시작하면 ack가 뒤바뀐다.** 앱은 연결하면 `$I+`·`$ES`·`$$`·`$EG`를 연달아 보내는데, 이들도 `ok`로 응답한다. `GCodeStreamer`는 "아무 ok"나 대기 중인 줄의 ack으로 세므로, 그 사이에 잡을 시작하면 설정 응답의 `ok`가 프로그램 줄의 ack가 되어 스트림이 어긋난다. **실사용 재현(앱 + 시뮬레이터)**: 자동 연결 → `DebugAutoConnect`가 `test_gcode.nc`(126줄)를 적재 → 곧바로 사이클 시작 → 잡이 7번째 줄에서 멈추고 ▶ 버튼이 비활성(`canStart=False`)이라 눌러도 반응이 없었다(수신 루프가 함께 죽은 D-8 탓도 있었다). **조치**: `ICommandArbiter`(Core, `SemaphoreSlim(1,1)`)로 `ok`로 답하는 명령을 직렬화했다 — `SendLineAsync`는 전송 구간만, `SendAndCollectAsync`/`SendAndWaitAsync`는 대화 전체를 점유한다. 컨트롤러가 순서대로 답하므로 전송 시점에 다른 대화가 없으면 그 `ok`는 그 줄의 것이다. 실시간 바이트(`?`, 피드 홀드, 리셋)는 일부러 이 경로를 쓰지 않는다(급하고 `ok`로 답하지 않는다). 겸사 `SendAndCollectAsync`가 상태 보고(`<…>`)·푸시 메시지(`[…]`)를 응답으로 세지 않게 했다 — 폴러가 도는 동안 수집이 계속 "바쁨"으로 보여 링크를 타임아웃(3초)까지 붙잡고 있었다. E2E `ToolChangeE2ETests.CycleStartWhileTheSettingsHandshakeRuns_…`가 이 흐름을 고정한다(공구 교체까지 도달 + 그 뒤로 진행 + 상태 보고 계속 수신) |
| **D-8 (조치 완료 2026-10-04)** | **구독자 하나가 예외를 던지면 수신 루프가 죽어 UI 전체가 굳는다.** `TelnetCommunicationStream.ReadLoopAsync`가 `DataReceived`를 `lock (_input)` 안에서, try/catch 없이 올렸다. 모든 화면(상태·DRO·콘솔)과 잡의 ack가 이 한 루프에서 나오므로, 구독자 하나가 던지면 **루프가 조용히 종료**되어 앱은 계속 `?`를 보내지만 아무것도 받지 못한다(창은 완전히 멈춘 것처럼 보인다). 조치: 완성된 줄을 lock 안에서 모아 **lock 밖에서** 올리고, 구독자 예외는 `LastError`로 남기고 루프를 계속한다. 재현 테스트 `TelnetCommunicationStreamReadLoopTests`(RED→GREEN) |
| **시뮬레이터 ack 시점 (조치 완료 2026-10-04)** | 시뮬레이터는 이동 줄의 `ok`를 **시뮬레이션한 가공 시간이 지난 뒤**에 보냈고, 위치도 이동이 끝난 뒤에만 갱신했다. 실제 컨트롤러는 그 줄이 planner 버퍼에 들어가면 즉시 `ok`를 보내고 위치는 진행 중에도 라이브로 보고한다. **조치**: 프로토콜 명세(`docs/grbl-protocol.md` §6.2, §6.3, §7.1, §7.3)를 먼저 쓰고 적합성 테스트 6건을 실패하도록 만든 뒤, 시뮬레이터를 `MovePlanner` 구조로 고쳤다 — 읽기 루프는 줄을 대기열에 넣기만 하고(모션에 막히지 않는다), 실행은 pump 가 시간에 따라 보간하며, `ok` 는 planner 수용 시점에 나가고, `Bf` 는 큐 깊이에서 계산하고, 피드 홀드는 그 자리에서 멈추고 사이클 시작이 잇는다. 검증: `ProtocolConformanceTests` 6/6 통과 + 시뮬레이터 94건 통과 |
| **공구 교체 재개 (앱 조치 2026-10-04)** | grblHAL 은 `0xA3` ack 로 보조 입력 버퍼로 넘어갈 뿐이고, **사이클 시작(`~`/`0x81`)이 있어야** 주 버퍼로 돌아와 `M6` 줄을 끝낸다(명세 §8). 앱은 ack 만 보내고 있었다 — 시뮬레이터가 관대해서 테스트는 통과했지만 **실기에서는 재개되지 않는다**. 조치: `JobRunner.ResumeAsync` 가 ack 뒤에 사이클 시작을 보낸다. 시뮬레이터도 이제 ack 만으로는 풀지 않는다(적합성 테스트가 고정) |
| **시뮬레이터 공구 교체 상태 전이 (조치 완료 2026-10-04)** | 상태 전이표에 `Run → Tool` 이 없어, 프로그램 실행 중 들어온 `M6` 가 `Tool` 상태로 가지 못했다(`SetState` 가 조용히 거부). E2E 에서 잡이 `M6` 에서 멈춘 채 `AwaitingToolChange` 로 넘어가지 않던 원인. 전이를 추가하고 E2E 23건 통과 |
| **E2E 프레임 캡처 한계 (관찰 2026-10-04)** | **잡이 실행 중일 때는 headless 캡처가 갱신된 프레임을 주지 않는다.** 이동 애니메이션을 픽셀로 확인하려 했지만 변화량이 항상 0 이었고, 대조군(작업 영역 envelope 표시를 켜는 확실한 시각 변화)도 0 이었다 — 즉 시나리오의 한계이지 결함이 아니다(같은 캡처가 잡이 없을 때는 정상 동작한다). 그래서 마커 렌더링은 `ViewportDecorRendererTests`(실제 Skia 래스터, 잡 없음)로, 프레임이 뷰 모델을 따르는지는 `ViewerE2ETests` 의 envelope 시나리오로, 애니메이션 자체는 VM 상태로 검증한다. **참고**: 시뮬레이터가 라이브 위치를 보고하게 된 뒤로는 컨트롤러 위치만으로도 마커가 움직인다 — 앱의 추정 애니메이션은 보고가 거친 컨트롤러를 위한 보완으로 남는다 |

조사 과정에서 함께 고친 것:

- **기계 모델 미러가 설정 트래픽을 만들던 문제**: `MachineModelUpdater`가 첫 상태 보고마다 `$ES`+`$$`+`$EG`(3왕복)를 요청했고, 뷰어도 파일 적재 때마다 한 번 더 요청했다. 결과적으로 위 D-7의 트래픽이 **세 갈래로 겹쳤다**(앱 자체 동기화 + 기계 모델 + 뷰어). 이제 (a) travel을 이미 알면 요청하지 않고 (b) **프로그램이 실행 중이면 요청하지 않는다**(다음 Idle 보고에서 요청). 뷰어는 더 이상 요청하지 않는다 — 미러가 호스트 시작 시 `MachineModelService`(호스티드 서비스)로 생성된다.
- **종료 중 `ObjectDisposedException`**: 실행 중인 잡이 있는데 앱이 닫히면 `GCodeStreamer`의 semaphore가 먼저 dispose되어 `_gate.Release()`가 예외를 던졌다(비동기 미처리 예외로 표면화). 이제 무시하고 종료한다.
| 공구 번호 안내 | 안내 문구에 교체할 공구 번호는 넣지 않았다(프로그램 목록과 상태 표시로 알 수 있다) |
| M6 이외 공구 흐름 | `M61`(현재 공구 설정)·ATC 등은 다루지 않는다. `GrblFirmwareInfo.ManualToolChange`도 아직 쓰지 않는다 |
| `JobViewModel.State` 표시 | 공구 교체 대기 외의 상태(완료/오류)를 텍스트로 보여 주는 곳은 여전히 없다 |

---

## 18. 런타임 바인딩 오류 4건 — 뷰어 뷰 모드 버튼 (2026-10-04)

E2E 실행 로그를 훑다가 **모든 세션에 같은 경고가 4건씩** 찍히는 것을 찾았다. 저장소의 기준은
"바인딩 오류 0건"이고 `BindingWarningTests`도 그렇게 못박고 있는데, 그 테스트는 **정적인 렌더만**
보고 있었다(데이터가 오기 전에는 바인딩이 평가되지 않는다).

| 항목 | 내용 |
|------|------|
| 증상 | `av:Warning:Binding An error occurred binding {Property} to {Expression} …` 4건, 매 세션 |
| 어디서 | 로그만으로는 알 수 없었다 — Avalonia 는 이 메시지를 **값 없이 템플릿으로** 남긴다. 그래서 `LogCapture` 가 소스(컨트롤 이름·DataContext 형식)를 함께 적게 고쳤고, 그제서야 `src=Button … dc=GCodeViewerViewModel` 이 보였다 |
| 원인 | 뷰어 툴바의 `3D/XY/XZ/YZ` 버튼이 `CommandParameter="0"`…`"3"`(**문자열**)을 `SetViewModeCommand(int)` 에 넘겼다. 인자 형식이 맞지 않아 네 버튼 모두 런타임 오류를 내고 **눌러도 아무 일도 하지 않았다** |
| 조치 | 뷰마다 전용 명령(`SetView3D/XY/XZ/YZ`)을 두고 파라미터 없이 부른다. 값을 가진 호출자(뷰 큐브 클릭)를 위해 `SetViewMode(int)` 는 남겼다 |
| 고정한 테스트 | E2E `TheViewModeButtons_AskForTheirView`(실제 클릭으로 4개 뷰 전환), E2E `AFreshSession_LogsNoBindingErrors`, Integration `EveryMainTab_Renders_WithoutBindingWarnings_WhenTheControllerTalks`(컨트롤러가 말을 걸고 프로그램이 로드된 상태) |

**교훈**: "바인딩 오류 0건" 테스트는 **데이터가 흐르는 상태**에서도 돌아야 한다. 정적 렌더만 보면
값이 들어오는 순간에만 실패하는 바인딩(그리고 커맨드 파라미터 불일치)은 그대로 남는다.
디버그 번들도 이제 실패한 바인딩의 컨트롤을 알려 준다.

## 19. UI 표면 전수 조작 테스트, 그리고 툴 체인지 파킹 중 UI 먹통 재현 (2026-10-04)

사용자 보고에서 시작했다: "사이클 시작을 누르니 UI 전체가 아무것도 반응하지 않고 프리징"(Windows
"응답 없음" 표시는 없음), 잠시 뒤 "Grbl 탭이며 본문만 없어진 상태". 기존 E2E 는 시나리오마다 필요한
경로만 눌러 봤기 때문에 **화면 자체가 반응하지 않는 사고를 초록인 채로 통과시켰다** — 이것이 가장
큰 문제였다. 그래서 표면을 통째로 조작하는 시나리오를 새로 두었다.

| 항목 | 내용 |
|------|------|
| 추가한 시나리오 | `GrblPilot.E2ETests/Scenarios/UiSurfaceE2ETests.cs` — ① 모든 메인 탭을 실제 클릭하고 그 탭 내용이 **트리에 붙어 있고, 보이며, 크기 > 0**(빈 본문은 ViewModel 단언으로 안 잡힌다) ② 프로그램/콘솔 서브 탭에 대해 동일 ③ 화면에 보이는 모든 `Button` 이 Command 에 배선됐는지(죽은 버튼) ④ 우측 퀵 탭이 해당 패널을 열고, 같은 탭 재클릭으로 Main 으로 돌아오는지 |
| 결과 | ②③④ + 탭 렌더 4건 통과. ③은 §18의 "눌러도 아무 일도 하지 않던" 부류를 자동으로 잡는다 |
| **재현한 결함** | 잡이 **툴 체인지(M6)에서 파킹된 상태로 UI 를 조작하면**(메인 탭 전환) E2E 테스트 호스트가 **100% CPU 로 멈춘다**. 같은 시나리오를 두 번 실행해 각각 약 23분·10분 CPU 소모, 디버그 번들 없음 = 단언 실패가 아니라 **정지** |
| 원인(관측) | `dotnet-stack` 설치 후 스핀 스레드를 5회 샘플링 → 매번 `GCodeStreamer.SendAndAwaitAckAsync` 의 **예외 재throw 경로**. 루프 안에 임시 계측을 넣어 실측한 값: `ex=TaskCanceledException`, **`ack=Canceled`**, `ctCanceled=False`, `timeoutCanceled=False`, `ackTimeout=30s`, **`keep=True`**, **58초에 1,040만 회(≈초당 20만 회)** |
| 메커니즘 | `GCodeStreamer.Dispose()` 가 `_ack?.TrySetCanceled()` 로 대기 중 ack 를 취소한다. 그런데 대기 루프의 catch 필터가 `when (!ct.IsCancellationRequested)` 뿐이라 **취소된 태스크를 타임아웃으로 오인** → `keepWaitingWhenLate()`(파킹 중이면 true) → `continue` → 다음 `await` 는 이미 취소된 태스크에서 **즉시** 던진다 → 무한 루프 |
| 실기 대조 | 같은 국면의 사용자 앱은 `상태: Tool`·`실행 시간 00:01:52` 로 파킹된 채 표시가 멈춰 있었다. `SendMessageTimeout(WM_NULL)` = 1(응답), `Dispatcher.UIThread.InvokeAsync` 매초 응답, 상태 보고 3~4건/초 수신 → **UI 스레드가 아니라 풀 스레드가 100% 로 도는 상태**이고, `App.axaml.cs` 종료 경로가 UI 스레드에서 `_host.StopAsync().GetAwaiter().GetResult()` 로 호스트를 기다리므로 **파킹된 잡을 둔 채 종료하면 창이 그대로 얼어붙는다** |
| 수정 | catch 필터를 `when (timeout.IsCancellationRequested && !ct.IsCancellationRequested)` 로 좁혀 **타임아웃일 때만 다시 기다리고**, ack 자체가 취소된 경우에는 예외를 그대로 올려 런이 정상적으로 되감기게 했다 |
| 고정한 테스트 | `GrblPilot.Core.Tests/Job/GCodeStreamerTests.AnAcknowledgementCancelledByDispose_IsNotRetriedWhileTheCallerKeepsWaiting` — 수정 전 **Red 확인**(5초 안에 끝나지 않아 실패), 수정 후 통과. 그리고 이 절의 E2E 시나리오가 **23분 정지 → 7초 통과**로 바뀌었다 |
| 결과 | E2E `UiSurfaceE2ETests` 5건 전부 통과(이전에는 그중 1건이 정지). Core 415 통과 |


## 20. 링크가 끊기거나 늦을 때 UI 가 멈추지 않게 한다 (2026-10-05)

사용자 요구: "시뮬레이터 결함이든, 실물 컨트롤러의 예상치 못한 오작동으로 통신이 끊기거나
지연되더라도 **UI 는 멈추지 않아야** 해."

| 항목 | 내용 |
|------|------|
| 계기 | "사이클 시작을 누르면 먹통" — 무조작 90초 관찰에서 **앱은 스스로 리셋하지 않았고**(리셋 0건), 대신 약 20초 멈췄다 스스로 재개했다. 로그에 남아 있던 리셋(85·123·235번째 줄)은 전부 버튼 조작이었다 |
| 오진 정정 | 시뮬레이터 로그의 `ok (delay: 84ms)` 는 **그 이동의 시간**일 뿐이고, 실제 지연은 **플래너 버퍼가 비기를 기다린 시간**이었다(99.75 mm 이동 @F400 = 14.96초, 버퍼 15블록). 시뮬레이터는 Grbl 의미대로 정직했고, **로그가 오해를 만들었다** → 버퍼 대기 시간을 분리 기록 |
| 실제 결함 | `keepWaitingWhenLate` 가 Paused/AwaitingToolChange 에서 true → **ack 타임아웃이 영원히 무효** → 무한 대기. UI 에 대기 표시가 없어 "죽은 앱"으로 보였고, 운영자의 정지/되감기가 `SoftResetAsync`(0x18) 로 잡을 파괴했다 |
| 조치 | `ILinkWatchdog`(10초 표시 / 60초 `Error`, **리셋 없음**) + 상태 표시줄 경고 + UI 스레드 마샬링. 홀드 중에도 상태보고가 오므로 **홀드가 오탐되지 않는다** |
| 실기 고정 | `LinkLossE2ETests` — 실제 소켓을 끊고 ① 10초 뒤 경고 ② 상태 표시줄에 실제로 그려짐 ③ UI 가 계속 응답하고 정지가 정의된 상태로 끝난다 (11초) |
| 회귀 함정 | 새 문구를 `⚠` 로 시작했더니 **공구 교체 안내(`⚠` 단독 판별)와 충돌**해 `ToolChangeE2ETests` 가 깨졌다 → 마커를 빼고 색으로만 강조 |
| 부수 조치 | 뷰어 단독 검증 앱(`GrblPilot.ViewerHarness`) 신설 — 뷰어가 의심될 때 앱 전체를 띄우지 않아도 된다(5만 줄 · 50,002 세그먼트에서 실행 중 36~42 FPS 로 정상임을 실측) |


