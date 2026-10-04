# GrblPilot — WPF(.NET 10) UI 헤드 전환 설계

> **목적**: `GrblPilot`의 UI 헤드를 Avalonia 11에서 **WPF(.NET 10 LTS)** 로 전환하는 설계.
>
> **사용자 결정** (`dec-2dd32f08be77abdf`, 2026-10-05):
> ① **WPF 단일 헤드로 전면 교체** — 이식 완료 후 Avalonia 헤드를 삭제하고 **크로스플랫폼 실행은 포기**한다.
> ② UI 실기 검증은 **FlaUI 실기 창 자동화 복원**(2026-10-02에 폐기했던 방식).
> ③ 이번 산출물은 **설계 문서**.
>
> **기준 리비전**: `598285b`(2026-10-05)
> **검증 환경**: .NET SDK `10.0.302`, `Microsoft.WindowsDesktop.App 10.0.12`, `Microsoft.NETCore.App 10.0.12`, Windows/amd64
> **표기**: **[실측]** 은 이 문서를 쓰면서 이 저장소에서 직접 컴파일·측정한 사실이다(검증 방법 §11.4).
> 나머지 수치는 `git ls-files` + 줄 수 집계, 외부 사실은 §12 링크.

---

## 0. 요약

| 대상 | 현재 규모 | 처리 |
|------|----------|------|
| `GrblPilot.Core` | 126 파일 / 15,135줄 | **그대로** (TFM만 `net10.0`) |
| `GrblPilot.Infrastructure` | 7 파일 / 1,137줄 | **그대로** (TFM만) |
| `GrblPilot.UI` (ViewModel·기능 모듈·계약) | 73 파일 / 8,821줄 | **그대로** (프레임워크 무의존 유지) |
| `GrblPilot.Avalonia.App` | 35 XAML 2,716줄 + 55 C# 4,350줄 = **7,066줄** | **이식** → `GrblPilot.Wpf.App` |
| `GrblPilot.ViewerHarness` | 7 파일 / 598줄 | **이식** → `GrblPilot.Wpf.ViewerHarness` |
| `GrblPilot.IntegrationTests` | 48 파일 / 6,762줄 | **분해** (헤드 비의존 테스트 유지 / View 테스트는 `Wpf.Tests`·`UITests`로) |
| `GrblPilot.E2ETests` | 25 파일 / 2,962줄 | **재작성** → `GrblPilot.UITests` (FlaUI) |
| `GrblPilot.Core.Tests` | 41 파일 / 5,773줄 | **그대로** (TFM만) |
| `GrblSimulator`(+Tests) | 97 테스트 통과 | **그대로** |

**결론 세 줄**

1. 이 전환의 값은 UI 로직이 아니라 **① XAML 방언 이식 ② 컴파일 바인딩 안전망 대체 ③ 실기 검증 경로의 프로세스 경계**에 쓰인다. 로직 재사용으로 **25,093줄(Core+Infrastructure+UI)이 그대로 살아남고**, 이식 대상은 **7,664줄(View 계층 + 하네스)** 이다.
2. 기존 `GrblPilot.UI`가 이미 UI 프레임워크 무의존이라 **ViewModel은 한 줄도 바뀌지 않는다.** 이건 `docs/avalonia-app-review.md` §213이 기록한 "WPF → Avalonia 이행 비용을 View 계층으로 국한시킨 결정"이 **역방향으로도 그대로 작동**한다는 뜻이다.
3. 가장 큰 **새 위험**은 FlaUI가 만드는 프로세스 경계다(§6.2): in-process `Logger.Sink`·VM 직접 접근이 사라지므로 **실패 시 디버그 번들(§7)을 앱이 스스로 생산**하도록 앱에 테스트 모드 계약을 추가해야 한다.

---

## 1. 왜 이 전환이 View 계층에서 끝나는가 — 이미 분리된 자산

| 자산 | 위치 | 전환 시 |
|------|------|---------|
| `IUiDispatcher` | `GrblPilot.UI/Services` | WPF 구현 1개 추가 (`Dispatcher.BeginInvoke`) |
| `IWindowService` / `IClosableDialog` | 〃 | WPF 구현 1개 (`Owner` + `ShowDialog()`) |
| `IThemeService` | 〃 | WPF 구현 1개 (`Application.ThemeMode`) |
| `ILocalizationService` | 〃 | WPF 구현 1개 (ResourceDictionary `Source`만 pack URI) |
| `IUrlService` / `IMessageBoxService` / `IAppConfigService` / `IMacroEditorService` | 〃 | WPF 구현 (대부분 `Process.Start`·파일 IO) |
| `IFeatureModule` / `FeatureModules.All` | `GrblPilot.UI/Features` | **불변** — 기능 18개가 각자 등록을 소유 |
| `IShellFeatures` (`Require<T>`/`Optional<T>`) | `GrblPilot.UI/Shell` | **불변** — 셸 합성 계약 |
| 뷰어 기하·투영·카메라 | `GrblPilot.Core/GCode/Viewer` (`ToolpathProjector`, `ViewerCamera`, `ToolpathGeometry`, `ViewportSize`, `IGCodeViewerConfig`) | **불변** — 렌더러는 "픽셀 쌍 → 지오메트리"만 담당 |
| GCode 파싱·에뮬레이션·잡 실행·링크 감시 | `GrblPilot.Core` | **불변** |

**따라서 이식 대상은 "프레임워크 타입을 직접 만지는 곳"뿐이다**: View XAML 35개, 코드비하인드 55개(대부분 6~50줄 스텁), View 전용 서비스 9종, 커스텀 컨트롤 4종, 렌더러 2종.

---

## 2. 무엇이 그대로이고 무엇이 바뀌는가

### 2.1 그대로

- `GrblPilot.Core` / `Infrastructure` / **`GrblPilot.UI` 전체** (ViewModel 41개, 기능 모듈 18개, 계약 9개)
- `GrblSimulator`(+`GrblSimulator.Tests`), `test_gcode.nc`, `appsettings.json` 구조
- 테스트 규칙(xUnit + NSubstitute + FluentAssertions), 500줄·한 클래스 한 파일 규칙, DI 원칙, 커밋 규칙
- `tools/verify-grbl-protocol.ps1`(프로토콜 검증, UI 무관)

### 2.2 이식 (값이 드는 곳)

| # | 항목 | 규모 | 난이도 |
|---|------|------|--------|
| 1 | XAML 방언 (`Spacing`·`IsVisible`·`ToolTip.Tip`·`using:`·`Selector`) | 35 파일 / 172건 (실측, §4.1) | 낮음(기계적)·양 많음 |
| 2 | 앱 계층 서비스 + 커스텀 컨트롤 + 렌더러 | 55 C# 파일 | 낮음~중간 (§4) |
| 3 | 뷰어 캔버스·데코 렌더러 | 2 파일 675줄 | 중간 (§5) |
| 4 | 바인딩 안전망 대체 (`x:DataType` → 런타임 경고 테스트) | 신규 1 파일 | **중간(설계 필요)** |
| 5 | 실기 검증 경로 (FlaUI + 테스트 모드 계약 + 번들) | 신규 프로젝트 2개 | **높음(§6·§7)** |
| 6 | `AutomationId` 전면 부여 (FlaUI 조회의 유일한 언어 독립 키) | 35 XAML | 중간(§6.5) |

