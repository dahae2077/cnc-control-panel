# GrblPilot — WPF(.NET 10) UI 헤드 전환 설계

> **목적**: `GrblPilot`의 UI 헤드를 Avalonia 11에서 **WPF(.NET 10 LTS)** 로 전환하는 설계.
>
> **사용자 결정** (`dec-2dd32f08be77abdf`, 2026-10-05):
> ① **WPF 단일 헤드로 전면 교체** — 이식 완료 후 Avalonia 헤드를 삭제하고 **크로스플랫폼 실행은 포기**한다.
> ② UI 실기 검증은 **in-process UI 하네스**(`AutomationId` 기반, 창은 `ShowActivated=false`로 **실제로 띄운다**).
> ③ 이번 산출물은 **설계 문서**.
>
> **②의 경위**: 처음에는 FlaUI 실기 창 자동화로 정했으나 **오프스크린 창으로는 제대로 된 렌더링/레이아웃 검증이
> 안 된다**는 지적으로 재검토했다. FlaUI(프로세스 경계 + UIA 클라이언트) 대신 **WPF 자신의 UI Automation
> 프로바이더 계층을 in-process로 구동**하는 방식으로 확정했고, §6.2는 그 방식이 실제로 동작함을 이 저장소에서
> 측정한 결과다(전경 창 불변·`GetFocus()==0`·실제 픽셀 렌더).
>
> **기준 리비전**: `598285b`(2026-10-05)
> **검증 환경**: .NET SDK `10.0.302`, `Microsoft.WindowsDesktop.App 10.0.12`, `Microsoft.NETCore.App 10.0.12`, Windows/amd64
> **표기**: **[실측]** 은 이 문서를 쓰면서 이 저장소에서 직접 컴파일·실행·측정한 사실이다(§11.4).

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
| `GrblPilot.E2ETests` | 25 파일 / 2,962줄 | **이식** → `GrblPilot.UITests` (입력 방식만 교체) |
| `GrblPilot.Core.Tests` | 41 파일 / 5,773줄 | **그대로** (TFM만) |
| `GrblSimulator`(+Tests) | 97 테스트 통과 | **그대로** |

**결론 네 줄**

1. 이 전환의 값은 UI 로직이 아니라 **① XAML 방언 이식 ② 컴파일 바인딩 안전망 대체 ③ UI 검증 하네스의 입력 방식 교체**에 쓰인다. 로직 재사용으로 **25,093줄(Core+Infrastructure+UI)이 그대로 살아남고**, 이식 대상은 **7,664줄(View 계층 + 하네스)** 이다.
2. 기존 `GrblPilot.UI`가 이미 UI 프레임워크 무의존이라 **ViewModel은 한 줄도 바뀌지 않는다.** 이는 `docs/avalonia-app-review.md` §213이 기록한 "WPF → Avalonia 이행 비용을 View 계층으로 국한시킨 결정"이 **역방향으로도 그대로 작동**한다는 뜻이다.
3. **UI 검증은 Avalonia headless의 대응물을 새로 만들 필요가 없다**: WPF는 자기 UI Automation 프로바이더(`AutomationPeer`)를 in-process로 부를 수 있고, 좌표·입력 주입 없이 **ID로 조작**할 수 있다. 오히려 오늘의 `E2EInput`(좌표 히트테스트 + 렌더 틱 강제)보다 결정적이다(§6).
4. **픽셀 판정과 비전 판정을 분리한다**: "그려졌다/변화가 있다"는 픽셀로 세고, **"레이아웃이 깨졌다·부자연스럽다"는 비전 모델로 본다**(§6.5, `AGENTS.md`).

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
- **디버그 번들 계약**(`failure.txt`·`log.txt`·`state.txt`·`screen.png`) — in-process 하네스라 그대로 유지된다(§7)
- `tools/verify-grbl-protocol.ps1`(프로토콜 검증, UI 무관)

### 2.2 이식 (값이 드는 곳)

| # | 항목 | 규모 | 난이도 |
|---|------|------|--------|
| 1 | XAML 방언 (`Spacing`·`IsVisible`·`ToolTip.Tip`·`using:`·`Selector`) | 35 파일 / 172건 (실측, §4.1) | 낮음(기계적)·양 많음 |
| 2 | 앱 계층 서비스 + 커스텀 컨트롤 + 렌더러 | 55 C# 파일 | 낮음~중간 (§4) |
| 3 | 뷰어 캔버스·데코 렌더러 | 2 파일 675줄 | 중간 (§5) |
| 4 | 바인딩 안전망 대체 (`x:DataType` → 런타임 경고 테스트) | 신규 1 파일 | 중간 (§6.7) |
| 5 | UI 하네스 (`AutomationId` 조회 + peer 구동 + 픽셀 캡처) | 신규 프로젝트 1개 + 헬퍼 4~5 파일 | 중간 (§6) |
| 6 | `AutomationId` 전면 부여 (하네스 조회의 유일한 언어 독립 키) | 35 XAML | 중간 (§6.8) |

### 2.3 삭제·폐기

- `GrblPilot.Avalonia.App` 전체, `Avalonia.Headless.XUnit` 기반 테스트 부트스트랩(`TestAppBuilder`/`TestApp.axaml` ×2), `AppThemes.Install`의 Avalonia 테마 설치, `avares://` URI.
- `E2EInput`의 Avalonia 입력 주입·`AvaloniaHeadlessPlatform.ForceRenderTimerTick` — 대응물은 `AutomationPeer` + 디스패처 펌프(§6.1).
- **크로스플랫폼 실행**: `docs/architecture-redesign.md`·`AGENTS.md`·`readme.md`에 남은 "크로스플랫폼 확장 가능" 서술을 **명시적으로 지운다**(ADR-W2).
- `Avalonia` 6개 패키지. **FlaUI는 검토 후 채택하지 않는다**(ADR-W3).

---

## 3. 대상 프레임워크·프로젝트 구성

### 3.1 TFM과 패키지

| 프로젝트 | 현재 | 목표 TFM | 비고 |
|----------|------|----------|------|
| `GrblPilot.Core` | `net9.0` | `net10.0` | LTS 통일. 순수 .NET 유지 |
| `GrblPilot.Infrastructure` | `net9.0` | `net10.0` | |
| `GrblPilot.UI` | `net9.0` | `net10.0` | **UI 프레임워크 무의존 — 불변 규칙** |
| `GrblPilot.Avalonia.App` | `net9.0` | **삭제**(Phase 6) | 이행 기간에는 `net10.0`으로 유지해 회귀 안전망으로 쓴다 |
| **`GrblPilot.Wpf.App`** | — | `net10.0-windows` + `UseWPF` | WinExe. 단일 UI 헤드 |
| **`GrblPilot.Wpf.Tests`** | — | `net10.0-windows` + `UseWPF` | 뷰 단위(컨트롤·리소스·바인딩 경고·픽셀 단언). 빠르고 병렬 가능 |
| **`GrblPilot.UITests`** | — | `net10.0-windows` + `UseWPF` | 실기 경로(앱 호스트 + 시뮬레이터 + 실제 TCP). 직렬 |
| `GrblPilot.IntegrationTests` | `net9.0`(Avalonia) | `net10.0` | 헤드 비의존 테스트만 잔류 |
| `GrblPilot.Core.Tests` | `net9.0` | `net10.0` | |
| `GrblPilot.ViewerHarness` | `net9.0`(Avalonia) | `net10.0-windows` | `GrblPilot.Wpf.ViewerHarness` |
| `GrblSimulator(.Tests)` | `net9.0` | `net10.0` | |

