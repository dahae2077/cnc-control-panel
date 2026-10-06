#| R36 | **라디오 그룹은 표시 전용 + 클릭 커맨드** — `RadioButton.IsChecked`를 **TwoWay**로 두면 WPF의 그룹 하우스키핑("다른 라디오 해제")이 바인딩을 타고 뷰모델로 되쓰여 설정을 스스로 되돌린다(실측 결함 D1: 설정 탭을 여는 것만으로 테마가 Light가 됐다). `Mode=OneWay` + `Command`(설정을 소유한 커맨드)로 둔다. 감사 `surface-radios`가 전수 검사한다 — 라디오에는 `Invoke`도 `Toggle`도 없고 `SelectionItem`만 있다(하네스 `Ui.Invoke`가 선택+커맨드로 흉내 낸다) | AppConfigView·하네스 | GrblPilot WPF 이식 — 파일 매핑과 작업 체크리스트

> `docs/wpf-migration-design.md`(설계)의 **부속 문서**다. 이식 대상 파일을 하나씩 나열하고,
> 각 파일의 처리(기계적 변환 / 개별 판단 / 삭제)를 정한다.
> 기준 리비전 `598285b`(2026-10-05). 규모는 실제 파일 줄 수 집계다.

**표기**

| 표기 | 뜻 |
|------|-----|
| **기계적** | §1 규칙만 적용하면 되는 변환(사람의 판단 없음) |
| **개별** | API·구조를 다시 설계해야 하는 파일 |
| **삭제** | WPF 헤드에 대응 없음 |

---

## 1. 기계적 변환 규칙

한 번 정해 두면 나머지 파일에 그대로 적용된다.