### 2.3 삭제·폐기

- `GrblPilot.Avalonia.App` 전체, `Avalonia.Headless.XUnit` 기반 테스트 부트스트랩(`TestAppBuilder`/`TestApp.axaml` ×2), `AppThemes.Install`의 Avalonia 테마 설치, `avares://` URI.
- **크로스플랫폼 실행**: `docs/architecture-redesign.md`·`AGENTS.md`·`readme.md`에 남은 "크로스플랫폼 확장 가능" 서술을 **명시적으로 지운다**(§3.1 ADR-W2).
- `Avalonia` 6개 패키지, `HelixToolkit.Avalonia` 등 Avalonia 생태계 의존(존재하지 않음, 추가하지 않음).

---

## 3. 대상 프레임워크·프로젝트 구성

### 3.1 TFM과 패키지

| 프로젝트 | 현재 | 목표 TFM | 비고 |
|----------|------|----------|------|
| `GrblPilot.Core` | `net9.0` | `net10.0` | LTS 통일. 순수 .NET 유지 |
| `GrblPilot.Infrastructure` | `net9.0` | `net10.0` | |
| `GrblPilot.UI` | `net9.0` | `net10.0` | **UI 프레임워크 무의존 — 불변 규칙** |
| `GrblPilot.Avalonia.App` | `net9.0` | **삭제**(Phase 6) | |
| **`GrblPilot.Wpf.App`** | — | `net10.0-windows` + `UseWPF` | WinExe. 단일 UI 헤드 |
| **`GrblPilot.Wpf.Tests`** | — | `net10.0-windows` + `UseWPF` | STA in-process 뷰 테스트 |
| **`GrblPilot.UITests`** | — | `net10.0-windows` | FlaUI. 실기 경로 전용 |
| `GrblPilot.IntegrationTests` | `net9.0`(Avalonia) | `net10.0` | 헤드 비의존 테스트만 잔류 |
| `GrblPilot.Core.Tests` | `net9.0` | `net10.0` | |
| `GrblPilot.ViewerHarness` | `net9.0`(Avalonia) | `net10.0-windows` | `GrblPilot.Wpf.ViewerHarness` |
| `GrblSimulator(.Tests)` | `net9.0` | `net10.0` | |

패키지(**[실측]** `net10.0-windows`에서 복원·컴파일 확인):

| 패키지 | 버전 | 근거 |
|--------|------|------|
| `Microsoft.Extensions.Hosting` / `DependencyInjection` / `Logging` | `10.0.x` | 런타임 `10.0.12` 설치됨. 정확한 패치는 `dotnet add package`로 확정 |
| `CommunityToolkit.Mvvm` | `8.4.2` | 현행 유지(프레임워크 무관) |
| `Xunit.StaFact` | **`1.2.69`** | xunit **v2**용 1.x 계열. 2.x/3.x/4.x는 xunit.v3용이라 `xunit` 2.9.2와 **충돌**한다 |
| `FlaUI.Core` / `FlaUI.UIA3` | **`5.0.0`** | 2025-02-25 릴리스, `net8.0-windows7.0` 타깃 → `net10.0-windows`에서 동작 |
| xunit / NSubstitute / FluentAssertions | 현행 | 유지 |

### 3.2 솔루션 구조 (목표)

```
GrblPilot.slnx
├── GrblPilot.Core/                    # net10.0 — 불변
├── GrblPilot.Infrastructure/          # net10.0 — 불변
├── GrblPilot.UI/                       # net10.0, UI 프레임워크 무의존 — 불변
├── GrblPilot.Wpf.App/                  # net10.0-windows — View 계층 (이식 대상)
│   ├── App.xaml(.cs)                   # Host 구성 + 예외 처리 + 종료
│   ├── AppThemes.cs                    # Fluent 테마 + 컨버터 리소스 (단일 진입)
│   ├── Features/<기능>/…View.xaml(.cs) #   네임스페이스 GrblPilot.Wpf.App.Features.<기능>
│   ├── Shell/                          # MainWindow, GrblTabView, StatusBarView, ProbingView
│   ├── Controls/                       # ToolpathCanvas, JogButton, JogPanelInput, MdiInput, NumericField, WindowFitting
│   ├── Rendering/                      # ToolpathRenderer, ViewportDecorRenderer
│   ├── Converters/                     # IValueConverter + Converters.xaml
│   ├── Services/                       # 앱 계층 서비스 + TestMode/(테스트 모드 계약, §6.2)
│   ├── Locale/                         # Strings.ko-KR.xaml, Strings.en-US.xaml (221키 × 2)
│   ├── Extensions/                     # AddGrblPilotWpfApp() / AddGrblPilotWpfHost()
│   ├── app.manifest                    # DPI PerMonitorV2
│   └── appsettings.json
├── GrblPilot.Wpf.Tests/                # net10.0-windows — 뷰 배선·리소스·픽셀·바인딩 경고
├── GrblPilot.UITests/                   # net10.0-windows — FlaUI 실기 경로
├── GrblPilot.Wpf.ViewerHarness/        # 뷰어 단독 하네스
├── GrblPilot.Core.Tests/               # net10.0 — 불변
├── GrblPilot.IntegrationTests/         # net10.0 — 헤드 비의존
└── GrblSimulator(+.Tests)              # net10.0
```

**폴더·네임스페이스 규칙은 "이름만 바꾼 1:1 대응"으로 유지한다**: `GrblPilot.Avalonia.App.Features.Jog` → `GrblPilot.Wpf.App.Features.Jog`. 파일명으로 책임을 찾는 규칙이 이식 중에도 그대로 작동하고, `docs/wpf-migration-file-map.md`의 표가 곧 작업 목록이 된다.

### 3.3 프로젝트 파일 (핵심만)

```xml
<!-- GrblPilot.Wpf.App/GrblPilot.Wpf.App.csproj -->
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net10.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <RootNamespace>GrblPilot.Wpf.App</RootNamespace>
    <!-- ThemeMode는 .NET 10에서도 [Experimental("WPF0001")]이고 심각도가 error다 [실측]. -->
    <NoWarn>$(NoWarn);WPF0001</NoWarn>
    <ApplicationManifest>app.manifest</ApplicationManifest>
  </PropertyGroup>
  <!-- ** UseWindowsForms를 함께 켜지 말 것: Application/Point/Color/Brushes/Pen/SystemFonts가
       전부 모호해진다 [실측]. 모니터 열거는 P/Invoke로 한다(§4.4). -->
</Project>
```