패키지(**실측**: `net10.0-windows` 프로젝트에서 복원·컴파일 확인):

| 패키지 | 버전 | 근거 |
|--------|------|------|
| `Microsoft.Extensions.Hosting` / `DependencyInjection` / `Logging` | `10.0.x` | 런타임 `10.0.12` 설치됨. 정확한 패치는 `dotnet add package`로 확정 |
| `CommunityToolkit.Mvvm` | `8.4.2` | 현행 유지(프레임워크 무관) |
| ~~`Xunit.StaFact`~~ | — | **채택하지 않았다**: `[WpfFact]`는 테스트마다 새 STA 스레드를 주는데 `Application`은 프로세스 전역·첫 스레드 고정이라 두 번째 테스트부터 `VerifyAccess`로 실패한다(§6.3-4, 실측). 하네스가 UI 스레드를 직접 소유하므로 테스트는 평범한 `[Fact]`다 |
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
│   ├── Services/                       # 앱 계층 서비스 9종
│   ├── Locale/                         # Strings.ko-KR.xaml, Strings.en-US.xaml (221키 × 2)
│   ├── Extensions/                     # AddGrblPilotWpfApp() / AddGrblPilotWpfHost()
│   ├── app.manifest                    # DPI PerMonitorV2
│   └── appsettings.json
├── GrblPilot.Wpf.Tests/                # 뷰 단위 + 바인딩 경고 + 픽셀 단언
├── GrblPilot.UITests/                   # 실기 경로 (같은 하네스, 앱 호스트 전체 + 시뮬레이터)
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
<!-- GrblPilot.UITests/GrblPilot.UITests.csproj — FlaUI 의존 없음 -->
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>            <!-- STA + 시각 트리·AutomationPeer·RenderTargetBitmap -->
    <NoWarn>$(NoWarn);WPF0001</NoWarn>
    <IsPackable>false</IsPackable>
  </PropertyGroup>
  <ItemGroup>
    <!-- No Xunit.StaFact: the harness owns the UI thread (Support/UiPlatform.cs), so scenarios are
         plain [Fact] methods. See §6.3-4 for the measured reason. -->
    <PackageReference Include="FluentAssertions" Version="6.12.2" />
    <PackageReference Include="NSubstitute" Version="5.3.0" />
    <PackageReference Include="xunit" Version="2.9.2" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.8.2" />
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.12.0" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\GrblPilot.Wpf.App\GrblPilot.Wpf.App.csproj" />
    <ProjectReference Include="..\GrblSimulator\GrblSimulator.csproj" />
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
| `x:DataType` | 32 | **없음** | 삭제. 컴파일 검사 → §6.7 런타임 경고 테스트로 대체 |
| `xmlns:x="using:…"` | **30 파일** | `clr-namespace:…` | **`;assembly=GrblPilot.UI` 필요**(다른 어셈블리). 같은 어셈블리는 `;assembly` **금지** [실측 MC3074] |
| `Spacing="4"` | **74** (22 파일) | **없음** | 자식 `Margin` 또는 `Style`. **가장 큰 기계적 편집** |
| `IsVisible="{Binding …}"` | **25** | `Visibility`(enum) | `BooleanToVisibilityConverter` 필요(bool↔enum) |
| `ToolTip.Tip="…"` | **36** (9 파일) | `ToolTip`/`ToolTipService.Tip` | 이름 교체 |
| `Style Selector="…"` | 7 | `Style`(+`x:Key`/`TargetType`) + `BasedOn` | 재작성(7건) — 함정 §4.6-2 |
| `NumericUpDown` | 4 (2 파일) | **없음** | `NumericField` 컨트롤로 승격(로직은 이미 `GrblPilot.UI`의 `NumericFieldViewModel`) |
| `ControlTheme` / `Classes` / `Transitions` / `PseudoClasses` | 0 / 0 / 0 / 1 | — | 이식 없음 |
| `controls:WindowFitting.FitToWorkArea="True"` | 1 | `RegisterAttached` DP | 부착 속성 문법은 동일, 구현만 교체(§4.4) |
| `Avalonia.Controls.DataGrid` | 1 뷰 | `System.Windows.Controls.DataGrid` (`UseWPF` 포함) | 열·정렬·선택 API 미세 차이 |
| 툴바 아이콘 이모지 (`Content="📂"` 등) | 6 (MainWindow) | 동일 XAML | **WPF는 컬러 이모지를 렌더하지 않는다** → 아이콘 글리프 정책 결정(§10 Q6) |
| **`AutomationProperties.AutomationId`** | 0 | **추가 필요** | §6.8 — 하네스 조회의 유일한 키 |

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
| `Controls/ToolpathCanvas.cs` | 324 | `Control.Render(DrawingContext)` → `FrameworkElement.OnRender(DrawingContext)`; `OnPointerPressed/Moved/Released/WheelChanged` → `OnMouseLeftButtonDown`/`OnMouseMove`/`OnMouseLeftButtonUp`/`OnMouseWheel`; `InvalidateVisual`/`ArrangeOverride`/`OnDataContextChanged`는 동명; `DragDrop` → `AllowDrop` + `DragOver`/`Drop`(`DragEventArgs`); `DispatcherTimer` 동명 |
| `Controls/JogButton.cs` | 131 | 포인터 눌림/뗌 → `MouseLeftButtonDown/Up` + `CaptureMouse()` (홀드 조그 — §6.3-3) |
| `Controls/JogPanelInput.cs` | 200 | 포인터·키 → `OnKeyDown/OnKeyUp`; `TopLevel.GetTopLevel` → `Window.GetWindow(this)` |
| `Controls/MdiInput.cs` | 165 | 키 입력 → `OnKeyDown`; `TopLevel` → `Window.GetWindow(this)` |
| `Controls/WindowFitting.cs` | 100 | `AvaloniaProperty.RegisterAttached` → `DependencyProperty.RegisterAttached` + `PropertyMetadata` 콜백; `window.Screens.ScreenFromWindow` → **P/Invoke** (`MonitorFromWindow` + `GetMonitorInfo` + `GetDpiForWindow`). **WinForms를 켜지 않는다 [실측]** |
| `Features/Console/ConsoleView.axaml.cs` | 152 | 자동 스크롤 → `ScrollViewer.ScrollToEnd()` (View 전용 관심사 유지) |
| `Features/Job/GCodeListView.axaml.cs` | 212 | 실행 라인 따라가기(`ScrollIntoView`) + `DragDrop` 이벤트 이름 교체 |
| `Features/Viewer/ToolpathView.axaml.cs` | 31 | `TopLevel` → `Window.GetWindow(this)` |
| `Converters/*.cs` | 73+87 | `Avalonia.Data.Converters.IValueConverter` → `System.Windows.Data.IValueConverter` (**시그니처 동일**) + `Converters.xaml`의 키 재사용 |
| 코드비하인드 스텁 23개 | 6~50줄 | `InitializeComponent()`만 — 네임스페이스만 교체 |