| # | 규칙 | 예 |
|---|------|-----|
| R1 | `.axaml` → `.xaml`, `xmlns` 기본 네임스페이스를 WPF URI로 | 35 파일 |
| R2 | `xmlns:x="using:NS"` → `clr-namespace:NS;assembly=GrblPilot.UI` (**같은 어셈블리는 `;assembly` 금지** — 붙이면 MC3074) | 30 파일 |
| R3 | `x:DataType` 삭제(대응 없음) | 32건 |
| R4 | `Spacing="n"` 제거 → 자식에 `Margin`(또는 컨테이너 `Style`) | 74건 |
| R5 | `IsVisible="{Binding X}"` → `Visibility="{Binding X, Converter={StaticResource BoolToVisibility}}"` | 25건 |
| R6 | `ToolTip.Tip` → `ToolTip` (또는 `ToolTipService.Tip`) | 36건 |
| R7 | `Style Selector="…"` → `Style TargetType=…`(+`x:Key`) + **`BasedOn="{StaticResource {x:Type T}}"`** | 7건 |
| R8 | 네임스페이스 `GrblPilot.Avalonia.App` → `GrblPilot.Wpf.App`(파일 경로·클래스명 유지) | 전 파일 |
| R9 | `Avalonia.Data.Converters.IValueConverter` → `System.Windows.Data.IValueConverter`(시그니처 동일) | 2 파일 |
| R10 | 코드비하인드는 `InitializeComponent()`만 유지(규칙 불변) | 23 파일 |
| R11 | 상호작용 요소에 `AutomationProperties.AutomationId` 추가 | §5 |
| R12 | `{Binding !X}`(경로 부정) → `{Binding X, Converter={StaticResource InvertBoolConverter}}` — WPF 경로에는 `!`가 없다 | 3건 |
| R13 | Avalonia **테마 브러시 키**(`SystemControlBackgroundChromeMediumBrush` 등) → WPF에 없음 → `{DynamicResource {x:Static SystemColors.*Key}}` 또는 제거 | 발견 시 |
| R14 | `NumericUpDown`(Avalonia 내장) → WPF에 없음 → 공유 `NumericField`(Phase 5). 무바인딩 자리표시자 뷰는 `TextBox`로 임시 대체하고 주석에 남긴다 | 4건 |
| R15 | `x:String`(문자열 사전) → WPF에 없음 → `sys:String` + `xmlns:sys="clr-namespace:System;assembly=mscorlib"` | Locale 2 파일 |
| R16 | XAML 본문을 **BOM 문자로 시작하지 않는다** — 도구가 BOM을 덧붙이면 이중 BOM이 되어 MC3000(루트 수준 데이터 잘못됨)이 난다 | — |
| R17 | `Button`/`ToggleButton`의 `CornerRadius`(Avalonia 속성) → WPF에 없음 → 제거(Fluent 테마가 모서리를 그린다). `Border.CornerRadius`는 그대로 | 다수 |
| R18 | `Separator`(Avalonia) → WPF에서는 가로줄로 그려진다 → 상태 표시줄 구분선은 `<Border Width="1" Background="…" Margin="4,2"/>` | 상태바 |
| R19 | 컨버터 체인 금지 — WPF 바인딩은 컨버터를 하나만 받는다 → 부정+가시성은 `InverseBoolToVisibility` 전용 컨버터(규칙 R12의 확장) | 상태바 1건 |
| R20 | 커스텀 `Style`에는 **`BasedOn="{StaticResource {x:Type T}}"` 필수** — 없으면 Fluent 스타일을 대체해 조용히 Aero2로 퇴화한다(설계 §4.6-2). `<Style Selector=…>` 이식 시 반드시 확인 | 7건+ |
| R21 | `TextBox.Watermark`·`FocusAdorner`(Avalonia) → WPF에 없음 → Watermark는 `IsHitTestVisible=False` 오버레이 TextBlock + `EmptyStringToVisibility`, FocusAdorner는 `FocusVisualStyle="{x:Null}"` | MDI·Jog |
| R22 | **`TextBox.Text`의 `UpdateSourceTrigger`** — WPF 기본은 `LostFocus`, Avalonia는 `PropertyChanged`. 타이핑 중 VM이 값을 읽는 바인딩(예: MDI 텍스트, 조그 스텝·피드)에는 **명시적으로 `PropertyChanged`** 를 붙인다. 조그 버튼은 포커스를 가져가지 않으므로(`Focusable=false`) 붙이지 않으면 입력값이 영원히 반영되지 않는다 | 7건 |
| R23 | `{Binding !X}`의 상태 표현(Avalonia `Classes.focused`) → WPF는 `DataTrigger`(`AncestorType` 바인딩)로 바꾼다. `Style`은 `x:Key`를 붙여 `Resources`에 두고 `StaticResource`로 참조한다(`Styles`에 둔 키는 조회 범위 밖) | JogView |
| R24 | **읽기 전용 속성을 TwoWay 기본 속성에 바인딩하면 예외**다 — WPF는 `ToggleButton/CheckBox.IsChecked`, `RangeBase.Value`(Slider·ProgressBar), `Selector.SelectedIndex/Item/Value`, `TextBox.Text`가 기본 TwoWay이고, 소스가 읽기 전용이면 `InvalidOperationException`("TwoWay … 읽기 전용 속성")으로 UI 스레드가 죽는다(Avalonia는 조용히 무시). **표시 전용 바인딩은 `Mode=OneWay` 명시** — 실측: 퀵 탭 토글 4개와 `ProgressBar.Value`가 이 이유로 탭 로딩 시 치명 예외를 냈다 | 5건 |
| R25 | `ToggleButton`은 UIA에 **Invoke 패턴이 없다**(`IToggleProvider`만) → 하네스의 "클릭"은 Toggle + `ButtonBase.Command` 실행으로 구현한다(실제 `OnClick`과 같게). `ListBox`가 만드는 `ScrollViewer`처럼 컨트롤이 스스로 만든 자식은 id가 없으므로 `Ui.DescendantsOf<T>`로 찾는다 | 하네스 |
| R26 | **뷰어 그리기 API**: `StreamGeometryContext.EndFigure` 없음 → `BeginFigure(p, isFilled, isClosed)`, `LineTo(p, isStroked, isSmoothJoin)`. `Color.FromUInt32` 없음 → `FromArgb` 어댑터(`ArgbColor`). `Typeface.Default` 없음 → `SystemFonts.MessageFontFamily` 기반(단 `SystemFonts.MessageFontStretch`도 **없다** → `FontStretches.Normal`). `FormattedText`는 `pixelsPerDip` **필수** → 캔버스가 `VisualTreeHelper.GetDpi(this).PixelsPerDip`를 넘긴다. `DrawingContext.FillRectangle` 없음 → `DrawRectangle`. 브러시·펜·지오메트리는 **`Freeze()`**(WPF는 아니면 매 프레임 비용을 다시 낸다) | Rendering·Controls |
| R27 | 커스텀 그리기 요소는 `Control`이 아니라 **`FrameworkElement` + `OnRender`**로 만든다(템플릿 불필요). 입력은 `OnPointer*` → `OnMouseDown/Move/Up/Wheel`, `Capture`/`ReleaseMouseCapture`, `TopLevel`→`Window.GetWindow`. **배경 사각형을 채워야** 빈 영역도 히트테스트가 되어 제스처가 먹는다 | ToolpathCanvas |
| R28 | **메뉴는 UIA에서 두 종류다**: 하위 메뉴를 가진 `MenuItem`은 `Invoke` 패턴이 **없고** `ExpandCollapse`만 있으며, 누르는 것 = 토글이다. 하위 항목은 **그 메뉴가 열려 있어야 존재**하므로 시나리오는 열고→확인하고→닫는다. 열린 팝업은 창의 비주얼 트리가 아니라 **자기 `HwndSource`**에 있으니 `Find`는 `PresentationSource.CurrentSources`의 루트도 뒤진다. 그리고 팝업 안의 `IsOffscreen`은 **믿지 않는다**(비활성 창 하네스에서 정상 배치된 항목도 true — 실측 W=101, H=33) | 하네스·셸 |
| R29 | **하네스는 출시 테마로 렌더해야 한다** — 하네스도 자체 `Application`을 만들므로 `ThemeMode`를 `App.xaml`과 맞추고(불일치 시 캡처가 다른 앱을 보여준다: 시스템 테마에서 선택 탭이 흰색으로 나왔다) 가드 테스트로 고정한다. 창은 포커스를 뺏지 않고 **실제로 띄운다**(이미지만 렌더하지 않는다) | 하네스 |
| R30 | **`RenderTargetBitmap` 캡처**: 비트맵 크기는 **콘텐츠** 크기로, 렌더는 **창**을 한다(`Window.ActualHeight`는 프레임 포함 → 하단에 투명 띠, 콘텐츠만 렌더하면 루트 패널에 배경이 없어 상단 메뉴 띠가 사라진다 — 둘 다 실측). 창에 `Background`를 반드시 준다(없으면 메뉴 띠가 비어 데스크톱이 비친다) | 하네스·셸 |
| R31 | **`NumericField`의 텍스트는 타이핑 중에 재포맷하지 않는다**(실측으로 고침): 값만 클램프되고 상자는 입력한 그대로 두며, `Commit`(포커스 이탈·Enter) 때 값에서 다시 쓴다. 타이핑 중 재포맷하면 소수 자리 필드에서 "1"이 "1.0"이 되어 다음 키가 뒤로 들어간다. 커밋에서 클램프·반올림이 **눈에 보인다** | Controls·ProbingView |
| R32 | 커스텀 컨트롤은 `Control` + `DefaultStyleKeyProperty.OverrideMetadata` + **템플릿을 `AppThemes`가 병합하는 별도 사전**에 둔다(뷰마다 복제하지 않는다). VM → DP 반영은 `SetCurrentValue`(기존 바인딩을 지우지 않는다), DP → VM 반영은 콜백. 두 방향은 "값이 실제로 바뀔 때만 알린다"로 수렴한다 | Controls |
| R33 | **한 컨트롤의 게이트는 하나** — `Button`에 `Command`와 `IsEnabled` 바인딩을 **함께** 두지 않는다. 둘 다 있으면 커맨드의 `CanExecute` 캐시와 바인딩이 다투어 버튼이 stale-disabled로 남는다(실측: 컨트롤러 리셋 후 사이클 시작 버튼이 비활성인데 `CanCycleStart=True`, `CanExecute=True`였다. 바인딩을 빼면 즉시 정상, 통보를 UI 스레드로 올려도 안 고쳐졌다). 커맨드가 게이트를 갖는다: `[RelayCommand(CanExecute = nameof(Gate), …)]` + `[NotifyCanExecuteChangedFor(nameof(XxxCommand))]` | 셸·기능 뷰 |
| R34 | **러너·감시 통보는 UI 스레드로 마샬링**한다(`IUiDispatcher.Post`) — 잡 러너는 스트리밍 스레드에서 상태/라인을 알린다. 마샬링을 빠뜨리면 교차 스레드 쓰기로 죽거나(하네스가 잡아낸다) 커맨드 통보가 조용히 무효가 된다(실측: `JobViewModel`의 세 핸들러를 `Post`로 감싸기 전에는 리셋 후 사이클 시작이 죽어 있었다) | JobViewModel |
| R35 | **시나리오 클래스는 `[Collection(UiCollection.Name)]`으로 직렬화**한다(정의에 `DisableParallelization = true`). 프로세스 전역 `Application`·창·테마를 공유하므로 병렬로 돌면 서로의 상태를 덮는다(실측: 직렬화 전에는 두 세션이 겹쳐 실행됐다). 세션 시작에서 **문화권과 테마를 모두 출시값으로 되돌린다** | 하네스 |
| R37 | **포커스 계약은 창이 나타나는 순간에만 단언**한다 — 창은 렌더러 때문에 실제로 화면에 뜨므로, 시나리오가 도는 동안 운영자가 그 창을 클릭하면 활성화된다. 그걸 실패로 만들면 flaky다(실측: 7회 중 1회 `jog-continuous-hold`가 "window became active"로 실패). 하네스가 통제하는 것은 `ShowActivated=false`로 **뜨는 순간**이므로 거기서 `IsActive == false`를 단언하고, 이후의 활성/전경 변화는 로그로만 남긴다 | 하네스 |
| R38 | **`OnRender`로 그리는 요소는 스스로 자른다**(`ClipToBounds = true`) — WPF는 요소의 그리기를 레이아웃 경계로 클립하지 않는다. Avalonia에서 넘어오면서 조용히 달라지는 부분이다(실측: 코드 없는 `FrameworkElement`가 자기 밖에 그린 사각형 중 51,600 px가 밖으로 나갔고, `ClipToBounds = true`로 0이 됐다). 뷰어 캔버스는 카메라가 보는 곳을 그대로 그리므로 경로가 패널보다 커지면(확대, 기계가 프로그램에서 멀리 있음) 툴바·옆 패널 위로 올라간다. **바깥 컨테이너에만 클립을 걸면 안 된다** — 뷰어 툴바는 캔버스와 같은 컨테이너의 형제이고 캔버스가 나중에 그려지므로 툴바가 여전히 덮인다(실측: 툴바 띠의 빨간 픽셀 28개 → 캔버스 클립 후 0) | Controls·Viewer |