```xml
<!-- GrblPilot.UITests/GrblPilot.UITests.csproj -->
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0-windows</TargetFramework>
    <IsPackable>false</IsPackable>
    <!-- TestMode 앱(.exe)을 자식 프로세스로 띄우므로 WPF 참조는 필요 없다. -->
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="FlaUI.Core" Version="5.0.0" />
    <PackageReference Include="FlaUI.UIA3" Version="5.0.0" />
    <PackageReference Include="Xunit.StaFact" Version="1.2.69" /> <!-- [WpfFact]로 STA 스레드 획득 -->
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\GrblSimulator\GrblSimulator.csproj" />
    <ProjectReference Include="..\GrblPilot.Core\GrblPilot.Core.csproj" />
  </ItemGroup>
</Project>
```

### 3.4 `app.manifest` / DPI

`dpiAwareness`를 **`PerMonitorV2`** 로 명시한다. 이는 §4.5의 `FormattedText(pixelsPerDip:)` 요구와 짝을 이룬다(모니터 간 이동 시 뷰어 텍스트가 흐려지는 것을 막는다). `WindowFitting`이 화면 작업영역을 읽는 코드(§4.4)도 같은 DPI 축을 쓴다.

---

## 4. Avalonia → WPF 이식 표

### 4.1 XAML 방언 — 실측 사용량과 대응

| Avalonia | 실측 | WPF | 작업 |
|----------|------|-----|------|
| `xmlns="https://github.com/avaloniaui"` | 35 파일 | `http://schemas.microsoft.com/winfx/2006/xaml/presentation` | 기계적 |
| `.axaml` | 35 파일 | `.xaml` | 파일 rename |
| `{Binding}` | **373** | 동일 | **그대로** |
| `{DynamicResource}` | **230** | 동일 | **그대로** (함정 §4.6-1 주의) |
| `{StaticResource}` | 25 | 동일 | 그대로 |
| `DataTemplate` / `ItemsPanel` / `ItemsSource` | 16 / 4 | 동일 | 그대로 |
| `TabControl`·`Menu`·`ContextMenu`·`ScrollViewer`·`Border`·`Grid`·`StackPanel`·`DockPanel` | 39 파일 | 동일 이름 | 그대로 |
| `ColumnDefinitions="Auto,*"` 단축 문법 | **41** | **.NET 10이 지원 [실측]** | 그대로 |
| `x:DataType` | 32 | **없음** | 삭제. 컴파일 검사 → §6.4 런타임 경고 테스트로 대체 |
| `xmlns:x="using:…"` | **30 파일** | `clr-namespace:…` | **`;assembly=GrblPilot.UI` 필요**(다른 어셈블리). 같은 어셈블리는 `;assembly` **금지** [실측 MC3074] |
| `Spacing="4"` | **74** (22 파일) | **없음** | 자식 `Margin` 또는 `Style`. **가장 큰 기계적 편집** |
| `IsVisible="{Binding …}"` | **25** | `Visibility`(enum) | `BooleanToVisibilityConverter` 필요(bool↔enum) |
| `ToolTip.Tip="…"` | **36** (9 파일) | `ToolTip`/`ToolTipService.Tip` | 이름 교체 |
| `Style Selector="…"` | 7 | `Style`(+`x:Key`/`TargetType`) + `BasedOn` | 재작성(7건) — 함정 §4.6-2 |
| `NumericUpDown` | 4 (2 파일) | **없음** | `NumericField` 컨트롤로 승격(로직은 이미 `GrblPilot.UI`의 `NumericFieldViewModel`) |
| `ControlTheme` / `Classes` / `Transitions` / `PseudoClasses` | 0 / 0 / 0 / 1 | — | 이식 없음 |
| `controls:WindowFitting.FitToWorkArea="True"` | 1 | `RegisterAttached` DP | 부착 속성 문법은 동일, 구현만 교체(§4.4) |
| `Avalonia.Controls.DataGrid` | 1 뷰 | `System.Windows.Controls.DataGrid` (`UseWPF` 포함) | 열·정렬·선택 API 미세 차이 |
| `ToolTip.Tip` 이모지 아이콘 (`Content="📂"` 등) | 6 (MainWindow) | 동일 XAML | **WPF는 컬러 이모지를 렌더하지 않는다** → 아이콘 글리프 정책 결정(§10 Q6) |

### 4.2 부트스트랩·호스트

| Avalonia | WPF | 대상 |
|----------|-----|------|
| `Program.Main` + `BuildAvaloniaApp().StartWithClassicDesktopLifetime(args)` | XAML `ApplicationDefinition`이 생성하는 `App.Main` (필요 시 `OnStartup`) | `Program.cs` 삭제, `App.xaml` |
| `Application.Initialize` / `OnFrameworkInitializationCompleted` | `Application.OnStartup` | `App.axaml.cs` → `App.xaml.cs` |
| `IClassicDesktopStyleApplicationLifetime` (`desktop.MainWindow`, `desktop.Exit`) | `Application.MainWindow`, `Application.Exit`, `ShutdownMode` | `App.xaml.cs`, `WindowService` |
| `AvaloniaXamlLoader.Load(this)` | 소스 제너레이터 `InitializeComponent()` | 모든 View |
| `avares://Assembly/Path.axaml` | `pack://application:,,,/Assembly;component/Path.xaml` | `AppThemes`, `LocalizationService`, 테스트 |
| `AppThemes.Install(Application)` (FluentTheme + DataGrid 테마 + 컨버터) | `App.xaml`의 `MergedDictionaries` + `Application.ThemeMode` | `AppThemes.cs` |
| `WithInterFont()` | 시스템 폰트(`SystemFonts.MessageFontFamily`) | 폰트 정책 §10 Q5 |
| `Avalonia.Diagnostics` (DevTools) | 없음 — `PresentationTraceSources` + VS 진단 도구 | 대체 |
| `BuiltInComInteropSupport` | 삭제 | csproj |

### 4.3 앱 계층 서비스 9종

| 계약 | 이식 작업 | 난이도 |
|------|-----------|--------|
| `IUiDispatcher` | `Dispatcher.BeginInvoke(action)` (23줄) | 낮음 |
| `IThemeService` | `Application.Current.ThemeMode = isDark ? ThemeMode.Dark : ThemeMode.Light` (실험 API 격리, ADR-W5) | 낮음 |
| `ILocalizationService` | 동일 구조. `ResourceInclude` → `ResourceDictionary { Source = pack URI }`, `TryFindResource`는 WPF에도 존재 | 낮음 |
| `IWindowService` | 동일 VM→View `switch`, `window.Owner = mainWindow` + `ShowDialog()` | 낮음 |
| `IMessageBoxService` | 179줄 커스텀 창 — `Window` API만 교체(모달 소유자·버튼 배치 동일) | 중간 |
| `IUrlService` | `Process.Start(UseShellExecute = true)` — 거의 동일 | 낮음 |
| `IAppConfigService` / `IMacroEditorService` | 파일 IO 중심 — 거의 동일 | 낮음 |
| `StatusPollingService` / `MachineModelService` | `IUiDispatcher`만 사용 → **그대로** | 없음 |
| `DebugAutoConnect` | `DispatcherTimer` + HostedService — 거의 동일 | 낮음 |