### 4.5 렌더링 API (뷰어)

| Avalonia | WPF | 실측 |
|----------|-----|------|
| `DrawingContext.DrawGeometry/DrawLine/DrawEllipse/DrawText`, `Pen`, `SolidColorBrush`, `StreamGeometry` | 동일 이름 | ✔ 컴파일 확인 |
| `StreamGeometryContext.BeginFigure(Point, bool isFilled)` + `EndFigure(bool isClosed)` | **`EndFigure` 없음** → `BeginFigure(Point, bool isFilled, bool isClosed)` | ✔ [실측] |
| `LineTo(Point)` | `LineTo(Point, bool isStroked, bool isSmoothJoin)` | ✔ [실측] |
| `context.FillRectangle(brush, rect)` | **없음** → `DrawRectangle(brush, null, rect)` | 문서상 부재 |
| `Color.FromUInt32(uint argb)` | **없음** → `Color.FromArgb(byte,byte,byte,byte)` 어댑터 1개(3건·2파일) | ✔ [실측 CS0117] |
| `new FormattedText(text, culture, flow, Typeface.Default, size, brush)` | `Typeface.Default` 없음 → `new Typeface(SystemFonts.MessageFontFamily, …MessageFontStyle, …MessageFontWeight, FontStretches.Normal)`; `FormattedText`는 **`pixelsPerDip` 인자 필수**(6-인자 생성자는 obsolete) → `VisualTreeHelper.GetDpi(this).PixelsPerDip` | ✔ [실측] |

### 4.6 .NET 10 WPF 함정 (실측·인용)

1. **`DynamicResource` 타입 불일치가 이제 크래시한다** — .NET 10의 문서화된 breaking change. 리소스 타입과 대상 속성 타입이 다르면 `XamlParseException`으로 죽는다(이전에는 기본값으로 조용히 넘어감). 우리는 `DynamicResource` 230건이 **전부 문자열**이라 위험은 낮지만, 테마 브러시·컨버터를 `DynamicResource`로 옮길 때 타입을 반드시 맞춘다. (출처 §12-2)
2. **커스텀 스타일이 Fluent 테마를 조용히 덮는다** — Fluent는 `{x:Type Button}` 키의 *암시적* 스타일로 들어오므로, 같은 키로 앱 스타일을 정의하면 Aero2 외형으로 퇴화하고 **예외도 경고도 없다**. 규칙: 앱 스타일은 별도 `ResourceDictionary` 파일에 두고 **`BasedOn="{StaticResource {x:Type Button}}"`** 를 쓴다. `Selector=` 7건이 정확히 이 자리다. (출처 §12-3)
3. **`ThemeMode`는 .NET 10에서도 실험 API**(`WPF0001`)이고 **[실측] 심각도가 error**다 → `<NoWarn>$(NoWarn);WPF0001</NoWarn>`로 억제하고 `IThemeService` **한 파일에만** 격리한다. 제거되면 그 파일만 고친다(ADR-W5).
4. **`UseWindowsForms`를 같이 켜면 안 된다** — [실측] `Application`·`Point`·`Color`·`Brushes`·`Pen`·`SystemFonts`·`FlowDirection`이 전부 모호해져 빌드가 무너진다. 모니터 열거는 P/Invoke로 한다(§4.4).
5. **`x:DataType`이 없다는 것은 곧 컴파일 검사가 없다는 뜻**이다 — 오타 바인딩은 런타임에 조용히 null이 된다. §6.7이 이 자리를 대신 채운다: **현재 `BindingWarningTests`(156줄)의 가치가 WPF에서는 더 커진다.**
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
| 재드로우 트리거 | VM `PropertyChanged` → `InvalidateVisual()` | `OnRender`가 그린 내용을 보유하므로 동일하게 동작 |
| 지오메트리 | 한 move 종류당 `StreamGeometry` 1개 | **`Freeze()` 추가** — WPF는 Freezable이 아니면 리소스 비용을 매 프레임 다시 낸다 |
| 브러시·펜 | 정적 필드 | 정적 필드를 **`Freeze()`** |
| 텍스트 오버레이·뷰 큐브 | `FormattedText` + `DrawText` | `Typeface` 구성 + `pixelsPerDip`(§4.5) |
| 입력 제스처 | 좌=오빗, 중/우=팬, 휠=줌 | `OnMouse*`로 이름만 교체 |
| 드래그&드롭 | 파일 드롭 → `FileDropped` | `AllowDrop` + `Drop` |

**하지 않는 것**: SkiaSharp 의존을 새로 넣지 않는다(ADR-W4). Avalonia 시절 "Skia 배치 경로는 실사용에서 느려지면 추가"라는 보류 결정은 **WPF에서는 의미가 없다** — 필요해지면 그때 WPF용 대안을 별도 결정으로 검토한다. `CNC GCodeViewer`(레거시 HelixToolkit.Wpf 3D)로 갈아타는 선택지도 있다(§10 Q4).

**검증은 두 갈래로 나눈다**(§6.5):

| 판정 대상 | 수단 |
|-----------|------|
| 그려졌다/안 그려졌다, 스트라이드 여부, 진행 하이라이트가 늘었다/줄었다 | `RenderTargetBitmap` 픽셀 **계수**(숫자) |
| **레이아웃이 깨졌다·겹쳤다·부자연스럽다** | **`screen.png`를 비전 모델로 해석**(`AGENTS.md` 규칙) |

`GrblPilot.Wpf.ViewerHarness`(이식)로 FPS·스트라이드 동작을 실측한다.

---

## 6. 테스트 전략 — in-process UI 하네스

### 6.0 계층

| 계층 | 프로젝트 | 방식 |
|------|----------|------|
| 단위 | `GrblPilot.Core.Tests`, `GrblSimulator.Tests` | 그대로 |
| 헤드 비의존 통합 | `GrblPilot.IntegrationTests` | 그대로(`net10.0`, 모의 통신) |
| 뷰 단위 | **`GrblPilot.Wpf.Tests`** | `[WpfFact]` + 하네스: 컨트롤·변환기·리소스·**바인딩 경고**·픽셀 단언 |
| 실기 경로 | **`GrblPilot.UITests`** | 같은 하네스 + 실제 앱 호스트(`AddGrblPilotWpfApp()`) + `GrblSimulator` + **실제 TCP** |