> **관찰**: 코드비하인드 다수가 "50줄"인 것은 BSD 라이선스 헤더 39줄 때문이고 실제 코드는 10줄 내외다(`ConnectionView.axaml.cs` 확인). 이식 비용은 헤더가 아니라 XAML 쪽에 있다.

---

## 2. `GrblPilot.Avalonia.App` → `GrblPilot.Wpf.App`

### 2.1 부트스트랩·셸·리소스 (개별)

| 현재 | 줄 | 처리 |
|------|-----|------|
| `Program.cs` | 58 | **삭제** — `App.xaml`(ApplicationDefinition)이 `Main`을 생성 |
| `App.axaml(.cs)` | 16 / 223 | **개별**: `Application.OnStartup` + Generic Host + 예외 처리 + 종료. `MainWindow` 획득·`DataContext` 배선은 유지. `AppThemes.Install` 호출 위치만 `App.xaml` 병합으로 |
| `AppThemes.cs` | 72 | **개별**: `FluentTheme`/DataGrid 테마 include → `App.xaml` `MergedDictionaries` + `Application.ThemeMode`. 컨버터 사전은 `Converters.xaml` 재사용 |
| `Extensions/ServiceCollectionExtensions.cs` | 107 | **개별(이름만)**: `AddGrblPilotWpfApp()` / `AddGrblPilotWpfHost()`. 등록 목록 자체는 그대로 + 테스트 모드 서비스 추가 |
| `Shell/MainWindow.axaml(.cs)` | 130 / 50 | 개별 XAML: `Spacing`·`ToolTip.Tip`·이모지 아이콘(§10 Q6)·`WindowFitting` 부착 속성 |
| `Shell/GrblTabView.axaml(.cs)` | 248 / 53 | 기계적(R1~R7) |
| `Shell/StatusBarView.axaml(.cs)` | 71 / 52 | 기계적 |
| `Shell/ProbingView.axaml(.cs)` | 44 / 6 | 기계적 |
| `Converters/ValueConverters.cs` | 73 | **개별(R9)**: 네임스페이스만 |
| `Converters/GrblStateToLedConverter.cs` | 87 | **개별(R9)** |
| `Converters/Converters.axaml` | 12 | 기계적(키 이름 유지 — `BoolToVisibility` 추가) |
| `Features/AppConfig/AppConfigView.axaml(.cs)` | 70 / 6 | 기계적 |
| `Features/AppConfig/LanguageView.axaml(.cs)` | 16 / 11 | 기계적 |
| `Features/Connection/ConnectionView.axaml(.cs)` | 48 / 50 | 기계적 |
| `Features/Console/ConsoleView.axaml(.cs)` | 36 / **152** | **개별**: 자동 스크롤(`ScrollViewer.ScrollToEnd`) |
| `Features/Goto/GotoView.axaml(.cs)` | 35 / 50 | 기계적 |
| `Features/Job/GCodeListView.axaml(.cs)` | 74 / **212** | **개별**: 실행 라인 따라가기 + `DragDrop` 이벤트 |
| `Features/Jog/JogView.axaml(.cs)` | 105 / 50 | 기계적 |
| `Features/Macros/MacroExecuteView.axaml(.cs)` | 55 / 50 | 기계적 |
| `Features/MachineStatus/` (7 뷰) | 117·115·113·110·61·46·42 / 6·6·6·6·6·52 | 기계적(`THCMonitorView`·`SignalsControl`·`MachinePositionView`·`DROControl`·`CoolantPanelView`·`SpindlePanelView`·`FeedOverrideView`) |
| `Features/Mdi/MDIView.axaml(.cs)` | 53 / 50 | 기계적 |
| `Features/Offsets/OffsetView.axaml(.cs)` | 61 / 6 | 기계적 |
| `Features/Outline/OutlineView.axaml(.cs)` | 76 / 50 | 기계적 |
| `Features/Settings/SettingsView.axaml(.cs)` | 68 / 50 | 기계적(`DataGrid`) |
| `Features/Tools/ToolView.axaml(.cs)` | 34 / 6 | 기계적 |
| `Features/ToolWindows/` (5 뷰) | 71·55·53·32·26 / 50·50·50·11·11 | 기계적(StepperCalibration·PIDLog·Trinamic·About·ErrorsAndAlarms) |
| `Features/Viewer/ToolpathView.axaml(.cs)` | 60 / 31 | **개별**: `TopLevel` → `Window.GetWindow` |
| `Features/WorkParameters/WorkParametersView.axaml(.cs)` | 103 / 49 | 기계적 |
| `Locale/Strings.ko-KR.axaml`, `Strings.en-US.axaml` | 231 / 231 | **개별(1회)**: `ResourceDictionary` + `pack://` URI, 221키 × 2 유지 |