### 4.4 커스텀 컨트롤·코드비하인드

| 파일 | 줄 | Avalonia → WPF |
|------|-----|----------------|
| `Controls/ToolpathCanvas.cs` | 324 | `Control.Render(DrawingContext)` → `FrameworkElement.OnRender(DrawingContext)`; `OnPointerPressed/Moved/Released/WheelChanged` → `OnMouseLeftButtonDown`/`OnMouseMove`/`OnMouseLeftButtonUp`/`OnMouseWheel`; `InvalidateVisual`/`ArrangeOverride`/`OnDataContextChanged`는 동명; `DragDrop` 라우티드 이벤트 → `AllowDrop` + `DragOver`/`Drop`(`DragEventArgs`); `DispatcherTimer` 동명 |
| `Controls/JogButton.cs` | 131 | 포인터 눌림/뗌 → `MouseLeftButtonDown/Up` + `CaptureMouse()` (홀드 조그 — §10 Q1) |
| `Controls/JogPanelInput.cs` | 200 | 포인터·키 → `OnKeyDown/OnKeyUp`; `TopLevel.GetTopLevel` → `Window.GetWindow(this)` |
| `Controls/MdiInput.cs` | 165 | 키 입력 → `OnKeyDown`; `TopLevel` → `Window.GetWindow(this)` |
| `Controls/WindowFitting.cs` | 100 | `AvaloniaProperty.RegisterAttached` → `DependencyProperty.RegisterAttached` + `PropertyMetadata` 콜백; `window.Screens.ScreenFromWindow` → **P/Invoke** (`MonitorFromWindow` + `GetMonitorInfo` + `GetDpiForWindow`). **WinForms를 켜지 않는다 [실측]** |
| `Features/Console/ConsoleView.axaml.cs` | 152 | 자동 스크롤 → `ScrollViewer.ScrollToEnd()` (View 전용 관심사 유지) |
| `Features/Job/GCodeListView.axaml.cs` | 212 | 실행 라인 따라가기(`ScrollIntoView`) + `DragDrop` 이벤트 이름 교체 |
| `Features/Viewer/ToolpathView.axaml.cs` | 31 | `TopLevel` → `Window.GetWindow(this)` |
| `Converters/*.cs` | 73+87 | `Avalonia.Data.Converters.IValueConverter` → `System.Windows.Data.IValueConverter` (**시그니처 동일**) + `Converters.xaml`의 키 재사용 |
| 코드비하인드 스텁 23개 | 6~50줄 | `InitializeComponent()`만 — 이름 규칙만 교체 |

### 4.5 렌더링 API (뷰어)

| Avalonia | WPF | 실측 |
|----------|-----|------|
| `DrawingContext.DrawGeometry/DrawLine/DrawEllipse/DrawText`, `Pen`, `SolidColorBrush`, `StreamGeometry` | 동일 이름 | ✔ 컴파일 확인 |
| `StreamGeometryContext.BeginFigure(Point, bool isFilled)` + `EndFigure(bool isClosed)` | **`EndFigure` 없음** → `BeginFigure(Point, bool isFilled, bool isClosed)` | ✔ [실측] |
| `LineTo(Point)` | `LineTo(Point, bool isStroked, bool isSmoothJoin)` | ✔ [실측] |
| `context.FillRectangle(brush, rect)` | **없음** → `DrawRectangle(brush, null, rect)` | — (문서상 부재) |
| `Color.FromUInt32(uint argb)` | **없음** → `Color.FromArgb(byte,byte,byte,byte)` 어댑터 1개(3건·2파일) | ✔ [실측 CS0117] |
| `new FormattedText(text, culture, flow, Typeface.Default, size, brush)` | `Typeface.Default` 없음 → `new Typeface(SystemFonts.MessageFontFamily, …MessageFontStyle, …MessageFontWeight, FontStretches.Normal)`; `FormattedText`는 **`pixelsPerDip` 인자 필수**(6-인자 생성자는 obsolete) → `VisualTreeHelper.GetDpi(this).PixelsPerDip` | ✔ [실측] |

### 4.6 .NET 10 WPF 함정 (실측·인용)

1. **`DynamicResource` 타입 불일치가 이제 크래시한다** — .NET 10의 문서화된 breaking change. 리소스 타입과 대상 속성 타입이 다르면 `XamlParseException`으로 죽는다(이전에는 기본값으로 조용히 넘어감). 우리는 `DynamicResource` 230건이 **전부 문자열**이라 위험은 낮지만, 테마 브러시·컨버터를 `DynamicResource`로 옮길 때 타입을 반드시 맞춘다. (출처 §12-2)
2. **커스텀 스타일이 Fluent 테마를 조용히 덮는다** — Fluent는 `{x:Type Button}` 키의 *암시적* 스타일로 들어오므로, 같은 키로 앱 스타일을 정의하면 Aero2 외형으로 퇴화하고 **예외도 경고도 없다**. 규칙: 앱 스타일은 별도 `ResourceDictionary` 파일에 두고 **`BasedOn="{StaticResource {x:Type Button}}"`** 를 쓴다. `Selector=` 7건이 정확히 이 자리다. (출처 §12-3)
3. **`ThemeMode`는 .NET 10에서도 실험 API**(`WPF0001`)이고 **[실측] 심각도가 error**다 → `<NoWarn>$(NoWarn);WPF0001</NoWarn>`로 억제하고 `IThemeService` **한 파일에만** 격리한다. 제거되면 그 파일만 고친다(ADR-W5).
4. **`UseWindowsForms`를 같이 켜면 안 된다** — [실측] `Application`·`Point`·`Color`·`Brushes`·`Pen`·`SystemFonts`·`FlowDirection`이 전부 모호해져 빌드가 무너진다. 모니터 열거는 P/Invoke로 한다(§4.4).
5. **`x:DataType`이 없다는 것은 곧 컴파일 검사가 없다는 뜻**이다 — 오타 바인딩은 런타임에 조용히 null이 된다. §6.4가 이 자리를 대신 채운다: **현재 `BindingWarningTests`(156줄)의 가치가 WPF에서는 더 커진다.**
6. **컬러 이모지 미지원** — WPF 텍스트 스택은 컬러 폰트(COLR/CPAL)를 렌더하지 않는다. 툴바가 이모지 `Content`라면 흑백 글리프로 보인다 → §10 Q6.
7. **`pack://` URI 표기** — `pack://application:,,,/Assembly;component/Path.xaml`. 같은 어셈블리는 `;component/`만. `avares://` 5건 교체.

---

## 5. 뷰어 렌더링 이식

뷰어는 이 전환에서 **유일하게 성능 계약이 걸린 표면**이다(`docs/project-status.md` §3.7·§3.8 — "사이클 시작하면 UI가 멈춘다"의 재발 방지). 이식 원칙은 **"그리기 API만 바꾸고 성능 설계는 그대로 옮긴다"** 다.