둘을 나누는 이유는 오늘의 `IntegrationTests`/`E2ETests` 분리와 같다: 앞은 빠르고 병렬로 돌고, 뒤는 시뮬레이터·전역 창 상태 때문에 `[Collection]`으로 직렬화된다.

### 6.1 하네스 (`GrblPilot.UITests/Support/Ui*`)

| 구성 요소 | 제공 | 근거(실측) |
|-----------|------|------------|
| `UiPlatform` | **프로세스 전역 UI 스레드 1개**(STA + `Application` + `Dispatcher.Run`)를 소유하고 시나리오를 그 위에서 실행 | §6.3-4 |
| `UiSession.Start()` | 실제 컴포지션 루트 + `MainWindow`를 **`ShowActivated=false` + `ShowInTaskbar=false`로 `Show()`** | 포커스 탈취 0 (§6.2) |
| `Ui.Find<T>(id)` | `AutomationProperties.AutomationId`로 시각 트리 조회 | 동작 확인 |
| `Ui.Invoke(id)` | peer `InvokePattern.Invoke()` — 버튼·메뉴항목 "클릭" | 바인딩된 명령 실행 확인(invoked=1) |
| `Ui.SetValue(id, text)` | peer `ValuePattern.SetValue` — 입력 상자 | VM 속성 반영 확인 |
| `Ui.SelectTab(id)` | `TabControlAutomationPeer.GetChildren()` → `TabItemAutomationPeer` + `SelectionItemPattern.Select()` | `SelectedIndex` + VM 둘 다 1 |
| `Ui.Toggle(id)` / `Ui.Expand(id)` / `Ui.Scroll(id)` | `TogglePattern` / `ExpandCollapsePattern` / `ScrollPattern` | 같은 규칙(패턴 우선) |
| `Ui.Text(id)` | peer `GetName()` — **그려진 텍스트** | `'Run:1'` 읽음 |
| `Ui.IsVisible(id)` / `Ui.Bounds(id)` | peer `IsOffscreen()` / `GetBoundingRectangle()` | "빈 패널" 회귀 방지 |
| `Ui.Key(id, Key.Enter)` | `RaiseEvent(KeyEventArgs)` — 포커스·주입 없음 | 전달 확인 |
| `Ui.Hold(id, …)` | 컨트롤의 **공개 API** 또는 조그 전용 UIA 패턴 — 마우스 합성 금지(§6.3-3) | — |
| `Ui.Pump()` | `Dispatcher.Invoke(() => {}, DispatcherPriority.Background)` | Input 우선순위 누락 방지(§6.3-1) |
| `Ui.Capture(path)` | `RenderTargetBitmap` → PNG (`screen.png`) | 창 렌더 9,043px |

부가: `IUiDispatcher`는 그대로 주입되므로 `StatusPollingService`·잡 스트리밍이 UI 스레드로 마샬링하는 경로까지 실제로 돈다.

### 6.2 하네스가 실제로 동작함을 측정한 결과 (프로브 실행)

`net10.0-windows` 프로브 프로그램으로 두 형태를 같은 코드로 돌린 결과다(§11.4).

| # | 측정 | 결과 |
|---|------|------|
| 1 | `ShowActivated=false` + `Show()` 창이 **활성화되지 않는가** | ✅ `window.IsActive == false` |
| 2 | **전경 창이 바뀌지 않는가**(전체 실행 전후) | ✅ `GetForegroundWindow()` 불변 — 클릭·텍스트 입력·모달 대화상자·캡처를 모두 거친 뒤에도 동일 |
| 3 | 키 입력이 이 프로세스로 라우팅되는가 | ✅ `GetFocus() == 0` (라우팅 안 됨) |
| 4 | 레이아웃이 실제로 계산되는가 | ✅ `ActualWidth/Height` > 0 (루트 1184×761) |
| 5 | **실제 픽셀이 렌더되는가** | ✅ 9,043px(창) / 9,153px(비표시 호스트) |
| 6 | **띄우지 않은 `Window`는?** | ❌ **0px** — 문서화된 함정. `Show()`가 필요한 이유 |
| 7 | ID로 버튼 클릭 | ✅ `InvokePattern` → 바인딩된 명령 실행 |
| 8 | ID로 그려진 텍스트 읽기 | ✅ peer `GetName() == "Run:1"` |
| 9 | ID로 탭 선택 | ✅ `SelectedIndex=1` **및** VM 속성=1(양방향 바인딩까지) |
| 10 | ID로 입력 상자 값 변경 | ✅ VM 속성 반영 |
| 11 | 모달 `ShowDialog` | ✅ 열리고 닫힘(중첩 펌프) — 창은 계속 비활성 |
| 12 | 종료 후 잔여 창 | ✅ 없음 |

→ **FlaUI 없이, 좌표 없이, 포커스 없이, ID만으로 실기 경로를 검증할 수 있다.**

### 6.3 함정 (실측)

1. **펌프 우선순위** — peer는 클릭을 `DispatcherPriority.Input`(5)으로 게시한다. `Loaded`(6)에서 flush하면 **작업이 남는다**(실측: Loaded 펌프 후 `invoked=0`, Background 펌프 후 `invoked=1`). 하네스의 `Pump()`는 **`Background`** 기준으로 내려서 flush한다. (Avalonia의 `Dispatcher.UIThread.RunJobs()`에 해당)
2. **구체 peer 타입에 캐스팅하지 않는다** — `TabItem`의 자체 peer는 `TabItemWrapperAutomationPeer`이고 그 부모는 `FrameworkElementAutomationPeer`이며 **`SelectionItem` 패턴이 없다**(실측). 항목 peer는 컨트롤 peer를 통해 얻는다: `TabControlAutomationPeer.GetChildren()` → `TabItemAutomationPeer`(패턴 있음). 규칙: **항상 provider 인터페이스(`IInvokeProvider` 등)로만 다룬다.**
3. **마우스/키 합성은 홀드형 입력에 쓸 수 없고 창을 활성화시킨다** — `MouseLeftButtonDownEvent`를 라우티드 이벤트로 발생시키면 `ButtonBase`가 **장치의 버튼 상태**를 읽으므로 `IsPressed=false`, `Mouse.Captured=null`, `Click` 없음이었고, **오히려 `window.IsActive`가 true가 됐다**(실측). 따라서:
   - 조그 홀드(누름/뗌)는 **컨트롤의 공개 API**로 구동한다(예: `JogButton.StartJog()`/`StopJog()` 또는 조그 전용 UIA 패턴).
   - 누름/뗌 → 명령 배선 자체는 뷰 단위 테스트(`Wpf.Tests`)가 고정한다.
