# GrblPilot — 기능 모듈(Feature Module) 재설계

> **작성**: 2026-10-05 · **대상**: `GrblPilot.UI` / `GrblPilot.Avalonia.App`
> **목적**: 기능별로 코드를 분리하고, UI를 기능 단위(패널)로 분해한 뒤, **각 기능을 DI로 개별
> 테스트**할 수 있게 만든다. 평면 목록(`AddGrblPilotUI` 40줄)과 인라인 패널(`GrblTabView`)로
> 생긴 "누더기"를 끊는다.

---

## 1. 문제 — 지금 무엇이 누더기인가

| 증상 | 실측 |
|------|------|
| 기능 경계가 없다 | `GrblPilot.UI/Extensions/ServiceCollectionExtensions.cs`가 ViewModel 약 40개를 **한 목록**에 등록. 어느 등록이 어느 기능인지 알 수 없다 |
| 기능을 개별로 테스트할 수 없다 | 테스트가 **기술 계층별**(Core/Integration/E2E)로만 조직돼 있어, "이 기능만 조립해서 돌린다"가 불가능하다 |
| UI가 기능 단위가 아니다 | `GrblTabView.axaml`(360줄)에 냉각수·스핀들·피드/급이송 패널이 **인라인**으로 박혀 있다. 뷰가 아니라 마크업 뭉치다 |
| 셸이 모든 것을 안다 | `MainViewModel` 생성자가 하위 ViewModel 20개를 직접 받는다 |

## 2. 목표 구조

### 2.1 기능 모듈 계약

```csharp
// GrblPilot.UI/Features/IFeatureModule.cs
public interface IFeatureModule
{
    string Name { get; }                              // 진단·테스트 메시지용
    void Register(IServiceCollection services);       // 기능이 자기 등록을 소유한다
}
```

* **기능이 자기 등록을 소유한다.** `AddGrblPilotUI`는 기능 목록을 순회하며 `Register`만 부른다.
* **명시적 목록**(리플렉션 탐색 금지). `Features/FeatureModules.cs`의 `All`이 유일한 목록이라
  grep으로 찾을 수 있고, 기능이 실수로 끼어들 수 없다.

### 2.2 폴더 배치

```
GrblPilot.UI/                             GrblPilot.Avalonia.App/
├── Features/                            ├── Features/
│   ├── IFeatureModule.cs                │   ├── Connection/ConnectionView.axaml(.cs)
│   ├── FeatureModules.cs                │   ├── MachineStatus/
│   ├── Connection/                      │   │   ├── DROControl.axaml(.cs)
│   │   ├── ConnectionFeature.cs         │   │   ├── CoolantPanelView.axaml(.cs)
│   │   └── ConnectionViewModel.cs       │   │   └── …       # 그 기능의 패널 뷰
│   ├── MachineStatus/                   │   ├── Job/GCodeListView.axaml(.cs)
│   ├── Job/                             │   └── …
│   └── …                                ├── Shell/            # 셸이 직접 호스팅하는 뷰
├── Shell/MainViewModel.cs               │   ├── MainWindow.axaml(.cs)
└── Extensions/…                         │   ├── GrblTabView.axaml(.cs)
                                         │   └── StatusBarView.axaml(.cs)
                                         ├── Controls/        # 기능 무관 공용 컨트롤
                                         └── Services/ …
```

두 프로젝트의 `Features/<기능>/` 가 같은 이름을 쓴다 — ViewModel은 `GrblPilot.UI.Features.<기능>`,
패널 뷰는 `GrblPilot.Avalonia.App.Features.<기능>`(셸 뷰는 `GrblPilot.Avalonia.App.Shell`).
셸 XAML은 참조하는 기능마다 자기 접두사를 선언한다(예: `xmlns:job=…Features.Job`) — 그 목록이
곧 셸이 조합하는 기능 목록이다.

### 2.3 기능 경계 (1단계)

| 모듈 | 소유 ViewModel |
|------|----------------|
| `ConnectionFeature` | `ConnectionViewModel` |
| `MachineStatusFeature` | `StatusViewModel`, `MachinePositionViewModel`, `THCMonitorViewModel` |
| `JogFeature` | `JogViewModel` |
| `JobFeature` | `JobViewModel`, `GCodeListViewModel`, `JobParametersViewModel` |
| `MdiFeature` | `MDIViewModel` |
| `MacroFeature` | `MacroExecuteViewModel`, `MacroEditorViewModel` |
| `GotoFeature` | `GotoViewModel` |
| `OutlineFeature` | `OutlineViewModel` |
| `WorkParametersFeature` | `WorkParametersViewModel` |
| `ConsoleFeature` | `ConsoleViewModel` |
| `OffsetsFeature` | `OffsetViewModel` |
| `ToolsFeature` | `ToolViewModel` |
| `SettingsFeature` | `SettingsViewModel` |
| `AppConfigFeature` | `AppConfigViewModel`, `LanguageViewModel` |
| `ViewerFeature` | `GCodeViewerViewModel`, `GCodeViewerConfigViewModel` |
| `ToolWindowsFeature` | `ToolWindowsViewModel`, `AboutViewModel`, `ErrorsAndAlarmsViewModel`, `PIDLogViewModel`, `StepperCalibrationViewModel`, `TrinamicViewModel`, `PortDialogViewModel` |
| `WizardFeature` | `LatheWizardsViewModel`, `DragKnifeViewModel`, `CameraViewModel` |
| `ConverterFeature` | `ExcellonConverterViewModel`, `HpglConverterViewModel`, `GCodeRotateViewModel`, `GCodeWrapViewModel`, `NumericFieldViewModel`, `NumericComboBoxViewModel`, `LEDControlViewModel` |

> `MainViewModel`은 기능이 아니라 **셸**이므로 모듈 목록에 넣지 않는다.