### 2.2 앱 계층 서비스 (개별)

| 현재 | 줄 | 처리 |
|------|-----|------|
| `Services/AvaloniaUiDispatcher.cs` | 23 | **`WpfUiDispatcher.cs`** — `Dispatcher.BeginInvoke` |
| `Services/ThemeService.cs` | 25 | **`WpfThemeService.cs`** — `Application.ThemeMode`(실험 API 격리) |
| `Services/WindowService.cs` | 133 | VM→View `switch` 유지, `Owner`+`ShowDialog()` |
| `Services/MessageBoxService.cs` | 179 | `Window` API 교체(모달 소유자·버튼 배치 동일) |
| `Services/UrlService.cs` | 40 | 거의 그대로 |
| `Services/LocalizationService.cs` | 127 | `ResourceDictionary` 병합·`TryFindResource`(WPF 동명) |
| `Services/AppConfigService.cs` | 212 | 거의 그대로(파일 IO) |
| `Services/MacroEditorService.cs` | 58 | 거의 그대로 |
| `Services/StatusPollingService.cs` | 112 | **그대로**(`IUiDispatcher`만 사용) |
| `Services/MachineModelService.cs` | 67 | **그대로** |
| `Services/DebugAutoConnect.cs` | 150 | `DispatcherTimer` + HostedService — 거의 그대로 |
| (신규) `Services/TestMode/…` | — | **신규**: CLI 인자 파싱(§6.2), 파일 로거, 상태 스냅샷 덤프, 바인딩 감사 |