4. **`[WpfFact]`(Xunit.StaFact)와 프로세스 전역 `Application`은 함께 쓸 수 없다** — StaFact는 테스트마다 새 STA 스레드를 주는데 `Application.Current`는 프로세스 전역이고 **처음 만든 스레드에 고정**된다. 그래서 두 번째 테스트부터 ViewModel의 `IThemeService.Apply` → `Application.ThemeMode`가 `VerifyAccess`로 실패한다(실측: Phase 0 첫 실행에서 3건 중 2건 실패, 원인이 이 한 줄로 드러남).
   - 해법: 하네스가 **UI 스레드 1개를 직접 소유**한다(`Support/UiPlatform.cs` — 백그라운드 STA 스레드가 `Application`을 만들고 `Dispatcher.Run()`으로 계속 펌프). 시나리오 본문 전체가 `UiPlatform.Run(...)`으로 그 스레드에 실린다.
   - 결과: 테스트 메서드는 평범한 `[Fact]`이고 **`Xunit.StaFact` 의존이 사라진다**(패키지 1개 제거).
   - 파생: `GetFocus()` 같은 스레드 단위 Win32 질의는 **UI 스레드에서** 물어야 의미가 있다(테스트 스레드에는 입력 큐가 없다). 그래서 포커스 단언도 `UiPlatform.Run` 안에서 한다.
5. **`Dispatcher.BeginInvoke`의 반환값은 awaitable이라 폐기를 명시해야 한다** — `async` 메서드에서 반환값을 버리면 CS4014가 뜬다(실측: 경고가 `BeginInvoke` 호출 위치를 가리킴). `_ = dispatcher.BeginInvoke(...)`로 명시 폐기하고, 실행 본문은 `async void` 헬퍼에 둔다(결과·예외는 모두 `TaskCompletionSource`로 흘려보내므로 누출이 없다).
6. **셸 부팅에는 앱 계층 서비스 3종이 필수**다 — `IShellFeatures.Optional<T>()`도 `GetService`로 **인스턴스를 만들기** 때문이다: `IAppConfigService`(AppConfig·GCodeViewerConfig VM), `IMessageBoxService`(GCodeList·MacroExecute·Tool VM), `IMacroEditorService`(MacroExecute VM). Phase 0이 셋을 함께 이식한 이유이고, 나머지 UI 프레임워크 의존 구현은 Phase 1로 미뤘다.
7. **WPF 프로젝트의 암시적 using에는 `System.IO`가 없다**(Avalonia/일반 SDK와 다름) — 파일 IO를 쓰는 이식 파일에는 `using System.IO;`를 명시한다(실측: `File`/`Path`/`Directory` CS0103).

### 6.4 포커스 계율 (창을 띄우는 것이 허용된 전제)

| 규칙 | 내용 |
|------|------|
| 창은 **실제로 띄운다** | 렌더링·레이아웃·모달 대화상자·화면 작업영역이 진짜가 된다(§6.2-6이 이유) |
| **`ShowActivated=false` + `ShowInTaskbar=false`** | 포커스·키 입력·작업 표시줄을 건드리지 않는다(§6.2-1~3) |
| **대화상자는 소유 창이 활성일 때만 활성화**(앱 규칙) | `WindowService`·`MessageBoxService`는 `ShowActivated = owner.IsActive`로 띄운다. 앱이 뒤에 있는데 대화상자가 앞으로 튀어나오면 사용자의 다른 작업을 가로채고, 하네스에서는 전경 탈취가 된다 — 실측: 이 규칙이 없어 두 시나리오가 전경 창 변경으로 실패했고, 규칙을 넣어 통과했다 |
| **좌표 클릭·마우스/키 주입 금지** | 합성 라우티드 이벤트도 창을 활성화시킨다(§6.3-3). 조작은 peer 패턴 + ID |
| 창은 `finally`에서 닫는다 | 방치된 창 금지 |
| 화면에 잠시 보인다 | 스위트는 짧게 유지하고, 장시간 스위트는 실행 전에 알린다 |
| **가드는 "우리가 전경을 가져갔나"를 본다** | "전경 창이 변했나"가 아니다 — 사용자가 시나리오 도중 창을 바꿀 수 있고, 그 둘을 구분하지 못하는 실패는 flaky하다. 하네스는 `Application.Current.Windows` 중 하나가 전경이면 실패시킨다 |

> 이 방식은 `AGENTS.md`의 "UI 검증은 사용자 데스크톱을 침범하지 않는다" 규칙과 **충돌하지 않는다**: 포커스·입력·작업 표시줄을 건드리지 않는다는 것이 그 규칙의 핵심이고, 하네스는 그것을 실측으로 지킨다.

### 6.5 픽셀 단언 vs 비전 해석 (역할 분리)

| 판정 | 수단 | 예 |
|------|------|-----|
| **기계적 픽셀 사실** | `RenderTargetBitmap` 픽셀 계수 | "툴패스가 그려졌다", "스트라이드로 줄었다", "실행 하이라이트가 늘었다", "빈 화면이 아니다" |
| **외형의 자연스러움** | **비전 모델로 PNG 해석** | "레이아웃이 깨졌다", "컨트롤이 겹쳤다", "글씨가 잘렸다", "부자연스럽다" |

**비전 해석은 선택이 아니라 규칙이다**: 픽셀 임계값·히스토그램 같은 비-비전 분석으로 레이아웃 결함을 판정하지 않는다.
실패 시 `E2EArtifacts`가 만든 `screen.png`(실제 창 렌더)를 **비전 모델**(`deepseek-v4-vision` 급)로 읽는다 — `AGENTS.md`
'UI 디버깅' 절차와 같은 규칙이며, 이 전환으로 스크린샷 경로가 headless 캡처에서 **실제 창 렌더**로 바뀌어 오히려 정확해진다.

### 6.6 기존 시나리오 이식 — 입력 방식만 교체

| 현재(E2ETests) | 하네스 | 비고 |
|----------------|--------|------|
| `E2EInput.Click(window, control)` (좌표 + 히트테스트) | `Ui.Invoke(id)` | 좌표·히트테스트 불확정성이 사라진다 |
| `E2EInput.TypeAndEnter(window, control, text)` | `Ui.SetValue(id, text)` + `Ui.Key(id, Enter)` | |
| `E2EInput.WaitFor(cond, timeout)` | `Ui.WaitFor(cond, timeout)`(펌프 + 조건) | 동일 계약 |
| `VisualQuery.Find/FindAll/Texts` | `Ui.Find(id)` / `Ui.Text(id)` / `Ui.IsVisible(id)` | 조회 키가 **언어 독립**이 된다 |
| `Window.CaptureRenderedFrame()` | `Ui.Capture(path)` (`RenderTargetBitmap`) | 실제 창 렌더 |
| `Logger.Sink`(Avalonia 경고) | `ILoggerProvider`(앱 진단) + `PresentationTraceSources`(바인딩 경고) | §6.7 |
| `session.DumpState()` | **그대로** | 프로세스 경계가 없다 |
| `session.Simulator.DropConnection()` | **그대로** | |