| 요소 | 유지 | 이식 시 변경 |
|------|------|--------------|
| 투영·스트라이드 | `ToolpathProjector.Project(..., stride)`, `StrideFor(count, budget)`, `MovingSegmentBudget = 8000` | **없음** (Core) |
| 2단 렌더 경로 | 카메라 이동/툴 마커 애니메이션/잡 실행 중 = 스트라이드, 정지 = 전체 경로 | `ToolpathCanvas.IsPathStrided` 로직 그대로 |
| 정착 타이머 | `DispatcherTimer` 200ms | 동명 |
| 재드로우 트리거 | VM `PropertyChanged` → `InvalidateVisual()` | `OnRender`가 그려진 내용을 보유하므로 동일하게 동작 |
| 지오메트리 | 한 move 종류당 `StreamGeometry` 1개 | **`Freeze()` 추가** — WPF는 Freezable이 아니면 리소스 비용을 매 프레임 다시 낸다(무료 최적화) |
| 브러시·펜 | 정적 필드 | 정적 필드를 **`Freeze()`** (동일 이유) |
| 텍스트 오버레이·뷰 큐브 | `FormattedText` + `DrawText` | `Typeface` 구성 + `pixelsPerDip`(§4.5) |
| 입력 제스처 | 좌=오빗, 중/우=팬, 휠=줌 | `OnMouse*`로 이름만 교체 |
| 드래그&드롭 | 파일 드롭 → `FileDropped` | `AllowDrop` + `Drop` |

**하지 않는 것**: SkiaSharp 의존을 새로 넣지 않는다(ADR-W4). Avalonia 시절 "Skia 배치 경로는 실사용에서 느려지면 추가"라는 보류 결정은 **WPF에서는 의미가 없다** — 필요해지면 그때 WPF용 대안(예: `SkiaSharp.Views.WPF`)을 별도 결정으로 검토한다. `CNC GCodeViewer`(레거시 HelixToolkit.Wpf 3D)로 갈아타는 선택지도 있다(§10 Q4).

**검증**: `GrblPilot.Wpf.ViewerHarness`(이식)로 FPS·스트라이드 동작을 실측하고, `GrblPilot.Wpf.Tests`에서 `RenderTargetBitmap`으로 **픽셀을 직접 검사**한다(§6.3). 비전 판독이 필요한 실패는 기존 방식대로 `screen.png`를 `view_image`로 읽는다.

---

## 6. 테스트 전략 — FlaUI 실기 창 자동화

### 6.0 자산과 목표

| 계층 | 프로젝트 | 현재 | 목표 |
|------|----------|------|------|
| 단위 | `GrblPilot.Core.Tests` | 414 통과 | **그대로** |
| 단위 | `GrblSimulator.Tests` | 97 통과 | **그대로** |
| 헤드 비의존 통합 | `GrblPilot.IntegrationTests` | 299+1skip | 헤드 비의존 테스트만 잔류(모의 통신·VM·기능 모듈) |
| STA in-process 뷰 | **`GrblPilot.Wpf.Tests`**(신규) | — | `IntegrationTests/UI/*` 17파일 이식 + 바인딩 경고 + 픽셀 렌더 |
| 실기 경로 E2E | **`GrblPilot.UITests`**(신규) | `E2ETests` 30 통과 | FlaUI로 재작성(시뮬레이터+실제 TCP+**실제 창**) |

### 6.1 계층 A — 프레임워크 무관 (변경 없음)

`GrblPilot.UI`의 ViewModel·기능 모듈·서비스 테스트와 모의 통신 테스트는 WPF 타입을 만지지 않으므로 `net10.0`에서 그대로 돈다. **이 계층이 이 전환에서 가장 큰 안전망**이다: 잡 스트리밍·GCode 파싱·상태 파싱·링크 감시는 이식과 무관하게 계속 검증된다.

### 6.2 계층 C — FlaUI 실기 경로 (`GrblPilot.UITests`)

**구조**: 테스트 프로세스가 ① `GrblSimulator`를 임시 포트로 띄우고 ② `GrblPilot.Wpf.App.exe`를 **별도 프로세스**로 실행한 뒤 ③ `FlaUI.UIA3`로 그 창을 조작하고 ④ 시뮬레이터가 받은 라인·상태로 결과를 확인한다. 통신 모의는 여전히 `GrblPilot.IntegrationTests`에만 둔다.

**프로세스 경계가 만드는 제약 4가지** (현행 방식이 그대로 안 되는 지점):

| # | 현행 | FlaUI에서 | 대응 |
|---|------|-----------|------|
| 1 | `LogCapture`가 `Logger.Sink`(in-process)로 Avalonia 경고 + 앱 진단 + 시뮬레이터 로그를 한곳에 모은다 | 앱이 **다른 프로세스**라 sink를 공유할 수 없다 | 앱에 **파일 로거** + `--log <디렉터리>`(§7). 시뮬레이터 로그는 테스트 쪽에 남아 같은 폴더로 복사된다 |
| 2 | VM 값을 직접 읽고 조그 홀드는 **VM 명령을 직접 실행** | 프로세스 경계 너머로 VM에 접근할 수 없다 | 상태 스냅샷 파일(§7) + §10 Q1 |
| 3 | `CaptureRenderedFrame()`으로 headless 프레임을 PNG로 | FlaUI는 UIA로 창을 잡는다 | `FlaUI` `Capture.Element(창)` — **실제 창 픽셀**이라 오히려 현행보다 진짜에 가깝다 |
| 4 | `E2EInput`이 창에 합성 입력을 주입 | FlaUI는 **UIA 패턴**을 쓴다 | 아래 "입력 방침" |

**입력 방침 — 패턴 우선**

| 방식 | 채택 | 이유 |
|------|------|------|
| UIA 패턴 (`InvokePattern`/`ValuePattern`/`TogglePattern`/`SelectionItemPattern`/`ExpandCollapsePattern`) | **기본** | 창이 화면 밖/가려져 있어도 동작하고, 좌표·DPI에 의존하지 않는다 |
| FlaUI `Click()`(마우스 좌표) | 최후 수단 | 포커스·전경 창이 필요해 사용자 입력을 끊을 수 있다 |
| 키보드/마우스 주입(`SendKeys`/`mouse_event`) | **금지** | 기존 규칙 유지 |

**포커스 규율** — 사용자 결정(②)은 `AGENTS.md`의 "UI 검증은 사용자 데스크톱을 침범하지 않는다"와 **충돌한다**. 설계는 다음으로 그 충돌을 관리한다:

| 규칙 | 내용 |
|------|------|
| 앱은 활성화되지 않는다 | 테스트 모드가 `Window.ShowActivated = false` + 화면 밖 좌표 배치(`--no-activate --offscreen`) |
| 조작은 패턴으로 | `SetForegroundWindow` 경로를 타지 않는다 |
| 스위트는 기본 미실행 | `dotnet test GrblPilot.UITests`는 **사용자가 명시적으로 지시했고 승인했을 때만** 실행한다(현행 "실기 창 검증은 `ask` 대상" 규칙의 연장). 솔루션 빌드에는 포함하되 CI 기본 실행에서는 제외 |
| 정리 보장 | `finally`에서 앱 프로세스 `Kill(entireProcessTree: true)` + 시뮬레이터 종료. 방치된 창 금지 |
| 병렬 금지 | 단일 데스크톱·단일 앱 인스턴스 → `[Collection]`으로 완전 직렬 + 자체 재시도 헬퍼 |
| CI | FlaUI는 **대화형 데스크톱 세션**이 필요하다(자동 로그인 + 세션 유지 러너). 그렇지 않은 러너에서는 스킵 |

**시나리오**: `E2ETests`의 30개(연결·리셋·MDI·조그·공구교환·프로그램 목록·뷰어 렌더·표면 전수 조작·링크 단절·언어·번들)를 파일 단위로 이식한다. 매핑표는 `docs/wpf-migration-file-map.md` §4.

### 6.3 계층 B — STA in-process (`GrblPilot.Wpf.Tests`)

FlaUI는 **프로세스 경계 밖**에서 보는 블랙박스 검증이고, 다음 세 가지는 그 방식으로 볼 수 없다:

| 검증 | 도구 | 이유 |
|------|------|------|
| **바인딩 경고 0건** | `PresentationTraceSources.DataBindingSource` + `TraceListener` | 데이터바인딩 트레이스는 **앱 프로세스 내부**에서만 잡힌다. `x:DataType`이 없어진 WPF에서는 이것이 유일한 안전망 |
| **뷰어 픽셀** | `RenderTargetBitmap` + `PngBitmapEncoder` | 5만줄 경로의 스트라이드/진행 하이라이트를 창 스크린샷으로 단언하면 취약하다. `Visual`을 직접 렌더해 픽셀을 센다 |
| **전체 탭 렌더 시 경고/예외** | STA + `DispatcherFrame` 펌프 | 대화상자·탭 전환을 창 없이 돌려 데이터가 흐르는 상태까지 확인 |

실행 방식: `[WpfFact]`(`Xunit.StaFact 1.2.69`)가 STA 스레드 + `DispatcherSynchronizationContext`를 준다. 펌프는 `Dispatcher.Invoke(…, DispatcherPriority.Loaded)` + `DispatcherFrame`으로 한다. **[주의]** `Window`를 띄우지 않고 `RenderTargetBitmap.Render(window)`를 호출하면 **검은 이미지**가 나온다(문서화된 함정). 창의 **루트 콘텐츠를 렌더**하거나 창을 화면 밖에 `Show()`한 뒤 렌더한다(§12-6). 이 결정은 착수 시 실측으로 확정한다.

### 6.4 바인딩 안전망 (필수)

현행 `BindingWarningTests`(156줄, 3 테스트)를 그대로 이식하되 관찰 수단만 교체한다:

| 현행 | WPF |
|------|-----|
| `Avalonia.Logging.Logger.Sink = sink` | `PresentationTraceSources.Refresh()` 후 `DataBindingSource.Switch.Level = Warning` + 전용 `TraceListener` |
| `[AvaloniaFact]` | `[WpfFact]` |
| `x:DataType`(컴파일) + DataTemplate 런타임 경고 | **런타임 경고가 유일한 검사** → 테스트 가치 상승 |
| "가드를 지키는 가드"(`TheSink_Observes_A_BrokenBinding`) | **반드시 이식** — 깨진 바인딩을 실제로 관찰하는지 증명해야 위 테스트가 공허하게 통과하지 않는다 |

같은 리스너를 테스트 모드에서 `log.txt`로도 흘려보내면(§7), FlaUI로 띄운 앱에서도 바인딩 경고를 사후 검사할 수 있다.

### 6.5 UI 표면 전수 조작 + `AutomationId` 계약

`UiSurfaceE2ETests`가 고정하는 "무반응 버튼·빈 화면" 회귀 방지는 **이 전환의 필수 요구**다. FlaUI에는 Avalonia의 `VisualQuery`(시각 트리 순회)가 없으므로 **`AutomationId`가 조회의 유일한 언어 독립 키**가 된다(로컬라이즈된 `Content`/`Header`로 찾으면 언어 전환에서 깨진다).

| 규칙 | 내용 |
|------|------|
| 네이밍 | `<영역>.<요소>[.<식별자>]`, 소문자 ASCII 점 표기 — `shell.tab.grbl`, `jog.button.x.plus`, `job.button.cycleStart`, `status.lamp.grblState`, `viewer.canvas`, `dialog.ok` |
| 범위 | **상호작용 요소는 필수**(Button·TabItem·TextBox·ComboBox·ListBox·DataGrid·Canvas·MenuItem), 표시 전용은 권장 |
| 강제 | `GrblPilot.Wpf.Tests`에 "렌더 트리의 모든 상호작용 요소에 `AutomationId`가 있다" 테스트를 둔다(§6.3의 STA 하네스 재사용) |
| 사용 | FlaUI는 `element.FindFirstDescendant(cf => cf.ByAutomationId("…"))`로만 찾는다 |

전수 조작 시나리오(탭 7개 + 서브 탭 2개 + 보이는 버튼)는 유지하고, 각 클릭마다 **① 선택 반영 ② 내용이 붙어 있고 보이며 크기 ≠ 0 ③ 버튼이 죽어 있지 않음**을 단언한다. FlaUI에서는 ②를 `IsOffscreen=false` + `BoundingRectangle` 크기로, ①③을 각각 `SelectionItemPattern`/`InvokePattern.IsEnabled` + 결과(수신 라인·VM 스냅샷 파일)로 확인한다.

---

## 7. 진단·디버그 번들 (프로세스 경계 대응)

현행 계약(실패 시 `failure.txt` + `log.txt` + `state.txt` + `screen.png` 자동 생성)을 유지한다. 위치는 `%TEMP%\grblpilot-ui\<시나리오>\`(또는 `GRBLPILOT_UI_ARTIFACTS`).

| 파일 | 생산자 | 내용 |
|------|--------|------|
| `failure.txt` | 테스트 | 시나리오 이름·단언·수집한 로그 꼬리 |
| `log.txt` | **앱**(파일 로거) + 테스트 | 앱 진단(`IDiagnosticsService`, Trace) + `--binding-audit` 시 데이터바인딩 경고 + 시뮬레이터 로그 |
| `state.txt` | **앱**(`--state-interval`, 기본 1000ms) | VM 스냅샷(연결/상태/위치/버퍼/잡 진행/탭 인덱스 등 — 현행 `E2ESession.DumpState()`와 같은 항목) |
| `screen.png` | FlaUI `Capture.Element(창)` | **실제 창 픽셀** |

**앱의 테스트 모드 CLI 계약**(신규, `Services/TestMode/`):

```
GrblPilot.Wpf.App.exe
  --test-mode                   # DEBUG 자동 연결 대신 명시적 연결만, 파일 진단 활성
  --log <dir>                   # log.txt / state.txt 위치
  --connect tcp:127.0.0.1:2324  # 시작 직후 연결 (시나리오가 시뮬레이터를 먼저 띄운다)
  --no-activate                 # ShowActivated = false
  --offscreen                   # 창을 작업영역 밖 좌표에 배치
  --binding-audit               # 데이터바인딩 경고를 log.txt에 기록
  --state-interval <ms>