### 2.3 컨트롤·렌더러 (개별)

| 현재 | 줄 | 처리 |
|------|-----|------|
| `Controls/ToolpathCanvas.cs` | 324 | `Control`→`FrameworkElement`, `OnRender`, `OnMouse*`, `DragOver`/`Drop`, `DispatcherTimer` |
| `Controls/JogButton.cs` | 131 | 포인터 → `MouseLeftButtonDown/Up` + `CaptureMouse()` |
| `Controls/JogPanelInput.cs` | 200 | 포인터·키 + `Window.GetWindow(this)` |
| `Controls/MdiInput.cs` | 165 | 키 입력 + `Window.GetWindow(this)` |
| `Controls/WindowFitting.cs` | 100 | `DependencyProperty.RegisterAttached` + **P/Invoke**(`MonitorFromWindow`/`GetMonitorInfo`/`GetDpiForWindow`) — WinForms 금지 |
| (신규) `Controls/NumericField.cs` | — | **신규**: `NumericUpDown` 대체(로직은 `GrblPilot.UI`의 `NumericFieldViewModel`) |
| `Rendering/ToolpathRenderer.cs` | 89 | `EndFigure`→`BeginFigure(…, isClosed)`, `LineTo(…, isStroked, isSmoothJoin)`, `Color.FromUInt32`→`FromArgb`, `Freeze()` 추가 |
| `Rendering/ViewportDecorRenderer.cs` | 351 | 위 + `FillRectangle`→`DrawRectangle`, `Typeface.Default`→`SystemFonts` 기반, `FormattedText(pixelsPerDip:)` |

---

## 3. 뷰어 하네스

| 현재 | 줄 | 처리 |
|------|-----|------|
| `GrblPilot.ViewerHarness/HarnessApp.axaml(.cs)`, `MainWindow.axaml(.cs)`, `Program.cs`, `ViewerHarness.csproj` | 598 | **이식** → `GrblPilot.Wpf.ViewerHarness`(net10.0-windows). G코드 주입(1천/1만/5만줄)·실행 라인 통지·FPS 계기판·`링크 침묵`/`긴 이동 15초` 재현 버튼을 그대로 |

---

## 4. 테스트 프로젝트 매핑

### 4.1 `GrblPilot.IntegrationTests` (48 파일 → 3갈래)

**판정 규칙**: 프레임워크 타입(`Window`·`Control`·`Brush`)을 만지면 `Wpf.Tests`, 프로세스 밖에서 봐야 하면 `UITests`, 나머지는 그대로.

| 처리 | 파일 |
|------|------|
| **삭제**(2) | `TestApp.axaml`, `TestAppBuilder.cs` (Avalonia 부트스트랩 대응 없음 — `[WpfFact]`가 STA 스레드를 준다) |
| **유지** → `net10.0` (27) | `Services/AppSettingsTests`, `Services/StatusPollingServiceTests`, `Services/AppConfigServiceTests`, `Shell/ShellFeaturesTests`, `Features/FeatureModuleTests`, `Mocks/MockCommunicationStream`, `Scenarios/ManualToolChangeScenarioTests`, `Scenarios/GrblResponseParsingTests`, `ViewModel/`의 19개(ViewModel 계층은 프레임워크 무의존) |
| **이식** → `GrblPilot.Wpf.Tests` (16) | `UI/CollectingLogSink`(재작성), `UI/BindingWarningTests`(재작성 — 설계 §6.4), `Services/LocalizationServiceTests`, `Services/LocalizationResourceTests`, `UI/ConnectionViewTests`, `UI/AppConfigViewTests`, `UI/StatusLampTests`, `UI/FeaturePanelTests`, `UI/MacroExecuteViewTests`, `UI/GCodeListViewTests`, `UI/GCodeListFollowTests`, `UI/MdiViewTests`, `UI/ConsoleAutoScrollTests`, `UI/ToolpathCanvasTests`, `UI/JogPanelInputTests`, `UI/WindowSizingTests`(순수 `Fitting` 부분) |
| **이식** → `GrblPilot.UITests` (2) | `UI/WindowServiceTests`(실제 창·모달), `UI/StepperCalibrationViewTests`(다이얼로그). `UI/WindowSizingTests`의 화면 작업영역 부분도 여기로 |
| **분해** (1) | `UI/MainWindowE2ETests.cs`(800줄, 40 테스트) — 실제 클릭·탭 전환은 `UITests`, 컨트롤 트리·바인딩 존재 확인은 `Wpf.Tests` |