30개 시나리오(연결·리셋·MDI·조그·공구교환·프로그램 목록·뷰어·표면 전수 조작·링크 단절·언어·번들)는 **시나리오 본문을 유지하고 입력 헬퍼 호출만 치환**한다. 파일별 매핑은 `docs/wpf-migration-file-map.md` §4.2.

### 6.7 바인딩 안전망 (필수)

현행 `BindingWarningTests`(156줄, 3 테스트)를 이식하되 관찰 수단만 교체한다:

| 현행 | WPF |
|------|-----|
| `Avalonia.Logging.Logger.Sink = sink` | `PresentationTraceSources.Refresh()` 후 `DataBindingSource.Switch.Level = Warning` + 전용 `TraceListener` |
| `[AvaloniaFact]` | `[WpfFact]` |
| `x:DataType`(컴파일) + DataTemplate 런타임 경고 | **런타임 경고가 유일한 검사** → 테스트 가치 상승 |
| "가드를 지키는 가드"(`TheSink_Observes_A_BrokenBinding`) | **반드시 이식** — 깨진 바인딩을 실제로 관찰하는지 증명해야 위 테스트가 공허하게 통과하지 않는다 |

같은 리스너를 `log.txt`로도 흘려보내면(§7) 모든 UITests 시나리오에서 바인딩 경고를 사후 검사할 수 있다.

### 6.8 UI 표면 전수 조작 + `AutomationId` 계약

`UiSurfaceE2ETests`가 고정하는 "무반응 버튼·빈 화면" 회귀 방지는 **이 전환의 필수 요구**다. 조회 키는 `AutomationId`다(로컬라이즈된 `Content`/`Header`로 찾으면 언어 전환에서 깨진다).

| 규칙 | 내용 |
|------|------|
| 네이밍 | `<영역>.<요소>[.<식별자>]`, 소문자 ASCII 점 표기 — `shell.tab.grbl`, `jog.button.x.plus`, `job.button.cycleStart`, `status.lamp.grblState`, `viewer.canvas`, `dialog.ok` |
| 범위 | **상호작용 요소는 필수**(Button·TabItem·TextBox·ComboBox·ListBox·DataGrid·Canvas·MenuItem), 표시 전용은 권장 |
| 강제 | `GrblPilot.Wpf.Tests`에 "렌더 트리의 모든 상호작용 요소에 `AutomationId`가 있다" 테스트를 둔다 |
| 목록 | 초안은 `docs/wpf-migration-file-map.md` §5 |

전수 조작 시나리오(탭 7개 + 서브 탭 2개 + 보이는 버튼)는 유지하고, 각 클릭마다 **① 선택 반영 ② 내용이 붙어 있고 보이며 크기 ≠ 0 ③ 버튼이 죽어 있지 않음**을 단언한다. 하네스에서는 ① `Ui.SelectTab`/VM 값, ② `Ui.IsVisible`+`Ui.Bounds`, ③ `peer.IsEnabled()` + 결과(수신 라인·VM 스냅샷)로 확인한다.

---

## 7. 진단·디버그 번들 (현행 계약 유지)

in-process이므로 **프로세스 경계가 없다** → 현재 계약을 그대로 유지한다. 별도 테스트 모드 CLI도 필요 없다.

| 파일 | 생산자 | 내용 |
|------|--------|------|
| `failure.txt` | 테스트 | 시나리오 이름·단언·로그 꼬리 |
| `log.txt` | 테스트 | 앱 진단(`IDiagnosticsService`, Trace) + **데이터바인딩 경고**(§6.7) + 시뮬레이터 로그 |
| `state.txt` | 테스트 | VM 스냅샷(현행 `DumpState()` 그대로: 연결/상태/위치/버퍼/잡 진행/탭 인덱스) |
| `screen.png` | 테스트 | **`RenderTargetBitmap`(실제 창)** |