```

설계 근거: FlaUI는 다른 프로세스를 조작하므로 **VM에 직접 접근할 수 없다**. 상태를 파일로 내보내는 것이 유일하게 "VM 값과 그려진 화면을 교차 검증"하는 길이며, 이는 `docs/AGENTS.md`의 "표면을 바꾸면 VM 값이 아니라 실제로 그려진 컨트롤까지 단언한다"는 규율과 정확히 맞물린다(한쪽은 앱이 파일로, 다른 쪽은 UIA로 읽는다).

---

## 8. 단계별 계획

각 단계는 **독립 커밋**이며, 완료 기준은 공통으로 ① `dotnet build GrblPilot.slnx` **오류 0 / 경고 0** ② 해당 표면의 FlaUI/STA 시나리오 통과 ③ 바인딩 경고 0 ④ `Core.Tests`·`GrblSimulator.Tests` 회귀 0 ⑤ 500줄·한 클래스 한 파일 규칙 위반 0.

| Phase | 작업 | 완료 기준 |
|-------|------|-----------|
| **0. TFM·골격** | 전 프로젝트 `net10.0` 승격, `GrblPilot.Wpf.App` 생성 + `App.xaml` + Host + `AddGrblPilotWpfApp()` + 빈 `MainWindow`(탭 7개) + `AppThemes` | 앱이 뜨고 FlaUI가 창을 찾아 첫 탭을 클릭한다 |
| **1. 공용 인프라** | 서비스 9종 이식, 변환기 + `Converters.xaml`, `Locale/*.xaml`(221키×2) + `LocalizationService`, 테마(`ThemeMode`) | 언어 전환·테마 전환·다이얼로그 열기가 FlaUI로 통과 |
| **2. 소형 패널** | About, ErrorsAndAlarms, Connection, Language, StepperCalibration, Goto, Probing, Outline, WorkParameters | 각 뷰가 렌더되고 버튼이 산다(표면 조작) |
| **3. 코어 표면** | DROControl, SignalsControl, MachinePosition, FeedOverride, Spindle/Coolant, THC, Jog(+`JogButton`/`JogPanelInput`), MDI(+`MdiInput`), Console, StatusBar, `GrblTabView` | 조그·MDI·콘솔의 실기 경로 시나리오 통과(시뮬레이터가 받은 라인으로 확인) |
| **4. 작업 표면** | Job, GCodeList(+드래그&드롭·따라가기), Offsets, Settings, Tools, Macros, Wizards, Converters | 잡 실행 시나리오(스트리밍·일시정지·공구교환) 통과 |
| **5. 뷰어** | `ToolpathCanvas` + `ToolpathRenderer` + `ViewportDecorRenderer` + `NumericField` + `WindowFitting`(P/Invoke) + 하네스 | 픽셀 테스트(스트라이드/하이라이트) + FPS 실측 + 5만줄 주입 |
| **6. 표면·문서·정리** | `AutomationId` 전면 부여 + 전수 조작 시나리오 + 번들 + `AGENTS.md`/`architecture-redesign.md`/`project-status.md` 갱신 + **`GrblPilot.Avalonia.App` 삭제** | 표면 전수 조작 통과, 문서에 Avalonia 헤드 언급 0건 |

이행 기간에는 **두 헤드가 공존하되 Avalonia 헤드에 신규 기능을 넣지 않는다**(ADR-W8). 되돌릴 수 있는 상태를 Phase 6까지 유지하는 것이 목적이다.

---

## 9. 결정 기록 (ADR)

| ID | 결정 | 이유 | 대가·폴백 |
|----|------|------|-----------|
| **W1** | `net10.0-windows` + `UseWPF` | 설치된 SDK가 `10.0.302` 하나이고 .NET 10은 LTS(2025-11)다. WindowsDesktop `10.0.12` 설치됨 | WPF는 Windows 전용. 폴백 없음(전환의 정의) |
| **W2** | **WPF 단일 헤드로 전면 교체**(사용자 결정) | Avalonia 단일 헤드(2026-10-02)를 번복한다 | 크로스플랫폼 실행 포기. `architecture-redesign.md`·`readme.md`의 "크로스플랫폼" 서술 제거 |
| **W3** | **FlaUI 실기 창 자동화**(사용자 결정) | 실제 창·실제 프로세스를 본다. 픽셀 캡처가 진짜 화면이다 | `AGENTS.md`의 "포커스 비침범" 규칙과 충돌 → §6.2 규율로 관리. UI 프레임워크가 Avalonia/XPF headless 같은 대안이 없다(라이선스 필요) |
| **W4** | 뷰어는 **WPF 네이티브 `DrawingContext`** 로 그린다 | 투영·스트라이드가 이미 Core에 있고 그리기 API가 거의 1:1이다. 새 그리기 의존성 0 | 성능이 부족하면 `Freeze()`·`DrawingVisual` 캐시 → 그다음에야 대안 검토 |
| **W5** | Fluent 테마 + `ThemeMode`(실험 API)를 **`IThemeService` 한 파일에 격리** | 최신 WPF 기본 외형을 얻는다 | `WPF0001`이라 제거될 수 있다 → 그때 그 파일만 고친다(리소스 사전 직접 교체로 폴백) |
| **W6** | `AutomationId`를 **UI 계약**으로 삼는다 | FlaUI 조회가 로컬라이즈 텍스트에 의존하면 언어 전환에서 깨진다 | XAML에 문자열 1개 추가 비용(35 파일) |
| **W7** | `GrblPilot.UI`는 **계속 UI 프레임워크 무의존** | 이 전환이 View 계층에서 끝난 이유다. 반대로도 작동한다 | 없음(규칙 강화) |
| **W8** | 이행 기간 두 헤드 공존, **신규 기능 동결**, Phase 6에서 Avalonia 삭제 | 언제든 되돌릴 수 있는 상태 유지 | 이행 기간 중 UI 변경은 두 번(또는 새 헤드에만) |

---

## 10. 열어 둔 질문 (사용자 결정 필요)

| # | 질문 | 선택지 | 권장 |
|---|------|--------|------|
| Q1 | **조그 홀드**(누름/뗌)를 FlaUI로 어떻게 검증하나? 프로세스 경계 때문에 "VM 명령 직접 실행"이 불가하다 | (a) 조그 전용 UIA 커스텀 패턴을 앱이 노출 (`OnCreateAutomationPeer`) (b) 테스트 전용 커맨드 채널(파일/명명 파이프) (c) 마우스 주입(포커스 탈취·규칙 위반) (d) 이 항목만 `Wpf.Tests`(STA in-process)로 남긴다 | **(d) + (a)**: 배선은 in-process가 이미 고정하고, 실기 경로는 커스텀 패턴 1개로 확인 |
| Q2 | FlaUI 스위트 실행 정책 | (a) 항상 `ask` 게이트 (b) 사용자가 지시할 때만 (c) CI 전용 러너에서만 | **(a)** — 현행 "실기 창 검증은 ask 대상" 규칙 유지 |
| Q3 | 이행을 별도 브랜치로 할지 | (a) trunk에서 단계별 커밋 (b) `wpf-migration` 브랜치 후 합류 | **(b)** — 두 헤드 공존 기간이 길어 메인 이력이 흔들리지 않게 |
| Q4 | 레거시 WPF 자산 재사용 여부 — `CNC Controls`, `CNC GCodeViewer`(HelixToolkit.Wpf 3D), `CNC Controls Probing` | (a) 재사용하지 않는다 (b) 3D 뷰어만 HelixToolkit.Wpf로 교체 (c) 전반 재사용 검토 | **(a)** — 이식 비용이 이미 낮고, 레거시는 `DoEvents`·정적 싱글톤 규칙 위반이라 규율을 깬다 |
| Q5 | 폰트 정책(Avalonia는 `Inter` 동봉) | (a) 시스템 폰트(`Segoe UI`) (b) `Inter`를 리소스로 동봉 | **(a)** — 배포 단순, 다이얼로그·DataGrid 외형 일관 |
| Q6 | 툴바 아이콘(현재 이모지 `📂🔄📷⚙🔌🔒`) | (a) **Segoe Fluent Icons** 글리프로 교체 (b) 이모지 유지(흑백으로 보임) (c) `Path` 지오메트리 아이콘 | **(a)** — WPF는 컬러 이모지를 렌더하지 않는다 |
| Q7 | 지역화 저장 형식 | (a) `Strings.<culture>.xaml` 리소스 사전 유지 (b) `.resx` + `x:Static`(빌드 타임 검사) | **(a)** — 230건 `DynamicResource`가 그대로 살고 즉시 전환이 유지된다 |
| Q8 | 배포 형식 | `RuntimeIdentifier`/`PublishSingleFile`/코드 서명 여부 | 착수 시 결정 (Phase 6) |

---

## 11. 완료 정의 · 검증

### 11.1 기준선 (이 전환의 회귀 기준)

| 항목 | 현재 |
|------|------|
| 전체 테스트 | 840 통과 / 0 실패 / 1 skip + `GrblSimulator.Tests` 97 통과 |
| 빌드 | `GrblPilot.slnx` 오류 0 / 경고 0 |
| 런타임 바인딩 오류 | 0건(데이터가 흐르는 상태 포함) |
| 500줄 초과 파일 | 0개 |

### 11.2 목표 (전환 완료 시)

- `dotnet build GrblPilot.slnx` **오류 0 / 경고 0**(WPF0001 억제는 명시적 `NoWarn` 1곳)
- `Core.Tests`·`GrblSimulator.Tests` **전량 통과**(동일 개수 이상)
- `Wpf.Tests`: 바인딩 경고 0 + 뷰 배선 + 픽셀 렌더
- `UITests`: 시뮬레이터 + 실제 TCP + 실제 창으로 30개 상당 시나리오 통과
- 표면 전수 조작(탭 7 + 서브 탭 2 + 보이는 버튼) 통과
- 500줄·한 클래스 한 파일 규칙 위반 0
- 문서에 Avalonia 헤드·크로스플랫폼 서술 **0건**

### 11.3 단계별 게이트

Phase 0~6 각각: 빌드 0/0 → 해당 표면 시나리오 → 바인딩 경고 0 → 커밋(변경 파일 명시적 `git add`).

### 11.4 이 문서의 실측 검증 방법

- API·패키지: 리포지토리 **밖**(`%TEMP%`)에 `net10.0-windows` + `UseWPF` 프로브 프로젝트를 만들어 컴파일 → 0 오류/0 경고. `Xunit.StaFact 1.2.69`·`FlaUI.Core/UIA3 5.0.0` 복원 확인.
- 실패 케이스도 확인: `EndFigure` 없음(CS1061), `Typeface.Default` 없음(CS0117), `Color.FromUInt32` 없음(CS0117), `ThemeMode` = **error WPF0001**, `UseWindowsForms` 동시 사용 시 `Application/Point/Color/Brushes/Pen/SystemFonts/FlowDirection` 모호(CS0104 다수), 같은 어셈블리 `clr-namespace`에 `;assembly=`를 붙이면 MC3074.
- 방언 사용량: `GrblPilot.Avalonia.App`의 `.cs/.axaml`을 심볼별로 계수(§4.1 표).

---

## 12. 참고 자료

1. What's new in WPF for .NET 10 — <https://learn.microsoft.com/dotnet/desktop/wpf/whats-new/net100>
2. Breaking change: incorrect `DynamicResource` usage causes a crash (.NET 10) — <https://learn.microsoft.com/dotnet/core/compatibility/wpf/10.0/dynamicresource-crash>
3. 커스텀 스타일이 Fluent 테마를 덮는 문제 — <https://dev.to/s-iguchi09/controls-with-custom-styles-fall-back-to-the-old-look-under-the-wpf-fluent-theme-46ah>
4. `Application.ThemeMode` / `ThemeMode`(실험) — <https://learn.microsoft.com/dotnet/api/system.windows.application.thememode>
5. `Xunit.StaFact`(xunit v2 → 1.x 계열) — <https://github.com/AArnott/Xunit.StaFact>
6. `RenderTargetBitmap`: 표시된 적 없는 `Window`는 검게 나온다 — <https://stackoverflow.com/questions/79529321/is-there-a-way-to-capture-a-bitmap-view-of-a-wpf-window-which-is-never-shown>
7. `FormattedText` + `PixelsPerDip`(6-인자 생성자 obsolete) — <https://learn.microsoft.com/dotnet/api/system.windows.media.formattedtext.-ctor>
8. `UIElementAutomationPeer.CreatePeerForElement`(in-process 피어 구동) — <https://learn.microsoft.com/dotnet/api/system.windows.automation.peers.uielementautomationpeer.createpeerforelement>
9. FlaUI 5.0.0(NuGet, `net8.0-windows7.0` 이상) — <https://www.nuget.org/packages/FlaUI.UIA3>
10. Avalonia/XPF headless 테스트는 상용 라이선스가 필요(WPF용 headless가 없는 이유) — <https://docs.avaloniaui.net/xpf/testing/headless-testing>
11. 내부 문서: `docs/architecture-redesign.md`(UI 헤드 갱신 덧붙임), `docs/avalonia-app-review.md`(이번에 번복하는 결정의 근거), `docs/project-status.md`(§3.7·§3.9 뷰어·링크 성능 계약), `docs/gcode-viewer-design.md`(뷰어 설계), `docs/wpf-migration-file-map.md`(파일별 작업 목록)

---

*문서 버전: 1.0 — 2026-10-05*
*기준 리비전: `598285b` / 대상: GrblPilot v4.0 (WPF 단일 헤드)*