### 4.2 `GrblPilot.E2ETests` (25 파일 → `GrblPilot.UITests`)

| 처리 | 파일 |
|------|------|
| **지원 계층 재작성** (8) | `E2ESession`(앱 호스트·시뮬레이터·비활성 창), `E2EInput` → `Ui.Invoke/SetValue/SelectTab/Key`(peer 패턴), `VisualQuery` → `Ui.Find/Text/IsVisible`(`AutomationId` 조회), `LogCapture`(**그대로** + `PresentationTraceSources` 추가), `E2EArtifacts`(캡처만 `RenderTargetBitmap`으로), `CaptureLogger`(**그대로**), `E2ETestBase`(`[WpfFact]`), `SimulatorFixture`(**그대로**) |
| **그대로 이식** (10) | `E2ECollection`, `Scenarios/ConnectE2ETests`, `ResetE2ETests`, `MdiE2ETests`, `ProgramListE2ETests`, `ToolChangeE2ETests`, `LinkLossE2ETests`, `LanguageE2ETests`, `ArtifactE2ETests`, `UiSurfaceE2ETests` — 시나리오 본문 유지, 입력 헬퍼 호출만 치환 |
| **`Wpf.Tests`로 이동** (3) | `ToolpathRendererTests`(픽셀), `ViewportDecorRendererTests`(픽셀), `GCodeViewerRenderTests`(픽셀) — 픽셀 계수는 창 단위가 아니라 컨트롤 단위로 돌린다 |
| **분해** (2) | `JogE2ETests`(누름/뗌 배선은 `Wpf.Tests`, 실기 경로는 `UITests` — 설계 §10 Q1), `ViewerE2ETests`(기하·실행 라인 통지는 `Wpf.Tests`, 그려진 결과 확인은 `UITests`) |
| **삭제** (2) | `TestApp.axaml`, Avalonia 전용 프레임 캡처 경로 |

### 4.3 변경 없음

`GrblPilot.Core.Tests`(41 파일 414 통과), `GrblSimulator.Tests`(97 통과) — TFM만 `net10.0`.

---

## 5. `AutomationId` 초안

FlaUI 조회의 유일한 언어 독립 키다(§6.5). **초안** — 실제 ViewModel 명령 이름과 대조해 확정한다.

| 영역 | ID |
|------|----|
| 메뉴 | `shell.menu.file`, `.menu.file.open`, `.menu.file.close`, `.menu.file.console`, `.menu.file.exit`, `.menu.connect.connect`, `.menu.connect.disconnect`, `.menu.connect.settings`, `.menu.tuning.stepperCalibration`, `.menu.settings.controller`, `.menu.settings.app`, `.menu.help.wiki`, `.menu.help.errors`, `.menu.help.about`, `.menu.language.settings` |
| 툴바 | `shell.toolbar.openFile`, `.refresh`, `.camera`, `.settings`, `.connect`, `.disconnect` |
| 메인 탭 | `shell.tab.grbl`, `.lathe`, `.milling`, `.offsets`, `.tools` — 설정 화면은 탭이 아니다: "설정" 메뉴의 모달(`dialog.settings`·`dialog.appConfig`)로 연다. 프로빙도 탭이 아니다: 메인 화면 위젯 컬럼(`grbl.column.widgets`의 `probing.view`) |
| 밀링 마법사 | `milling.view` — 작업(`milling.radio.face`·`.rect`·`.round`, 각 버튼의 벡터 그림 `milling.icon.face`·`.rect`·`.round` — `Features/Milling/MillingIcons.xaml`), 공구·이송(`milling.field.toolDiameter`·`.stepOver`·`.feed`·`.plungeFeed`·`.spindleRpm`·`.safeZ`·`.stepDown`), 치수(`milling.field.width`·`.height`·`.diameter`·`.depth`), 미리보기(`milling.text.preview`·`.summary`·`.error`·`.status`), 적재(`milling.button.load`). **프로그램을 만들 뿐 보내지 않는다** — `IJobRunner.LoadProgram`으로 작업에 넘기고, 실행은 메인 화면의 사이클 시작이다 |
| 선반 마법사 | `lathe.view` — 작업 6종(`lathe.radio.facing`·`.turning`·`.profiling`·`.grooving`·`.boring`·`.threading`, 각 버튼의 벡터 그림 `lathe.icon.*` — `Features/Lathe/LatheIcons.xaml`), 치수(`lathe.field.stockDiameter`·`.startDiameter`·`.endDiameter`·`.targetDiameter`·`.length`·`.depth`·`.grooveWidth`·`.pitch`·`.threadPasses` — **작업이 읽는 것만 보인다**), 소재·공구(`lathe.field.toolWidth`·`.stepDown`·`.feed`·`.plungeFeed`·`.clearance`), 주축(`lathe.radio.fixedSpeed`·`.constantSurface`, `lathe.field.spindleRpm`·`.surfaceSpeed`·`.maxRpm`), 나사 방식(`lathe.radio.threadCanned`·`.threadRepeated`), 미리보기(`lathe.text.preview`·`.summary`·`.error`·`.status`), 적재(`lathe.button.load`). **프로그램을 만들 뿐 보내지 않는다** — 밀링과 같은 계약. 생성기는 지름 모드(`G18 G7`)로 쓰고, 뷰어도 X를 반지름으로 환산해 그린다(`GCodeEmulator.LatheMode`) |
| 우측 컬럼 | `dro.view` → `coolant.view`·`spindle.view`(한 줄) → `override.view` → `jog.view` → `mdi.view`, 그리고 `grbl.column.right`는 `VerticalScrollBarVisibility=Auto` — 컴팩트하게 맞춰 스크롤바가 없다 |
| 위젯 컬럼 | `grbl.column.widgets`: `probing.view` → `thc.view`(플라스마 조건부) → `macro.view` |
| 모달 | `shell.modalOverlay` — 모달 창이 떠 있는 동안 메인 윈도우를 회색으로 덮는다(`IModalState` → `MainViewModel.IsModalOpen`) |
| 서브 탭 | `grbl.subtab.program`, `grbl.subtab.console` |
| 상태 표시줄 | `status.text.grblState`, `status.lamp.grblState`, `status.text.mpos.x/y/z`, `status.text.wpos.x/y/z`, `status.text.rxBuffer`, `status.text.planBuffer`, `status.text.wcs`, `status.text.elapsed`, `status.text.controllerSilence` |
| 조그 | `jog.button.x.plus/minus`, `.y.plus/minus`, `.z.plus/minus`, `jog.button.home.x/y/z`, `jog.box.step`, `jog.button.step.0/1/2`, `jog.button.stop` |
| 잡 | `job.button.openFile`, `.unload`, `.cycleStart`, `.feedHold`, `.stop`, `job.text.progress`, `job.text.currentLine` |
| MDI / 콘솔 | `mdi.box.command`, `mdi.button.send`, `console.list`, `console.box.command`, `console.button.send` |
| 신호·DRO | `dro.text.x/y/z`, `dro.button.zero.x/y/z`, `signals.lamp.limitX/Y/Z`, `signals.lamp.hold`, `signals.lamp.door` |
| 뷰어 | `viewer.canvas`, `viewer.button.view.xy/yz/xz/iso`, `viewer.button.zoomFit`, `viewer.check.showGrid`, `viewer.check.renderExecuted` |
| 다이얼로그 | `dialog.ok`, `dialog.cancel`, `dialog.close`, `appconfig.combo.language`, `appconfig.check.darkTheme` |