### 2.4 UI 패널 분해 (1단계)

`GrblTabView`에 인라인돼 있던 세 패널을 독립 뷰로 추출한다. 각 뷰는 `x:DataType`을 스스로 선언해
**자기 DataContext 타입에 대해 컴파일 바인딩**되고, 셸은 `DataContext`만 넘긴다.

| 새 뷰 | DataContext | 이전 위치 |
|-------|-------------|-----------|
| `CoolantPanelView` | `StatusViewModel` | `GrblTabView.axaml` 인라인 |
| `SpindlePanelView` | `StatusViewModel` | `GrblTabView.axaml` 인라인 |
| `FeedOverrideView` | `StatusViewModel` | `GrblTabView.axaml` 인라인 |

### 2.5 셸 합성 (2단계)

셸은 창 크롬과 탭 전환 때문에 결국 모든 기능 ViewModel을 알아야 한다. 그 지식을 **생성자 인자
20개**가 아니라 계약 하나로 표현한다.

```csharp
public MainViewModel(IShellFeatures features)
{
    Connection = features.Require<ConnectionViewModel>();   // 없으면 이름을 대며 실패
    Offsets    = features.Optional<OffsetViewModel>();      // 없으면 패널이 빈 채로 남는다
}
```

* `IShellFeatures.Require<T>()` — 반드시 있어야 하는 기능. 없으면 그 ViewModel 이름과
  `FeatureModules.All` 을 언급하며 던진다(무음 빈 패널 방지).
* `IShellFeatures.Optional<T>()` — 없어도 되는 기능.
* XAML 바인딩 표면(`Connection`, `Job`, …)은 그대로라 **뷰와 테스트는 바뀌지 않는다**.

## 3. 테스트 전략

| 테스트 | 고정하는 것 |
|--------|-------------|
| `FeatureModuleTests.TheModuleList_HoldsExactlyTheKnownFeatures` | 기능 목록이 알려진 집합과 정확히 일치(누락·잉여 없음) |
| `FeatureModuleTests.EveryModule_RegistersExactlyItsOwnViewModels` | 각 모듈이 자기 ViewModel만 등록한다 |
| `FeatureModuleTests.NoViewModel_IsOwnedByTwoFeatures` | ViewModel 소유가 겹치지 않는다 |
| `FeatureModuleTests.EachFeature_ComposesOnItsOwn` | 기능 하나(+ 선언한 의존)만 조립해도 그 기능이 해석된다 — **개별 테스트 가능** |
| `FeatureModuleTests.EveryFeatureViewModel_ResolvesFromTheProductionContainer` | 프로덕션 컴포지션 루트에서 모든 기능 ViewModel이 해석된다 |
| `ShellFeaturesTests.Require_Throws_WhenNoFeatureRegisteredTheViewModel` | 필수 기능이 빠지면 이름을 대며 실패(무음 빈 패널 방지) |
| `ShellFeaturesTests.MainViewModel_ExposesOnlyComposedFeatures` | 셸이 노출하는 모든 ViewModel이 등록된 기능에서 온다 |
| `FeaturePanelTests` (headless) | 추출한 패널이 실제로 렌더되고 커맨드가 살아 있다 |

## 4. 마이그레이션

1. ~~**2단계 — 파일 이동**~~ — **완료(2026-10-05)**: ViewModel 43개를 `Features/<기능>/`로 옮기고
   네임스페이스를 `GrblPilot.UI.Features.<기능>`(셸은 `GrblPilot.UI.Shell`)으로 바꿨다.
   XAML `xmlns:vm` 30곳과 테스트 `using`을 함께 갱신했다.
2. ~~**3단계 — 셸 합성**~~ — **완료(2026-10-05)**: `MainViewModel`의 20개 생성자 인자를
   `IShellFeatures` 하나로 바꿨다(§2.5). XAML 바인딩 표면은 그대로다.
3. ~~**4단계 — 뷰 정렬**~~ — **완료(2026-10-05)**: 뷰 31쌍(`.axaml`+`.axaml.cs`)을
   `GrblPilot.Avalonia.App/Features/<기능>/`(셸 뷰는 `Shell/`)로 옮기고 `x:Class`·네임스페이스를
   맞췄다. 셸 XAML 두 곳(`MainWindow`, `GrblTabView`)은 참조하는 기능마다 접두사를 선언한다.
   `LocalizationResourceTests`는 `Views/` 하드코딩 대신 `Shell/`·`Features/`를 재귀 스캔한다.
4. ~~**기능 간 결합 제거**~~ — **완료(2026-10-05)**: 앱 메뉴(`ToolWindowsViewModel`)를
   `GrblPilot.UI/Shell/`로 옮겼다. 여러 기능의 다이얼로그를 여는 것은 셸의 일이고, 셸은
   `IShellFeatures`로 해석하므로 어떤 기능도 다른 기능의 ViewModel을 알지 않는다.
   `ToolWindowsFeature`는 자기 다이얼로그(About·Errors·PIDLog·Stepper·Trinamic·PortDialog)만
   등록한다.

이로써 4단계가 모두 끝났다 — **모든 기능이 ViewModel·View·DI 등록·테스트를 자기 폴더에 두고,
다른 기능 없이 조립·테스트된다**(`FeatureModuleTests.EachFeature_ComposesOnItsOwn`이 고정).

## 5. 원칙 (기존 AGENTS.md에 추가)

* **기능이 자기 등록을 소유한다** — 새 ViewModel은 그 기능의 `IFeatureModule`에서 등록한다.
  `AddGrblPilotUI`에 직접 추가하지 않는다.
* **패널은 자기 `x:DataType`을 선언한다** — 셸은 `DataContext`만 넘기고 마크업을 인라인하지 않는다.