위치도 현행대로 `%TEMP%\grblpilot-e2e\<시나리오>\` (또는 `GRBLPILOT_E2E_ARTIFACTS`).

**한계 하나**: `RenderTargetBitmap`은 **창 내용**을 렌더하며 DWM 창 크롬(타이틀바·그림자)은 포함하지 않는다.
크롬까지 봐야 하면 `PrintWindow`/화면 캡처를 쓰되 포커스 계율(§6.4)을 확인한다.

**해석**: `screen.png`는 **비전 모델로 읽는다**(§6.5). 픽셀 계수는 "그려졌나"만 답한다.

---

## 8. 단계별 계획

각 단계는 **독립 커밋**이며, 완료 기준은 공통으로 ① `dotnet build GrblPilot.slnx` **오류 0 / 경고 0** ② 해당 표면의 하네스 시나리오 통과 ③ 바인딩 경고 0 ④ `Core.Tests`·`GrblSimulator.Tests` 회귀 0 ⑤ 500줄·한 클래스 한 파일 규칙 위반 0.

| Phase | 작업 | 완료 기준 |
|-------|------|-----------|
| **0. TFM·골격·하네스** ✅ 완료(2026-10-05) | 전 프로젝트 `net10.0` 승격, `GrblPilot.Wpf.App` 생성 + `App.xaml` + Host + `AddGrblPilotWpfApp()` + 빈 `MainWindow`(탭 7개), **`GrblPilot.UITests` 부트스트랩 = `UiPlatform`/`UiSession`/`Ui`/`Pump`/`Capture`** | ✅ 탭 7개를 ID로 선택해 VM에 반영되고 모든 헤더가 화면에 있음(포커스·전경 창 불변). `AppThemes`는 컨버터·문자열 사전이 생기는 Phase 1로 미뤘다 |
| **1. 공용 인프라** | 서비스 9종 이식, 변환기 + `Converters.xaml`, `Locale/*.xaml`(221키×2) + `LocalizationService`, 테마(`ThemeMode`) | 언어 전환·테마 전환·다이얼로그 열기가 하네스로 통과 |
| **2. 소형 패널** | About, ErrorsAndAlarms, Connection, Language, StepperCalibration, Goto, Probing, Outline, WorkParameters | 각 뷰가 렌더되고 버튼이 산다(표면 조작) |
| **3. 코어 표면** | DROControl, SignalsControl, MachinePosition, FeedOverride, Spindle/Coolant, THC, Jog(+`JogButton`/`JogPanelInput`), MDI(+`MdiInput`), Console, StatusBar, `GrblTabView` | 조그·MDI·콘솔 실기 경로 통과(시뮬레이터가 받은 라인으로 확인) |
| **4. 작업 표면** | Job, GCodeList(+드래그&드롭·따라가기), Offsets, Settings, Tools, Macros, Wizards, Converters | 잡 실행(스트리밍·일시정지·공구교환) 시나리오 통과 |
| **5. 뷰어** | `ToolpathCanvas` + `ToolpathRenderer` + `ViewportDecorRenderer` + `NumericField` + `WindowFitting`(P/Invoke) + 하네스 | 픽셀 단언(스트라이드/하이라이트) + **비전 해석** + FPS 실측 + 5만줄 주입 |
| **6. 표면·문서·정리** ✅ 완료(2026-10-05) | `AutomationId` 전면 부여 + "모든 상호작용 요소에 ID" 테스트 + 전수 조작 시나리오 + 번들 + `AGENTS.md`/`architecture-redesign.md`/`project-status.md` 갱신 + **`GrblPilot.Avalonia.App` 삭제** | ✅ 표면 전수 조작 통과(`surface-tabs`·`surface-ids`·`surface-wired`, 음성 대조로 감사 자체를 검증), 코드·csproj에 Avalonia 0건(Avalonia 패키지 0건 · 빌드 경고 0건), **모든 시나리오가 바인딩 경고 0을 단언** — 그 단언이 즉시 실제 결함(프로그램 목록 우클릭 메뉴가 팝업 트리에서 `ElementName`을 해석하지 못해 죽어 있었다)을 잡아 고쳤다 |

**이행 완료.** Phase 0~6을 모두 마쳤고 Avalonia 코드는 삭제됐다. 남은 것은 결함 D1(테마 누수, §10.1)과
일부 미이식 계약(공구교환 M6 시나리오 — 시뮬레이터 모델링 후, 뷰어 마커 애니메이션·작업 영역 렌더)이다.

이행 기간에는 **두 헤드가 공존하되 Avalonia 헤드에 신규 기능을 넣지 않는다**(ADR-W8). 되돌릴 수 있는 상태를 Phase 6까지 유지하는 것이 목적이다.

---

## 9. 결정 기록 (ADR)

| ID | 결정 | 이유 | 대가·폴백 |
|----|------|------|-----------|
| **W1** | `net10.0-windows` + `UseWPF` | 설치된 SDK가 `10.0.302` 하나이고 .NET 10은 LTS(2025-11)다. WindowsDesktop `10.0.12` 설치됨 | WPF는 Windows 전용. 폴백 없음(전환의 정의) |
| **W2** | **WPF 단일 헤드로 전면 교체**(사용자 결정) | Avalonia 단일 헤드(2026-10-02)를 번복한다 | 크로스플랫폼 실행 포기. `architecture-redesign.md`·`readme.md`의 "크로스플랫폼" 서술 제거 |
| **W3** | **in-process UI 하네스**(사용자 결정, FlaUI는 채택하지 않음) | 창은 실제로 띄우되 **비활성**으로 띄우고, 조작은 `AutomationId` + `AutomationPeer` 패턴으로 한다. FlaUI는 프로세스 경계·오프스크린 의존 때문에 렌더링/레이아웃 검증에 부적합 | WPF 전용이다(크로스플랫폼 UI 테스트 불가 — W2와 같은 대가). 창이 화면에 잠시 보인다 |
| **W4** | 뷰어는 **WPF 네이티브 `DrawingContext`** 로 그린다 | 투영·스트라이드가 이미 Core에 있고 그리기 API가 거의 1:1이다. 새 그리기 의존성 0 | 성능이 부족하면 `Freeze()`·`DrawingVisual` 캐시 → 그다음에야 대안 검토 |
| **W5** | Fluent 테마 + `ThemeMode`(실험 API)를 **`IThemeService` 한 파일에 격리** | 최신 WPF 기본 외형을 얻는다 | `WPF0001`이라 제거될 수 있다 → 그때 그 파일만 고친다(리소스 사전 직접 교체로 폴백) |
| **W6** | `AutomationId`를 **UI 계약**으로 삼는다 | 하네스 조회가 로컬라이즈 텍스트에 의존하면 언어 전환에서 깨진다 | XAML에 문자열 1개 추가 비용(35 파일) |
| **W7** | `GrblPilot.UI`는 **계속 UI 프레임워크 무의존** | 이 전환이 View 계층에서 끝난 이유다. 반대로도 작동한다 | 없음(규칙 강화) |
| **W8** | 이행 기간 두 헤드 공존, **신규 기능 동결**, Phase 6에서 Avalonia 삭제 | 언제든 되돌릴 수 있는 상태 유지 | 이행 기간 중 UI 변경은 두 번(또는 새 헤드에만) |
| **W9** | **UI 외형 판정은 비전 모델로 한다** — 픽셀 계수는 "그려졌나"까지만 | 레이아웃 깨짐·부자연스러움은 픽셀 통계로 판정할 수 없다(사용자 지침) | 스크린샷을 읽는 비전 모델 호출 비용. `AGENTS.md`에 규칙으로 명문화 |
| **W10** | 홀드형 입력(조그)은 **컨트롤 공개 API/UIA 패턴**으로 구동한다 | 마우스 합성이 `IsPressed`를 만들지 못하고 창을 활성화시킨다(§6.3-3, 실측) | 조그 전용 패턴/메서드를 컨트롤이 노출해야 한다(작은 추가 비용) |

---

## 10. 열어 둔 질문 (사용자 결정 필요)

| # | 질문 | 선택지 | 권장 |
|---|------|--------|------|
| Q1 | **조그 홀드**를 어떻게 노출할까? | (a) `JogButton`에 공개 `StartJog()/StopJog()` (b) 조그 전용 UIA 패턴(`IJogProvider`)을 `OnCreateAutomationPeer`로 노출 (c) 둘 다 | **(c)** — (a)는 하네스가 ID로 직접 부르고, (b)는 실기 UIA 클라이언트에게도 의미가 있다 |
| Q2 | `Wpf.Tests`·`UITests`를 계속 둘로 나눌까? | (a) 둘로 유지(빠른 뷰 테스트 / 직렬 실기 경로) (b) 하나로 합침 | **(a)** — 오늘의 IntegrationTests/E2ETests 분리가 유효했다 |
| Q3 | 이행을 별도 브랜치로 할지 | (a) trunk에서 단계별 커밋 (b) `wpf-migration` 브랜치 후 합류 | **(b)** — 두 헤드 공존 기간이 길어 메인 이력이 흔들리지 않게 |
| Q4 | 레거시 WPF 자산 재사용 여부 — `CNC Controls`, `CNC GCodeViewer`(HelixToolkit.Wpf 3D), `CNC Controls Probing` | (a) 재사용하지 않는다 (b) 3D 뷰어만 HelixToolkit.Wpf로 교체 (c) 전반 재사용 검토 | **(a)** — 이식 비용이 이미 낮고, 레거시는 `DoEvents`·정적 싱글톤 규칙 위반이라 규율을 깬다 |
| Q5 | 폰트 정책(Avalonia는 `Inter` 동봉) | (a) 시스템 폰트(`Segoe UI`) (b) `Inter`를 리소스로 동봉 | **(a)** — 배포 단순, 다이얼로그·DataGrid 외형 일관 |
| Q6 | 툴바 아이콘(현재 이모지 `📂🔄📷⚙🔌🔒`) | (a) **Segoe Fluent Icons** 글리프로 교체 (b) 이모지 유지(흑백으로 보임) (c) `Path` 지오메트리 아이콘 | **(a)** — WPF는 컬러 이모지를 렌더하지 않는다 |
| Q7 | 지역화 저장 형식 | (a) `Strings.<culture>.xaml` 리소스 사전 유지 (b) `.resx` + `x:Static`(빌드 타임 검사) | **(a)** — 230건 `DynamicResource`가 그대로 살고 즉시 전환이 유지된다 |
| Q8 | 배포 형식 | `RuntimeIdentifier`/`PublishSingleFile`/코드 서명 여부 | 착수 시 결정 (Phase 6) |
| Q9 | 스크린샷을 언제 뜨나 | (a) 실패 시 자동(현행 번들) + 디버깅 시 수동 (b) 매 시나리오 자동 | **(a)** — 매번 뜨면 느리고 디스크만 쓴다 |

---

## 10.1 미해결 결함 (이식 중 실측)

| # | 결함 | 근거(실측) | 상태 |
|---|------|-----------|------|
| D1 | **라디오 그룹이 설정을 거꾸로 덮어씀** — 앱 설정 탭을 열기만 해도 렌더된 테마가 Light가 되는데 `AppConfigViewModel.IsDarkTheme`은 True다(설정과 화면이 어긋난다). 조그 모드 라디오도 같은 모양 | 실측 스택: `RadioButton.UpdateRadioButtonGroup() → SetCurrentValue(IsChecked=false) → BindingExpression.UpdateSource → set_IsDarkTheme(false) → Apply(Light)`. 즉 그룹의 "다른 라디오 해제"가 **TwoWay 바인딩을 타고 뷰모델로 되썼다**(`WpfThemeService.Apply`에 임시 추적을 넣어 확인) | ✅ **해결(2026-10-05)** — 라디오를 표시 전용(`Mode=OneWay`) + 클릭 커맨드로 바꿨다. 회귀 고정: `boot-theme` 가드 활성(수정 전 실패→수정 후 통과), 감사 `surface-radios`(모든 라디오의 OneWay + Command 전수, TwoWay 변이에서 정확히 지목), 행동 시나리오 `appconfig-radios-do-not-apply` |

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
- `Wpf.Tests`: 바인딩 경고 0 + 뷰 배선 + 픽셀 단언
- `UITests`: 시뮬레이터 + 실제 TCP + **실제 창**(비활성)으로 30개 상당 시나리오 통과
- 표면 전수 조작(탭 7 + 서브 탭 2 + 보이는 버튼) 통과
- 500줄·한 클래스 한 파일 규칙 위반 0
- 문서에 Avalonia 헤드·크로스플랫폼 서술 **0건**

### 11.3 단계별 게이트

Phase 0~6 각각: 빌드 0/0 → 해당 표면 시나리오 → 바인딩 경고 0 → 커밋(변경 파일 명시적 `git add`).

### 11.4 이 문서의 실측 검증 방법

- API·패키지: 리포지토리 **밖**(`%TEMP%`)에 `net10.0-windows` + `UseWPF` 프로브 프로젝트를 만들어 컴파일 → 0 오류/0 경고. `Xunit.StaFact 1.2.69` 복원 확인.
- 실패 케이스도 확인: `EndFigure` 없음(CS1061), `Typeface.Default` 없음(CS0117), `Color.FromUInt32` 없음(CS0117), `ThemeMode` = **error WPF0001**, `UseWindowsForms` 동시 사용 시 `Application/Point/Color/Brushes/Pen/SystemFonts/FlowDirection` 모호(CS0104 다수), 같은 어셈블리 `clr-namespace`에 `;assembly=`를 붙이면 MC3074.
- **UI 하네스**: STA 콘솔 프로브로 §6.2의 12개 항목을 실행해 통과시켰다. 부정 결과(중요): 띄우지 않은 `Window` = **0px**, `MouseLeftButtonDownEvent` 합성 = `IsPressed=false` + **창 활성화됨**.
- 하네스의 포커스 비침범은 **`GetForegroundWindow()` 전후 비교 + `window.IsActive` + `GetFocus()`** 로 측정했다(주장이 아니라 측정).
- 방언 사용량: `GrblPilot.Avalonia.App`의 `.cs/.axaml`을 심볼별로 계수(§4.1 표).

---

## 12. 참고 자료

1. What's new in WPF for .NET 10 — <https://learn.microsoft.com/dotnet/desktop/wpf/whats-new/net100>
2. Breaking change: incorrect `DynamicResource` usage causes a crash (.NET 10) — <https://learn.microsoft.com/dotnet/core/compatibility/wpf/10.0/dynamicresource-crash>
3. 커스텀 스타일이 Fluent 테마를 덮는 문제 — <https://dev.to/s-iguchi09/controls-with-custom-styles-fall-back-to-the-old-look-under-the-wpf-fluent-theme-46ah>
4. `Application.ThemeMode` / `ThemeMode`(실험) — <https://learn.microsoft.com/dotnet/api/system.windows.application.thememode>
5. `Xunit.StaFact`(xunit v2 → 1.x 계열) — <https://github.com/AArnott/Xunit.StaFact>
6. `UIElementAutomationPeer.CreatePeerForElement`(in-process 피어 구동) — <https://learn.microsoft.com/dotnet/api/system.windows.automation.peers.uielementautomationpeer.createpeerforelement>
7. `AutomationProperties.AutomationId` — <https://learn.microsoft.com/dotnet/api/system.windows.automation.automationproperties.automationid>
8. 비차단 창 렌더링: 표시된 적 없는 `Window`는 검게 나온다 — <https://stackoverflow.com/questions/79529321/is-there-a-way-to-capture-a-bitmap-view-of-a-wpf-window-which-is-never-shown>
9. `FormattedText` + `PixelsPerDip`(6-인자 생성자 obsolete) — <https://learn.microsoft.com/dotnet/api/system.windows.media.formattedtext.-ctor>
10. FlaUI(검토 후 채택하지 않음 — 프로세스 경계 + 오프스크린 의존) — <https://www.nuget.org/packages/FlaUI.UIA3>
11. 내부 문서: `docs/architecture-redesign.md`(UI 헤드 갱신 덧붙임), `docs/avalonia-app-review.md`(이번에 번복하는 결정의 근거), `docs/project-status.md`(§3.7·§3.9 뷰어·링크 성능 계약), `docs/gcode-viewer-design.md`(뷰어 설계), `docs/wpf-migration-file-map.md`(파일별 작업 목록)

---

*문서 버전: 1.1 — 2026-10-05*
*기준 리비전: `598285b` / 대상: GrblPilot v4.0 (WPF 단일 헤드)*