---

## 6. 단계별 체크리스트

| Phase | 체크 |
|-------|------|
| 0 | ✅ **완료(2026-10-05)** — ☑ 전 프로젝트 TFM `net10.0` ☑ `GrblPilot.Wpf.App` 생성(`UseWPF`, `NoWarn WPF0001`, `app.manifest`) ☑ `App.xaml` + Host + `AddGrblPilotWpfApp()` ☑ 빈 `MainWindow`(탭 7 + `AutomationId`) ☑ `GrblPilot.UITests` = `UiPlatform`·`UiSession`·`Ui`·`Pump`·`Capture` + 첫 시나리오(탭 7 선택·렌더·상태) ☑ §1 규칙 R1~R11 문서화. **미룸**: `AppThemes`(컨버터·문자열 사전이 생기는 Phase 1), `StatusPollingService`/`MachineModelService`/`DebugAutoConnect`(Phase 1) |
| 1 | 🟡 **거의 완료(2026-10-05)** — ☑ 서비스 8종(`AppConfig`·`MessageBox`·`MacroEditor`·`WpfTheme`·`Url`·`WpfUiDispatcher`·`Localization` + 프레임워크 무의존 이식 2종 `StatusPolling`·`MachineModel`·`DebugAutoConnect`) ☑ `Converters.xaml`(+`BoolToVisibility`) ☑ `Locale/*.xaml`(221키×2) + `LocalizationService` ☑ `AppThemes`(컨버터 사전 단일 진입, 멱등) ☑ 하네스: 언어 전환·미지원 문화권 폴백·테마 전환·사전 키 정합성·hosted service 구성. **미룸**: 다이얼로그 시나리오(`WindowService`는 뷰가 필요 → Phase 2), `Themes/AppResources.xaml`(문자열은 `LocalizationService`, 컨버터는 `AppThemes`가 이미 소유) |
| 2 | ✅ **완료(2026-10-05)** — ☑ 소형 뷰 9종(About·ErrorsAndAlarms·Connection·Language·StepperCalibration·Goto·Probing·Outline·WorkParameters) ☑ `WindowService`(두 호스팅 형태: Window 자체 뷰 / 패널을 감싸는 대화상자) + 등록 ☑ `ProbingView`를 셸 탭에 연결 ☑ 하네스: 다이얼로그 5종(About은 자체 닫기 버튼까지) + Probing 탭 + Goto/Outline/WorkParameters 단독 레이아웃 |
| 3 | ✅ **완료(2026-10-05)** — ☑ 상태 패널 7종 ☑ `StatusBarView`(셸 하단 도킹) ☑ **시뮬레이터 + 실제 TCP 하네스 배선** ☑ `JogButton`·`JogPanelInput`·`JogView`(연속 홀드·스텝 조그를 컨트롤러 수신 라인으로 검증) ☑ `MdiInput`·`MDIView`(타이핑→Send로 기계 이동) ☑ `ConsoleView`(+ 테일 추적 자동 스크롤) ☑ **`GrblTabView`**(좌 DRO·신호 / 우 퀵 탭·패널·조그·MDI / 하단 제어 바 / 프로그램·콘솔 서브 탭) ☑ 하네스: 표면 전수(퀵 탭 전환·콘솔 로그·Clear·자동 스크롤). **미룸**: 프로그램 탭 내용(Phase 4-5), Macro 퀵 패널(Phase 4) |
| 4 | ✅ **완료(2026-10-05)** — ☑ `GCodeListView`(DataGrid + 컨텍스트 메뉴 + 드래그&드롭 + 실행 라인 따라가기) ☑ `MacroExecuteView`(퀵 패널 자리표시자 대체) ☑ `OffsetView`·`ToolView`·`SettingsView`(Expander 그룹) ☑ `AppConfigView`(언어·테마·기본 연결·조그 기본값) — 관련 탭 4개(오프셋·공구·Grbl 설정·앱 설정)가 모두 실제 뷰를 호스팅 ☑ 하네스: **잡 스트리밍**(로드→사이클 시작 버튼→기계 이동→진행률→컨트롤러 수신 라인), 패널 5종 단독 레이아웃, 셸 탭 4종 표시, 언어 콤보가 실제 문화권 목록을 나열. **미룸**: 공구교환 시나리오(시뮬레이터 M6 모델링 확인 후), `PIDLogView`·`TrinamicView`(grblHAL 하드웨어 의존 스텁 — Avalonia 헤드도 스텁), Wizards·Converters 뷰(Avalonia 헤드에 **뷰가 존재하지 않음** → 이식 대상 없음, 메뉴만 자리표시자) |
| 5 | ✅ **완료(2026-10-05)** — ☑ `ToolpathCanvas`·`ToolpathRenderer`·`ViewportDecorRenderer` ☑ **셸 메뉴·아이콘 툴바**(세그먼트 글리프, 메뉴로 다이얼로그 3종 실제 열기) ☑ **픽셀 계수 하네스**(`Support/Pixels` + 빈 화면/그린 화면 비교, 장식 렌더 + `screen.png`) ☑ 하네스 테마를 `App.xaml`과 일치 ☑ **`NumericField`**(`GrblPilot.UI`의 `NumericFieldViewModel` + WPF 컨트롤·템플릿, ProbingView 배선, 단위 15건 + 하네스 3건) ☑ **`WindowFitting`**(P/Invoke `MonitorFromWindow`/`GetMonitorInfo`/`GetDpiForWindow`, 셸 배선, 순수 함수 4건 + 실제 모니터 3건) ☑ **`GrblPilot.Wpf.ViewerHarness`**(프로덕션 뷰어 + 스크립트 러너, `--measure` 모드, 러너 계약 테스트 6건) — 실측: **5만 줄(세그먼트 50,002) 실행 중 평균 45.1~51.0 / 최소 14.8~23.3 / 마지막 49~59 FPS**(4회 반복, Avalonia 기준선 36~42 FPS보다 낮지 않다) |
| 6 | ✅ **완료(2026-10-05)** — ☑ `AutomationId` 감사(`surface-ids`: 모든 탭 + 열린 메뉴의 누르거나 입력할 수 있는 컨트롤, 실패 시 조상 체인 출력) ☑ 배선 감사(`surface-wired`: Command / JogButton 커맨드 / IsChecked 되쓰기) ☑ 전수 조작(`surface-tabs`: 메인·서브 탭 전부 클릭 + 선택 + 내용 크기) ☑ 번들(`failure/log/state/screen` + `state.txt`에 연결·컨트롤러·잡·게이트·테마·시나리오 이력) ☑ **바인딩 경고 0을 모든 시나리오가 단언**(`PresentationTraceSources` 수집기 + 가드 테스트) ☑ **Avalonia 코드 전부 삭제**(`GrblPilot.Avalonia.App`·`GrblPilot.E2ETests`·`GrblPilot.ViewerHarness` + 솔루션/도구 정리, Avalonia 패키지 0건, 빌드 경고 0) ☑ 문서 갱신(AGENTS·project-status·이력 배너). **미이식 없음** — D1 해결(§10.1), 뷰어 스트라이드·장식·작업 영역은 `UITests/Rendering`(8건), 공구교환 M6는 `ToolChangeUiTests`(2건)가 덮는다 |

---

## 7. 규모 집계

| 구분 | 파일 | 줄 |
|------|------|-----|
| 그대로 (Core + Infrastructure + UI) | 206 | 25,093 |
| 그대로 (Core.Tests) | 41 | 5,773 |
| 그대로 (GrblSimulator + .Tests) | 16 + 6 | 3,620 + 1,478 (테스트 97) |
| **이식 대상 (View 헤드)** | **90**(XAML 35 + C# 55) | **7,066** |
| 이식 대상 (뷰어 하네스) | 7 | 598 |
| 분해 (IntegrationTests) | 48 | 6,762 |
| 재작성 (E2ETests) | 25 | 2,962 |

*문서 버전: 1.0 — 2026-10-05*
