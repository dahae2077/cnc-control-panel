# 3D G-Code Viewer 구현 설계

> 대상: `GrblPilot.Avalonia.App`의 3D 툴패스 뷰어 (`GrblTabView` 프로그램 탭의 오른쪽 패널)
> 관련 문서: `docs/architecture-redesign.md`, `docs/project-status.md` §3.4 / §3.6 / §6
> 상태: **단계 1~7 구현 완료, §7.2 잔여 정확도 항목 조치 완료**(2026-10-04) — §6.1·§7.4 참고

---

## 0. 요약 (TL;DR)

| 질문 | 답 |
|------|-----|
| 재사용 가능한 오픈소스 "툴패스 뷰어 라이브러리"가 있는가? | **없다.** .NET 생태계에는 GCode **파서/에뮬레이터**만 라이브러리로 존재하고(이 저장소는 이미 보유), 뷰어는 전부 *애플리케이션*이다(GRBL-Plotter·OrcaSlicer·UGS·gSender·ncSender). |
| 남은 선택지는 무엇인가? | 렌더링 **백엔드** 선택이다: ① HelixToolkit.Avalonia(DX11) ② HelixToolkit.Nex(Vulkan) ③ Silk.NET/OpenGL ④ Avalonia/Skia 자체 2D 투영 ⑤ Veldrid ⑥ OpenTK ⑦ WebView+three.js |
| 권장안 | **④ Avalonia/Skia 자체 2D 투영 렌더러** |
| 이유(한 줄) | 툴패스는 결국 선분 다발이다. GPU 3D 엔진의 이점(셰이딩·깊이버퍼)이 필요 없고, 무엇보다 **이 저장소의 검증 표준(headless 실렌더 + E2E 스크린샷)을 유일하게 그대로 유지**한다. |
| 되돌릴 수 있는가? | 예. 렌더러를 `IToolpathRenderer` 뒤에 두면, 나중에 ①/③으로 갈아탈 때 Core·UI 계층은 손대지 않는다. |

---

## 1. 요구사항 — 레거시 뷰어가 실제로 하던 일

이식 대상은 `CNC GCodeViewer`(구 WPF, `net9.0-windows`, **HelixToolkit.Wpf 2.27.3**)이다.
`Renderer.xaml.cs`가 **59.3 KB** 단일 파일로 사실상 전부를 담고 있어, 코드가 아니라 **행동 명세**로 읽어야 한다.

### 1.1 렌더 대상 (`Renderer.xaml`의 시각 요소 5+2종)

| 요소 | 레거시 구현 | 색·옵션 |
|------|------------|---------|
| 절삭 이동 (G1/G2/G3/G5) | `LinesVisual3D` | `CutMotionColor` (기본 Red), 두께 1 |
| 급속 이동 (G0) | `LinesVisual3D` | `RapidMotionColor` (LightPink), 두께 0.5 |
| 인출 이동 (캔드 사이클) | `LinesVisual3D` | `RetractMotionColor` (Green), 두께 0.5 |
| **실행 완료 구간** | `LinesVisual3D` | `HighlightColor` (Crimson), 두께 2 — 진행률 표시 |
| 공구 원점/현재 위치 | `LinesVisual3D` | `ToolOriginColor`, 두께 1.5 |
| 작업 영역(envelope) | `LinesVisual3D` | `ShowWorkEnvelope` |
| 작업물 경계(bounding box) | `LinesVisual3D` | `ShowBoundingBox` |
| 그리드 | `GridLinesVisual3D` | `ShowGrid`, 기계 travel 크기로 스케일 |
| 공구 형상 | `TruncatedConeVisual3D` | `ToolVisualizer` = 없음/원뿔/십자, `ToolAutoScale`, `ToolDiameter` |
| 뷰 큐브 / 좌표계 | Helix 내장 | `ShowViewCube`, `ShowCoordinateSystem` |
| 위치 텍스트 오버레이 | `TextOverlayControl` | `ShowTextOverlay` |

### 1.2 카메라·상호작용

- `SaveView()` / `RestoreView()` / `ResetView()`, `CanRestoreView`
- 뷰 모드: 3D / XY / XZ / YZ(`ViewMode` 0~3), 직교(Orthographic) 기본
- 마우스 orbit/pan/zoom, `MinDistance`(0.05) 줌 하한, `ZoomExtentsWhenLoaded`
- 뷰포트에 GCode 파일 **드래그&드롭**
- `SetLimits()`(기계 한계), `SetStartPosition()`, `SetToolPosition()`

### 1.3 이미 이식된 것 / 없는 것

| 계층 | 상태 |
|------|------|
| `IGCodeParser` (Core) | ✅ 존재·DI 등록. §3.4에서 명령 파싱 버그 수정 완료 |
| `IGCodeEmulator` (Core) | ✅ 존재 (`GCodeEmulator`, `.Canned`, `.Motion`), 토큰 → `RunAction`(절대좌표) |
| `IGCodeViewerConfig` (Core) | ✅ 20여 개 옵션 + **카메라 상태 9개 값**까지 직렬화 가능하게 정의됨 |
| `GCodeViewerConfigViewModel` (UI) | ✅ 설정 위임 전부 구현 |
| `GCodeViewerViewModel` (UI) | ⚠️ 존재하나 **미연결 + 확장성 문제**(§7.2) |
| `MainViewModel.GCodeViewer` | ⚠️ 생성자 주입·노출은 되어 있음 |
| Avalonia **View** | ❌ 없음 (`GrblTabView.axaml`의 `Viewer3DPane` = 안내 텍스트 자리표시자) |
| `Render` 호출자 | ❌ 없음 (파일 로드 → 파싱 → 에뮬레이션 연결 필요) |

즉 **파이프라인 앞단(파서·에뮬레이터·설정)은 완비, 뒷단(기하 모델 → 화면)이 비어 있다.**

---

## 2. 오픈소스 라이브러리 조사

### 2.1 "가져다 쓰면 되는" 툴패스 뷰어는 없다

조사 결과 .NET 쪽 재사용 가능 자산은 전부 **파서·인터프리터**이고, 뷰어는 애플리케이션이다.

| 프로젝트 | 언어/스택 | 재사용성 |
|---------|----------|---------|
| [Michael-F-Bryan/gcodes](https://github.com/Michael-F-Bryan/gcodes) | C#, MIT | 파서/인터프리터 라이브러리. **이 저장소의 `IGCodeParser`/`GCodeEmulator`가 이미 상위 호환** |
| GcodeParserSharp (NuGet) | C# | 시간·필라멘트 추정 목적 파서 |
| [GRBL-Plotter](https://github.com/svenhb/GRBL-Plotter) | C# WinForms | 애플리케이션. 기하 처리 참고용 |
| [MachineSimulation.OpenGL](https://repos.ecosyste.ms/topics/objecttk) | C# + OpenGL | 애플리케이션. 툴패스 렌더 참고용 |
| [OrcaSlicer GCode Viewer](https://deepwiki.com/SoftFever/OrcaSlicer/3.3-gcode-viewer-and-preview) | C++ / OpenGL | **아키텍처 참고서**(정점 버퍼·기능별 색·순차 애니메이션). 코드 재사용 불가 |
| UGS (JOGL) / gSender · ncSender (Electron + three.js) / cncjs (Node + three.js) | Java / JS | 애플리케이션. "3D 뷰어는 three.js로 한다"는 업계 관행의 근거 |

**결론: 렌더링 계층은 직접 작성해야 한다.** 다행히 필요한 것은 3D 엔진이 아니라 **선분 렌더러 + 카메라**다.

### 2.2 후보 ① HelixToolkit.Avalonia.SharpDX

검증된 사실 (NuGet 메타데이터, 2026-10-04 조회 기준 최신 3.1.2):

```
HelixToolkit.Avalonia.SharpDX 3.1.2
  TFM: net8.0 (+ .NETFramework4.8)
  → HelixToolkit.SharpDX 3.1.2 → SharpDX.Direct3D11 / DXGI / Direct2D1 / D3DCompiler 4.2.0
  → Avalonia 11.2.0, Avalonia.Labs.CommandManager 11.3.0
```

| 장점 | 단점 |
|------|------|
| 레거시 이식이 가장 가깝다 (`HelixViewport3D`→`Viewport3DX`, `LinesVisual3D`→`LineGeometryModel3D`) | **Windows 전용.** 문서에 "DirectX rendering on Windows"라 명시, 메인테이너도 "DirectX only runs on Windows"라고 답변([#2318](https://github.com/helix-toolkit/helix-toolkit/issues/2318)). TFM이 `net9.0`(비-windows)인 이 저장소와 어긋난다 |
| 카메라 조작·inertia·뷰 큐브·좌표계·그리드·SSAO/OIT/FXAA가 내장 | **SharpDX 4.2.0은 2019년 이후 중단된 프로젝트** → 유지보수 리스크를 그대로 상속 |
| MIT, WPF 시절 축적된 문서·샘플이 풍부 | **Avalonia 바인딩은 2025-08에야 추가된 신생 경로** — 릴리스 3개(3.0/3.1.1/3.1.2), 독립 샘플 없음, 문서 빈약 |
| 설정 계약(`IGCodeViewerConfig`)과 거의 1:1로 매핑 | **headless E2E에서 그릴 수 없다** — 자체 D3D 디바이스/GPU interop 표면을 만들어 Avalonia 헤드리스 Skia 파이프라인에 합성되지 않는다. `CaptureRenderedFrame()` 기반 `screen.png` 산출물과 CI(GPU 없음) 검증이 무력화 |
| | 의존성 무게(SharpDX 4종 + Roslyn + BitmapFont), FL10 이하에서 FXAA/OIT 불가, 항목 제거 시 화면 미갱신·logical child 재부모화 이슈 보고 |

> 참고로 저장소 루트의 `helix-toolkit/`은 클론이 아니라 `HelixToolkit.Wpf.dll` 1개다(레거시 참조용, 커밋 금지 대상).

### 2.3 후보 ② HelixToolkit.Nex.Avalonia (Vulkan)

```
HelixToolkit.Nex.Avalonia 1.2.0
  TFM: net8.0
  → HelixToolkit.Nex.Graphics.Vulkan 1.2.0, HelixToolkit.Nex.Interop.DirectX 1.2.0
  → **Avalonia 12.0.0**
```

| 장점 | 단점 |
|------|------|
| Vulkan 1.3 네이티브, Avalonia **GPU interop**(`ICompositionGpuInterop` + `CompositionDrawingSurface`)으로 합성 — 임베디드 창 불필요 | **Avalonia 12.0.0 요구** → 앱 전체를 11.2.3에서 올려야 한다(현재 무관한 광범위 회귀 위험) |
| HelixToolkit의 공식 차세대 엔진, .NET 9 기준 설계 | **알파 수준**(1.3.0-alpha 계열), API 변동, NuGet 설명조차 "Package Description" |
| Windows + Linux | **Vulkan 1.3 필수, OpenGL/소프트웨어 폴백 없음** → 구형 Intel iGPU·VM에서 아무것도 안 그려진다. macOS 없음 |
| | headless E2E는 여전히 불가 |

**판정: 지켜볼 후보. 지금 채택하면 Avalonia 12 업그레이드 + 알파 의존 + 하드웨어 요구를 동시에 떠안는다.**

### 2.4 후보 ③ Silk.NET(또는 OpenTK) + `OpenGlControlBase`

`Avalonia.OpenGL.Controls.OpenGlControlBase`의 `OnOpenGlInit/OnOpenGlRender/OnOpenGlDeinit`에서 `GlInterface.GetProcAddress`로 함수 포인터를 얻어 [Silk.NET](https://www.nuget.org/packages/Silk.NET.OpenGL)(2.23.0) 바인딩을 로드하는 방식.

| 장점 | 단점 |
|------|------|
| 크로스플랫폼(GL/ANGLE), MIT, 의존성 가벼움(`Avalonia.OpenGL` + `Silk.NET.OpenGL`) | 카메라·클리핑·피킹·뷰 큐브·그리드·오버레이를 **전부 직접** 작성 |
| 선분 렌더는 본질적으로 단순(`GL_LINES` + VBO 1개) → 수십만 세그먼트 60fps | `GlInterface`는 **의도적으로 최소 API만 노출**(`GL_LINE_STRIP` 상수조차 없음) → 모든 GL 호출을 Silk.NET으로 우회 |
| 툴패스 전용 최소 렌더러라 scene graph 오버헤드 없음 | GL 호출은 **반드시 3개 콜백 안에서만** 유효(context 현재화 문제), UI 스레드에서 `MakeCurrent` 불가 |
| | 드라이버 취약 사례 보고 — Avalonia의 가상화된 GL context에서 `GenBuffer()`가 0을 반환(NVIDIA RTX 40/50 계열) |
| | **headless 테스트에서 GL context가 없어 전혀 실행되지 않는다** → 뷰포트 한 곳만 검증 표준에서 낙오 |

### 2.5 후보 ④ Avalonia/Skia 자체 2D 투영 렌더러 ← **권장**

`Control.Render(DrawingContext)`에서 직접 3D 수학(카메라 → 원근/직교 투영 → 근평면 클리핑)을 수행한 뒤 선분을 그린다. 대량 구간은 `Avalonia.Skia`의 `ISkiaSharpApiLeaseFeature`로 `SKCanvas.DrawPoints(SKPointMode.Lines, …)`를 사용해 **한 번의 호출로 배치**한다.

| 장점 | 단점 |
|------|------|
| **새 네이티브 의존성 0.** 모든 Avalonia 지원 플랫폼에서 동작 | 진짜 3D 파이프라인 아님 — 깊이 버퍼·셰이딩·PBR·투명도 정렬 없음(가공물 형상 시뮬레이션은 불가) |
| **headless에서 실제 Skia 픽셀로 렌더된다.** 이 저장소는 이미 `UseHeadlessDrawing = false` + `.UseSkia()`로 테스트를 돌리므로(`ArtifactE2ETests`: "headless drawing is disabled so Skia renders it"), 뷰어도 `screen.png` 골든 이미지·`VisualQuery` 검사 대상이 된다 | 성능 상한: 10⁵~10⁶ 세그먼트에서는 세그먼트당 `DrawLine`이 느리다 → **Skia 배치 경로 + 프러스텀 컬링 + `MinDistance` 적응 감쇄** 필수 |
| **프로덕션과 테스트가 같은 렌더 경로** — "테스트용 스텁 렌더러" 분기 불필요 | `ISkiaSharpApiLeaseFeature`는 `Avalonia.Skia` 참조가 필요하고 버전에 따라 내부 사정이 바뀔 수 있다 |
| 코드량이 작다 — 카메라+클리퍼+드로어 분할해도 400~700줄, 파일당 500줄 규칙 준수 | 뷰 큐브·텍스트·공구 형상은 2D 도형으로 직접 그린다(단순하지만 수작업) |
| 클릭한 화면 지점 → GCode 원행 번호 역추적이 **화면공간 거리 계산**으로 간단(Helix picking보다 쉽다) | |
| 라이선스·재배포 이슈 없음, `net9.0` 크로스플랫폼 TFM 유지, DI/MVVM 규칙 그대로 | |

### 2.6 후보 ⑤ Veldrid (AvaloniaRender / Avalonia.Veldrid)

Veldrid 4.9.0은 Vulkan/D3D11/Metal/OpenGL 멀티백엔드지만, Avalonia 통합은 **임베디드 자식 창**(`EmbeddedWindowOpenGL`) 방식이고 `Avalonia.Veldrid`는 2020년 이후 정체다. 창 z-order·DPI·입력 라우팅·리사이즈 티어링 문제가 보고되며, headless 렌더 불가. **후보 ③보다 모든 축에서 열등** — Vulkan 셰이더용 SPIR-V 빌드 단계까지 추가된다.

### 2.7 후보 ⑥ OpenTK + `OpenGlControlBase`

후보 ③과 같은 계열이다. Avalonia용 OpenTK 통합 PR(#6391)은 **병합되지 않았고**, Windows/WGL에서 불안정 사례가 보고됐다. 유지보수 모멘텀은 Silk.NET이 앞선다. GPU 경로로 갈 경우 **Silk.NET을 택한다.**

### 2.8 후보 ⑦ 임베디드 WebView + three.js

gSender·ncSender·UGS·cncjs 등 상용/주류 송신기가 택한 방식(`LineSegments` + `BufferGeometry`로 수백만 세그먼트를 잘 그린다).

| 장점 | 단점 |
|------|------|
| three.js 생태계의 성숙한 툴패스 데모, 셰이딩·투명도·깊이 무료 | WebView2(Windows)/WebKitGTK(Linux) 런타임 의존 → 배포·플랫폼 편차 |
| 새 언어로 렌더러를 거의 쓰지 않아도 됨(JS ~300줄 + 브리지) | **headless 테스트 불가**, `LogCapture`·`VisualQuery`·`E2EArtifacts` 전부 사각지대 |
| | 수백만 개 float를 IPC로 넘기거나 로컬 HTTP 서버(포트·방화벽·보안) 필요 |
| | "단일 UI 헤드 / 순수 .NET / DI 전용" 원칙과 정면 충돌, 테마·지역화 통합 불가, 두 번째 빌드 파이프라인 |

**판정: 이 저장소에는 부적합.** Electron 기반 앱에는 합리적이지만 Avalonia 데스크톱 앱의 이식 경로는 아니다.

---

## 3. 비교 매트릭스

평가 축은 이 프로젝트의 실제 제약에서 도출했다: ①`net9.0`(비-windows) TFM을 유지하는가 ②이 저장소의 검증 표준(headless 실렌더/E2E)을 유지하는가 ③레거시 기능을 채우는 데 드는 비용 ④성능 상한 ⑤의존성·유지보수 위험.

| 축 | ① Helix.Avalonia | ② Helix.Nex | ③ Silk.NET+GL | **④ Skia 2D 투영** | ⑤ Veldrid | ⑥ OpenTK | ⑦ WebView+three.js |
|----|----|----|----|----|----|----|----|
| 크로스플랫폼 | ❌ Windows만 | ⚠️ Win/Linux(Vulkan 1.3 필수) | ✅ | ✅ | ⚠️ 임베디드 창 | ✅ | ⚠️ WebView 편차 |
| Avalonia 11.2.3 호환 | ✅ (11.2.0 요구) | ❌ **12.0.0 요구** | ✅ | ✅ | ⚠️ 통합 정체 | ✅ | ✅ |
| headless E2E 실픽셀 검증 | ❌ | ❌ | ❌ | ✅ | ❌ | ❌ | ❌ |
| 레거시 기능 충족 | ✅ 거의 1:1 | ✅ | ⚠️ 직접 구현 | ✅ (선·도형·텍스트로 충분) | ⚠️ | ⚠️ | ✅ |
| 구현 코드량 | **최소** | 최소 | 많음(~1.5k줄) | 중간(~600줄) | 많음 | 많음 | 소(JS) + 브리지 |
| 대용량 성능 상한 | 높음 | 높음 | 매우 높음 | 중간~높음(배치 시) | 높음 | 높음 | 높음 |
| 의존성 무게 | 무거움(SharpDX 4종) | 무거움(Vulkan) | 가벼움 | **없음(+Skia API)** | 중간 | 가벼움 | 무거움(WebView) |
| 유지보수 위험 | 높음(신생+SharpDX 종료) | 높음(알파) | 중간(드라이버) | **낮음** | 높음(정체) | 중간 | 중간 |
| 라이선스 | MIT | MIT | MIT | MIT/BSD | MIT | MIT | MIT |

**채택: ④.** ②는 Avalonia 12 업그레이드가 선행돼야 하고, ①은 Windows 전용 + headless 검증 포기 + 종료된 SharpDX 의존이며, ③은 "검증 불가능한 뷰포트"를 만든다. ④만이 **크로스플랫폼·검증가능·무의존성** 세 조건을 동시에 만족한다.

---

## 4. 권장 아키텍처

### 4.1 전체 파이프라인

```
JobRunner.Lines ─► IGCodeParser.ParseBlock (블록별, 모달 상태 유지)
                     │
                     ▼
                 GCodeToken[]  ─► IGCodeEmulator.Execute()  ─► RunAction (절대좌표 · 원 토큰 · LineNumber)
                     │                                            │
                     │                        ★ 없는 조각          ▼
                     └──────────────► IGCodeGeometryBuilder ─► ToolpathGeometry
                                        (아크 테셀레이션, 중복 제거,   ├─ CutLines   : float[] (x1y1z1 x2y2z2 …)
                                         경계상자, 진행 인덱스)         ├─ RapidLines / RetractLines
                                                                       ├─ LineNumbers: uint[]
                                                                       └─ Bounds
                                                                            │
                                          GCodeViewerViewModel ◄────────────┘  (불변 스냅샷 교체)
                                                    │
                                          IToolpathRenderer ─► ToolpathView.Render(DrawingContext)
```

### 4.2 계층별 배치 (파일 500줄·한 클래스 한 파일 규칙 준수)

**`GrblPilot.Core` (순수 .NET, UI 무의존)** — 기하·수학은 전부 여기서 단위 테스트한다.

```
GCode/Viewer/
├── IGCodeGeometryBuilder.cs      # 새 인터페이스
├── GCodeGeometryBuilder.cs       # RunAction → ToolpathGeometry (분류·누적)
├── ToolpathAccumulator.cs        # 이동 누적 + MinDistance 필터 + mm 변환 (internal)
├── ToolpathGeometry.cs           # 불변 스냅샷: float[] + Kinds[] + LineNumbers[] + Bounds
├── ViewportSize.cs               # 뷰포트 크기 (UI 타입 무의존)
├── ViewerCamera.cs               # orbit/pan/zoom · FitToBox · Project · 뷰 모드
├── ToolpathProjection.cs         # 화면 좌표 선분 버퍼(프레임 간 재사용)
├── ToolpathProjector.cs          # 투영 + 근평면·뷰포트·서브픽셀 컬링
├── GCodeViewerConfig.cs / IGCodeViewerConfig.cs          # (기존) — 해상도 타입·기본값 조정
└── IGCodeEmulator.cs / GCodeEmulator*.cs                 # 곡선 전개(Curves) + 단위 추적
```

**곡선 전개 위치**: 아크·스플라인 세분화는 렌더러가 아니라 `GCodeEmulator.Curves.cs`에 있다.
워크 오프셋·G68 회전·G51 스케일은 에뮬레이터만 아는 모달 상태이므로, 밖에서 전개한 곡선은 앞뒤의
선형 이동과 다른 자리에 놓인다 — 초기 구현이 그랬고, 워크 오프셋이 걸린 원호 끝점에서 점프로 드러났다.

- 수학은 `System.Numerics`(`Vector3`/`Matrix4x4`, 순수 .NET·SIMD)로 통일한다. 당시 Core가 참조하던 `Vector-master/RP.Math.Vector3`에는 행렬 타입이 없어 투영에 부족했다(그 벤더 참조는 쓰는 곳이 없어 2026-10 에 제거됐다).
- `ViewerCamera`를 Core에 두는 이유: 카메라 수학은 UI가 아니라 **검증 대상**이다(투영 결과 골든값 테스트 가능).

**`GrblPilot.UI` (UI 프레임워크 무의존)**

```
ViewModels/
├── GCodeViewerViewModel.cs       # 재작성: ToolpathGeometry + ViewerCamera + 진행 인덱스 + 커맨드
└── GCodeViewerConfigViewModel.cs # (기존) — 유지
```

**`GrblPilot.Avalonia.App`**

```
Rendering/
├── IToolpathRenderer.cs          # ← 되돌릴 수 있는 이음새(교체 지점)
├── SkiaToolpathRenderer.cs       # ④ 구현: 그룹별 일괄 스트로크
├── ToolpathProjection.cs         # 월드 → 화면 변환 + 근평면/뷰포트 클리핑
├── ViewportGridRenderer.cs       # 그리드 · 축 · 뷰 큐브 · 경계/envelope
├── ToolVisualRenderer.cs         # 공구 원뿔/십자
└── OverlayTextRenderer.cs        # 위치·카운트 텍스트
Views/
├── ToolpathView.axaml(.cs)       # 얇은 컨트롤: 입력(orbit/pan/zoom/DnD) + Render 위임 (≤150줄)
└── GrblTabView.axaml              # 자리표시자 → <views:ToolpathView DataContext="{Binding GCodeViewer}"/>
```

- 등록은 **`AddGrblPilotAvaloniaApp()` 한 곳**에서(렌더러·뷰). ViewModel은 이미 `AddGrblPilotUI()`에 있고 `MainViewModel.GCodeViewer`로 노출되어 있어 배선만 추가하면 된다.
- `IGCodeViewerConfig` 영속화는 기존 `IAppConfigService`(`SetInt/SetBool/SetString`)를 사용해 카메라 9개 값 + 토글 + 색상을 저장한다(계약에 이미 필드가 정의되어 있다).

### 4.3 렌더러 인터페이스 (교체 가능성의 핵심)

```csharp
// GrblPilot.Avalonia.App/Rendering/IToolpathRenderer.cs
public interface IToolpathRenderer
{
    /// 카메라·옵션이 바뀌었을 때 화면 좌표계를 다시 계산한다(프레임당 1회).
    void Update(ToolpathGeometry geometry, IGCodeViewerConfig config, ViewerCamera camera, Size viewport);

    /// 실제 그리기. 구현체만 갈아끼우면 나머지 계층은 불변.
    void Render(DrawingContext context, int executedSegmentCount);

    /// 화면 좌표 → GCode 원행 번호 (하이라이트/클릭 이동).
    bool TryHitTest(Point screenPoint, out uint lineNumber);
}
```

이음새가 있으면 나중에 ③(Silk.NET)이나 ①(Windows 전용 경로)을 추가할 때 **Core·UI·VM·테스트는 그대로** 두고 렌더러만 늘릴 수 있다. `IToolpathRenderer`가 Avalonia 타입(`DrawingContext`)을 쓰므로 인터페이스는 App 계층에 둔다(③을 위해 별도 프로젝트 `GrblPilot.Avalonia.Viewer`로 분리하는 것도 가능하나, ④에서는 불필요한 복잡도다).

### 4.4 핵심 수학 (구현 기준)

```csharp
// Core/GCode/Viewer/ViewerCamera.cs — 기계 좌표계(Z 위) 궤도 카메라
public sealed class ViewerCamera
{
    // 상태: target/yaw/pitch/distance. Position·LookDirection·UpDirection·Forward·Right 는 파생값.
    public Vector3 Target { get; }
    public double Yaw, Pitch, Distance;
    public double MinDistance = 0.05;
    public bool Orthographic = true;                       // 레거시 HelixViewport3D Orthographic="True"
    public int ViewMode;                                   // 0=3D, 1=XY, 2=XZ, 3=YZ

    public void Orbit(double dxPixels, double dyPixels);
    public void Pan(double dxPixels, double dyPixels, ViewportSize viewport);
    public void Zoom(double notches);                      // MinDistance 클램프
    public void FitToBox(GcodeBoundingBox b, ViewportSize viewport, double margin = 1.15);
    public void SetViewMode(int viewMode);                 // 평면 방향으로 스냅
    public void SetView(Vector3 position, Vector3 look, Vector3 up);  // 설정 복원(역산)

    public Matrix4x4 GetViewMatrix();
    public bool Project(Vector3 world, ViewportSize viewport, out Vector2 screen, out double depth);
}
```

`SetViewMode(3D)`는 레거시 기본값과 같은 **상면도**다(카메라가 부품 위, 화면 위 = +Y, 화면 오른쪽 = +X).
레거시가 저장하던 `UpDirection=(0,1,1)`은 직교 기저가 아니지만 투영 후 화면 방향이 같으므로,
`SetView`는 up 힌트를 재직교화해 동일한 방향을 복원한다(테스트로 고정).

투영은 프레임당 세그먼트 루프에서 뷰 행렬 곱셈·컬링만 수행한다(할당 없음):

```csharp
// Core/GCode/Viewer/ToolpathProjector.cs (개념)
for (int i = 0; i < geometry.SegmentCount; i++)
{
    if (!camera.Project(start, viewport, out var a, out _)) continue;  // 근평면 뒤
    if (!camera.Project(end,   viewport, out var b, out _)) continue;
    if (IsOffScreen(a, b, viewport)) continue;   // 두 끝점이 같은 변 밖 → 가지치기
    if (IsSubPixel(a, b)) continue;              // 0.01px 미만 → 그리지 않음
    projection.Add((ToolpathMoveType)geometry.Kinds[i], a, b);
    if (i < executed) projection.AddExecuted(a, b);   // 진행 하이라이트
}
```

### 4.5 렌더 경로 2단 (성능 전략)

1. **일반 (권장 기본)**: 그룹별 화면좌표 `float[]` 버퍼를 만들어 `ISkiaSharpApiLeaseFeature`로 `SKCanvas.DrawPoints(SKPointMode.Lines, …)` 1회 호출. 세그먼트 수와 무관하게 호출 횟수 O(1).
2. **폴백**: `StreamGeometry`/`GeometryGroup`를 그룹별로 만들고 카메라가 바뀔 때만 재생성. `Avalonia.Skia` 참조를 피하고 싶을 때 사용(`RenderOptions` 기본 경로).

추가 전략: ① 기하 생성은 **파일 로드 시 1회, 백그라운드 스레드** ② 화면 버퍼 재사용(프레임당 할당 0) ③ 드래그 중 30fps 스로틀·유휴 시 전체 품질 ④ `ArcResolution`/`MinDistance`로 LOD ⑤ 진행 하이라이트는 재생성이 아니라 **그릴 대상 구간만 분기**(실행 구간을 `HighlightColor`로 다시 그림).

**구현 결과 (2026-10-04)**: 1번(위쪽 Skia 배치) 대신 2번 경로 + **이동 중 스트라이드**를 넣었다.
실측(50,001 세그먼트, 1200×900, Debug)에서 전체 프레임 100.2 ms, 스트라이드 프레임 6.4 ms 였다.
Skia 배치는 세그먼트당 비용을 더 줄이지만 `Avalonia.Skia` 참조와 두 번째 렌더 경로를 만든다 —
지금 필요한 것은 "드래그가 끊기지 않는 것"이고 그 상한은 스트라이드로 이미 넘겼다. 프로그램이
100만 세그먼트 규모로 커지면 그때 1번을 추가한다(둘은 서로 배타적이지 않다).

### 4.6 진행률 연동

진행 하이라이트는 **컨트롤러가 보고한 기계 좌표**를 따른다(2026-10-05 변경): `ToolpathProgress` 가 보고된 위치가 경로의 어느 세그먼트 위인지 찾아 그 앞은 지나간 것으로 세고, 그 값이 `ExecutedSegmentCount` 다. `RenderExecuted`가 켜져 있으면 실행 구간을 `HighlightColor`(Crimson)로 덧그린다. 갱신은 UI 스레드에서 필드 대입 + `InvalidateVisual()`만 하고 렌더 루프가 병합하도록 둔다(블로킹 금지 규칙 준수).

`JobViewModel.CurrentLine`(송신자가 받은 ack 수)은 일시정지·재개·중단 지점이라 송신자 상태로 남지만, **진행 표시에는 쓰지 않는다** — 컨트롤러는 블록을 planner 에 받아들인 시점에 ack 하고(짧은 프로그램은 통째로), 그 진행은 축보다 앞서 나간다.

**프로그램 목록의 색도 같은 줄을 쓴다**: 뷰어가 `ToolpathGeometry.LineNumbers`(세그먼트 → 원본 줄)로 진행 인덱스를 줄 번호로 되돌려 `GCodeViewerViewModel.MachineLine` 으로 공개하고, 셸(`MainViewModel`)이 그 값을 목록(`GCodeListViewModel.ShowMachineLine`)에 넘긴다 — 두 기능이 서로를 모르게 두는 자리가 셸이다. 목록의 "지금 줄"(초록)은 여전히 잡이 도는 동안만이고, 강조는 기계가 경로 끝에 닿으면 끝난다(`MachineLine` 은 마지막 이동 줄 + 1).

---

## 5. 테스트 전략

| 계층 | 테스트 | 비고 |
|------|--------|------|
| Core.Tests | `GCodeGeometryBuilder` — 아크 테셀레이션 개수/끝점, `MinDistance` 중복 제거, 경계상자, G0/G1 분류, 캔드 사이클 인출 | `GCodeEmulatorStateTests` 옆에 신설 |
| Core.Tests | `ViewerCamera` — `FitToBox` 중심/거리, XY/XZ/YZ 정렬, ortho/perspective 투영 골든값, `MinDistance` 클램프, `Project` 왕복 | 순수 수학, 빠름 |
| Core.Tests | 진행 인덱스 이진 탐색 경계(0·중간·마지막·미존재 행) | |
| IntegrationTests (headless) | `ToolpathView`가 XAML에서 로드되고 `x:DataType` 바인딩 경고 0건(`BindingWarningTests` 확장) | 무음 실패 방지 |
| IntegrationTests | 파일 로드 → `GCodeViewerViewModel.HasToolpath == true`, 세그먼트 수 > 0, `Bounds`가 픽스처 범위와 일치 | 배선 고정 |
| IntegrationTests | `GrblTabView` 분할 — 목록 왼쪽 · 툴패스 오른쪽 · 사이에 `GridSplitter` (기존 커밋의 계약을 컨트롤 존재로 승격) | |
| E2E | `test_gcode.nc` 로드 → 툴패스 렌더 후 **패널 영역에 배경색이 아닌 픽셀이 존재**하는지 확인(과도한 픽셀 단정은 회피) + 실패 시 `screen.png` 아티팩트 | `UseHeadlessDrawing = false` + `.UseSkia()` 덕분에 가능 |

**④를 택하는 결정적 이유가 여기 있다**: `screen.png`는 이 저장소의 실패 디버깅 자산인데, ①/②/③/⑦은 이 이미지에 뷰포트를 남기지 못한다.

---

## 6. 단계별 작업 순서

| 단계 | 내용 | 완료 조건 |
|------|------|----------|
| 0 | 설계 확정(이 문서) + 미해결 항목(§7) 결정 | 사용자 승인 |
| 1 | Core: `ToolpathGeometry` + `IGCodeGeometryBuilder`/구현 + 단위 테스트 | `dotnet test GrblPilot.Core.Tests` 통과 |
| 2 | Core: `ViewerCamera` + 투영/클립 수학 + 단위 테스트 | 골든값 테스트 통과 |
| 3 | UI: `GCodeViewerViewModel` 재작성(불변 스냅샷·카메라·진행·커맨드) + 모의 렌더러로 배선 테스트 | VM 단위·통합 테스트 통과 |
| 4 | App: `ToolpathView` + `SkiaToolpathRenderer`(선분 3그룹만) + 분할창 배선 | headless에서 실제 픽셀 확인 |
| 5 | App: 그리드·축·경계상자·envelope·공구 형상·뷰 큐브·텍스트 오버레이 | 레거시 §1.1 표 전 항목 |
| 6 | App: DnD, 카메라 save/restore, 뷰 모드 4종, 설정 패널 + 영속화 | 레거시 §1.2 표 전 항목 |
| 7 | E2E 시나리오 + `project-status.md`/`architecture-redesign.md` 갱신 | E2E 통과 |

각 단계는 독립 커밋 대상이다(AGENTS.md "하나의 논리적 변경 = 하나의 커밋").

### 6.1 진행 상태

| 단계 | 상태 | 비고 |
|------|------|------|
| 1 (Core 기하) | ✅ 완료 | `GCodeGeometryBuilder`·`ToolpathGeometry`·`ToolpathAccumulator` |
| 2 (Core 카메라·투영) | ✅ 완료 | `ViewerCamera`·`ViewportSize`·`ToolpathProjector` |
| 3 (UI ViewModel) | ✅ 완료 | 불변 스냅샷 + 카메라 + 진행 하이라이트 + 카메라 save/restore |
| 4 (뷰 + 렌더러) | ✅ 완료 | `ToolpathCanvas`(그리기·입력) + `ToolpathRenderer` + `ToolpathView` |
| 5 (장식) | ✅ 완료 | 그리드·축·경계·공구·오버레이 + **작업 영역(envelope)** — 기계 travel 을 `MachineModelUpdater` 가 읽어온다 |
| 6 (DnD·뷰 모드·설정·영속화) | ✅ 완료 | 캔버스 드롭 → 작업 로더, 뷰 모드 4종, 설정 패널 + `IAppConfigService` 영속화 |
| 7 (테스트·문서) | ✅ 완료 | 통합 293(+1 skip) · E2E 19(실픽셀 확인 포함) · 이 문서 |
| 발견 결함 조치 | ✅ 완료 | §7.0 — 15종 + 좌표계·오프셋 연결 |
| §7.2 잔여 정확도 | ✅ 완료 | G68 회전 중심 · `R` 워드 아크 · G28/G30/G92 publish — §7.4 |
| 잔여 항목 2차 | ✅ 완료 | 컨트롤러 G92 배치 · 좌표계 삼각대/뷰 큐브 · 평면 G68 — §7.6 |

구현하며 설계와 달라진 점:

- **곡선 전개 위치**: 렌더러가 아니라 에뮬레이터 안(`GCodeEmulator.Curves.cs`)에 있다(§4.2).
- **좌표계 모델**: 프로그램/기계 프레임을 분리했다(§7.2). 회전·스케일은 프로그램 원점 기준이다.
- **작업 오프셋**: `IWorkOffsetSource`/`WorkOffsetSource` 로 컨트롤러의 `$#` 값을 받아
  기하 생성 시 에뮬레이터에 넘긴다(오프셋 패널이 publish).
- **UI 스레드**: `JobRunner` 는 진행 상황을 스트리밍 스레드에서 알린다. VM 이 바인딩된 상태를
  거기서 고치면 안 되므로(실제로 툴체인지 잡이 멈췄다) `IUiDispatcher` 를 두고 UI 계층은
  인터페이스만, Avalonia 구현은 앱 계층에 둔다.
- **뷰포트 크기**: Avalonia `Size` 가 아니라 Core 의 `ViewportSize` 로 넘긴다(Core는 프레임워크 무의존).
- **2D 평면 뷰에서도 기하는 3D로 유지**하고 카메라만 평면 방향으로 고정한다.
- **카메라 표현**: 레거시처럼 벡터 3개를 *상태*로 두지 않고 `target/yaw/pitch/distance` 를 상태로
  두고 벡터를 파생시킨다(극점에서 퇴화하지 않는다). 복원은 `SetView(..., viewMode)` 로 역산한다.
- **그리기 경로**: 이동 종류별 `StreamGeometry` 한 개씩 그린다(설계 §4.5의 폴백 경로).
  큰 프로그램은 카메라가 움직이는 동안 8,000 세그먼트 예산으로 스트라이드를 적용해 그리고,
  멈추면 전체 경로를 다시 그린다(실측: 50k 세그먼트 100.2 ms → 6.4 ms). Skia 배치 경로는
  넣지 않았다(§4.5, §7.2).
- **마우스 조작**(2026-10-05 변경 2회): 최종은 **가장 단순한 맵**이다 — **좌드래그 이동, 우드래그 회전**
  (가운데 버튼도 회전: SolidWorks 근육 기억), **휠 확대(커서 기준)**, 가운데 더블클릭 화면 맞춤.
  모디파이어 키를 누를 필요가 없다. 좌클릭이 뷰 큐브에 닿으면 시점 변경이 우선한다.
  매핑은 WPF 컨트롤이 아니라 `ViewerNavigation`(Core)에 두고 단위 테스트로 고정한다
  (`ViewerNavigationTests`) — 툴팁과 어긋난 마우스 맵, 아무것도 하지 않는 드래그는 스크린샷으로
  보이지 않는 종류의 결함이다.
  <br>**회전 감각**: 각도/픽셀 상수를 SolidWorks 는 노출하지 않지만(1~100 슬라이더 `swViewRotationMouseSpeed`,
  기본 50 = "느리고 곱게"), 창을 한 번 쓸면 두 바퀴 넘게 돌던 0.5°/px 를 **0.2°/px** 로 늦췄다
  (`ViewerCamera.OrbitRate`, 1,000px ≈ 200°). 방향은 "부품이 포인터를 따라간다"(드래그한 쪽으로 돈다)로
  SolidWorks 와 같고, 회전은 `Target`(맞춤 뒤 부품 중심, 휠 줌 후에는 커서가 가리킨 점)을 축으로 한다.
  회전은 **평면 뷰의 잠금을 푼다**: XY/XZ/YZ 버튼 뒤에서도 드래그하면 자유 시점(3D)이 되고 그 사실이
  설정(`ViewMode`)에도 반영된다(표준 뷰는 잠금이 아니라 출발점이다).
  <br>고친 결함: ① 휠 이벤트의 **날것의 델타(노치당 120)** 를 `Zoom` 에 넘겨 한 칸이 120노치(거리
  1/92,709)였다 → `ViewerNavigation.WheelNotches` 로 노치 단위로 바꾼다. ② 드래그 중 `MouseUp` 을 놓치면
  **버튼 없이 포인터만 움직여도 시점이 따라 돌았다** → `LostMouseCapture` + 버튼 상태 검사로 즉시 끝낸다.
  ③ 가운데 **더블클릭 맞춤이 드래그를 삼켰다** — 두 번째 클릭으로 들어온 누름은 드래그를 시작하지도 않고
  맞춤만 했고, 이미 맞춰진 시점에서는 맞춤이 화면을 바꾸지 않아 그 드래그가 죽은 것처럼 보였다 →
  누름은 항상 드래그를 시작하고, 포인터가 3px 안에서 움직이지 않은 채로 끝난 클릭만 맞춤으로 친다.
- **공구 마커는 기계가 보고한 좌표를 따라간다**(2026-10-05 변경): 보고가 올 때마다 그 좌표를
  목표로 삼고 다음 보고가 올 때까지 이동시켜(`ToolpathMotion.PositionOnSegment`, 250 ms — 상태
  폴링 주기) 움직임이 끊기지 않게 한다. **추정이 아니라 이미 보고된 좌표로의 보간**이므로 마커는
  기계보다 앞서갈 수 없다(보고된 끝점을 넘지 않는다). 이동 중에는 읽기 표시에 `~` 가 붙고,
  도착하면 보고된 값 그대로 표시된다.
  <br>이전에는 보낸 이동을 `ToolpathGeometry.Durations`(거리 ÷ 이송속도)로 추정해 그 위를 걸었다.
  ack 는 planner 수용 시점이라 이동 완료보다 앞서므로(짧은 프로그램은 통째로) 마커가 축보다 앞서
  나갔고, 그 탓에 "뷰어가 진행과 동기화되지 않는다"는 관측이 나왔다. 그 추정 경로와 세그먼트별
  시간 데이터는 제거했다.

---

## 7. 미해결·검증 필요 항목

### 7.0 이번 조치 내역 (2026-10-04)

§7.1/§7.2에서 "미해결"로 남겼던 결함 중 코드로 고칠 수 있는 것을 모두 조치했다. 커밋 단위는 3개다.

| 결함 | 조치 | 고정한 테스트 |
|------|------|---------------|
| 비모달 G 명령을 **고정 `Commands.G0`** 으로 방출 (`G92` → G0, 모달 모션 모드까지 G0로 오염) | 실제 명령 토큰으로 방출. `G92`는 에뮬레이터가 축 워드를 읽도록 `GCAxisCommand9` | `G92_ProducesCoordinateOffsetTokenWithItsAxisWords`, `G92_DoesNotResetTheActiveMotionMode`, `G4_ProducesADwellToken` |
| 비모달 G 블록의 **축 워드가 팬텀 G0 이동**이 됨 (`G92 X0` → 원점 방향 이동) | G 워드가 모션 명령이 아니면 모션 토큰을 만들지 않는다 | `G92_DoesNotTurnAxisWordsIntoAMotion`, `Arc_FollowsTheActiveWorkOffset`, `ModalBlock_AwayFromTheOrigin_DoesNotReportAMoveToTheOrigin` |
| 블록에 G(또는 M) 워드가 **둘 이상이면 "Repeated word"로 블록 전체 거부** (`G90 G0 X10`, `M3 M8`) | G/M 워드를 반복 검사에서 제외(같은 그룹 충돌은 별도 검사가 잡는다) | `BlockWithTwoGWords_ProducesBothCommands`, `BlockWithTwoMWords_ProducesBothCommands`, `TwoCodesFromTheSameModalGroup_AreStillRejected`, `RepeatedAxisWord_IsStillRejected` |
| M 워드가 여러 개면 **마지막 값 하나(`v.M`)** 로 명령을 결정 (`M30 M9` → 프로그램 끝을 못 봄) | 그룹별로 실제 명령을 조회(`WordOf`) | `BlockWithTwoMWords_ProducesBothCommands` |
| yield 필터의 **연산자 우선순위** (`a && b \|\| c` = `(a && b) \|\| c`) | 이동 명령 화이트리스트 + 별도 조건으로 분리 | `ModalBlocks_AreNotReportedAsMoves`, `ModalBlock_AwayFromTheOrigin_...` |
| 모달 블록이 `_action.End` **기본값 (0,0,0)** 때문에 원점으로 가는 가짜 이동을 보고 | `End`를 블록 시작 위치로 초기화 | `ModalBlock_AwayFromTheOrigin_...` |
| 캔드 사이클 분해 이동이 **Start == End** (시작점을 이동 후 위치에서 읽음) | 이동 전 위치를 인자로 전달 | `CannedCycle_Moves_ChainWithoutGaps` |
| **G20/G21 미처리** → 인치 프로그램이 25.4배 작게 표시 | `IGCodeEmulator.UnitFactor` + `RunAction.UnitFactor`, 기하 계층에서 mm 변환(MinDistance 비교도 mm 기준) | `InchProgram_GeometryIsReportedInMillimetres`, `MinDistance_IsComparedInMillimetres_ForAnInchProgram`, `RunAction_CarriesTheProgramUnitFactor` |
| `ArcResolution` 기본 10 = **한 바퀴당 10점(10각형)** | 기본값을 현 공차 0.01mm로 변경(스케일 독립). 계약 타입도 `int` → `double` | `DefaultArcResolution_KeepsAFullCircleRound`, `ArcResolution_AboveOne_IsInterpretedAsPointsPerRevolution` |
| 곡선을 **렌더러가 전개** → 워크 오프셋·회전·스케일이 선형 이동과 불일치(끝점 점프) | 전개를 에뮬레이터 안으로 옮겨 모든 점을 선형 이동과 같은 변환(`SetEndPosition`)으로 통과시킨다 | `Arc_FollowsTheActiveWorkOffset`, `Arc_KeepsEverySubdividedPointOnTheProgrammedRadius` |
| 뷰어 VM: `BoundingBox` **미대입**, 이동별 `ObservableCollection` 통지, Core와 **중복된 분류 로직** | `ToolpathGeometry` 불변 스냅샷 + `ViewerCamera` 기반으로 재작성. 파생 속성은 스냅샷 교체 시 1회만 통지 | `Render_ExposesRealBounds`, `Render_NotifiesOncePerSnapshotInsteadOfPerMove` |
| `IGCodeViewerConfig` **카메라 필드 미사용** | `SaveView`/`RestoreView` 커맨드가 9개 필드를 읽고 쓴다(+ `ViewerCamera.SetView(..., viewMode)`) | `SaveAndRestoreView_RoundTripsTheCameraThroughTheSettings` |
| — | 실기 프로그램(`test_gcode.nc`) 전체를 파싱·렌더하는 회귀 테스트 추가 | `Render_OnTheDebugFixture_ProducesACompleteToolpath` |

**테스트**: Core 310 / Integration 284(+1 skip) / E2E 15 전량 통과.

### 7.1 기존 결함 (선행 수정 권장)

| # | 항목 | 내용 |
|---|------|------|
| 1 | `IGCodeEmulator`가 **싱글턴** (`Core/Extensions/ServiceCollectionExtensions.cs:75`) | ✅ **해소** — `Transient` 로 전환하고 빌더가 빌드마다 새 인스턴스를 받는다. `GCodeEmulator`는 `_machinePos`·모달 상태를 가진 가변 객체라 백그라운드에서 파일 A를 에뮬레이션하는 동안 파일 B가 시작되면 상태가 섞인다 |
| 2 | `GCodeViewerViewModel.BoundingBox`가 **절대 대입되지 않음** | ✅ **해소** — 스냅샷 기반 재작성으로 `Bounds`가 실제 값을 돌려준다(`Render_ExposesRealBounds`) |
| 3 | `GCodeViewerViewModel`의 `ObservableCollection<ToolpathSegment>` 3종 | ✅ **해소** — 불변 `float[]` 스냅샷으로 교체. `ToolpathSegment` 타입은 삭제하고 `ToolpathMoveType`만 `ToolpathGeometry`로 옮겼다 |
| 4 | `IGCodeViewerConfig` 카메라 필드 미사용 | ✅ **해소** — VM의 `SaveView`/`RestoreView`가 9개 필드를 왕복하고, `IAppConfigService`로 디스크에 저장된다 |
| 5 | `GCodeEmulator.Run`의 **yield 필터 연산자 우선순위** | ✅ **해소** — 이동 명령 화이트리스트로 바꿔 `a && b \|\| c` 함정을 없앴다 |
| 6 | 레거시 `Renderer.AddCutMove`의 **동일 방향 병합 분기가 죽은 코드** (`Renderer.xaml.cs:1297-1340`) | 레거시 WPF 파일은 건드리지 않는다. 구현은 실효 동작(`MinDistance` 필터만)을 따랐다. 대용량 파일에서 세그먼트 수를 줄이려면 병합을 *제대로* 구현하되, 병합 구간이 여러 원행을 덮으므로 시작/끝 행 번호를 함께 저장해야 한다(진행 하이라이트 입자도가 거칠어지는 대가) |
| 7 | 파서의 **비모달 G·다중 G/M 워드** 처리 | ✅ **해소** — 뷰어가 아니라 파서 결함이라 §7.0에 조치 내역을 따로 정리했다 |

### 7.2 에뮬레이터 정확도 (뷰어 신뢰성 직결)

- ✅ **G20/G21**: `GCodeEmulator`가 단위를 추적하고 `UnitFactor`로 내보낸다. 기하 계층이 mm로 변환한다.
- ✅ **`ArcResolution` 의미**: `> 1`은 한 바퀴당 점 개수, `<= 1`은 현 공차(프로그램 단위). 기본값을 현 공차 0.01mm로 바꿨다.
- ✅ **좌표계 분리**: 프로그램 좌표계와 기계 좌표계를 따로 둔다 —
  `machine = R(회전,중심)·S(스케일)·program + 작업오프셋 + G92 + 공구장`. 미지정 축이 밀리지 않고,
  회전은 **G68이 지정한 중심**(지정하지 않으면 현재 위치) 기준, 스케일은 프로그램 원점 기준이며,
  곡선도 선형 이동과 같은 변환을 통과한다. `SetStartPosition` 도 실행 초기화에 지워지지 않는다.
- ✅ **워크 좌표계(G54~G59)**: 컨트롤러의 `$#` 값을 `WorkOffsetSource` 로 받아 기하 생성 시
  에뮬레이터에 넘긴다. `G55` 같은 좌표계 선택은 공구를 움직이지 않고 위치를 다시 표현한다.
- ✅ **G68 회전 중심**: `G68 X.. Y.. R..` 의 X/Y 를 중심으로 읽는다(§7.4). 워드가 없는 축은 현재
  프로그램 위치를 쓰므로 `G68 R..` 만 있는 블록은 공구 자리에서 돈다(Haas/FANUC 규약). G69·G50·
  실행 초기화가 중심까지 지운다.
- ✅ **G68 회전 평면**: 회전은 `G68` 을 읽는 시점의 평면(G17 XY / G18 XZ / G19 YZ)에서 돈다(§7.6).
  평면의 두 축을 `(Axis0, Axis1)` 순서로 돌리는 = 평면 법선 기준 오른손 회전이라, XY 에서 쓰던
  규약이 그대로 일반화된다.
- ✅ **작업 영역(envelope) 표시**: `MachineModelUpdater` 가 `$130~$132` travel 을 한 번 읽어
  `IMachineState.MaxTravel` 에 넣고, 뷰어가 Grbl 원점 규약(X/Y `[0,travel]`, Z `[-travel,0]`)의
  상자로 만들어 점선으로 그린다(`ShowWorkEnvelope`).
- ✅ **G54~G59 이외 좌표계**: G54~G59 는 컨트롤러가 보고한 오프셋에서 읽고, G28/G30 은
  `WorkOffsetSource` 가, G92 는 `IMachineState.SetG92Offset` 이 받는다(§7.4). `#5161`/`#5181`/`#5211`
  이 실제 값을 돌려주고, 컨트롤러가 적용 중인 G92 는 **툴패스 배치에도 심는다**(§7.6).
  **남은 것**: 없음 — G59.1~G59.3 도 컨트롤러가 보고하면 그 시스템으로 그린다(2026-10-09,
  `docs/project-status.md` §3.14). 오프셋 패널은 G54~G59 만 다룬다: 실측으로 컨트롤러가 그 여섯만
  저장·보고한다(같은 절의 근거).
- ✅ **기계 위치**: `MachineModelUpdater` 가 상태 보고를 기계 모델로 옮기므로 `IMachine` 뷰의
  `#5001` 계열이 실제 기계 위치를 돌려준다. 공구 표시도 같은 모델을 쓴다.
- ✅ **대용량 드로잉**: 실측(50,001 세그먼트, 1200×900, Debug) 결과 전체 프레임 **100.2 ms**,
  이동 중 프레임(스트라이드) **6.4 ms** 였다. 카메라가 움직이는 동안에는 8,000 세그먼트 예산으로
  스트라이드를 적용하고(`ToolpathProjector.StrideFor`), 멈추면 캔버스가 전체 경로를 다시 그린다.
  세그먼트당 그리는 비용 자체를 줄이는 Skia 배치(`ISkiaSharpApiLeaseFeature`)는 새 의존성과
  두 개의 렌더 경로를 만든다 — 위 수치로는 필요하지 않아 넣지 않았다. **배치 경로 도입 여부는
  열어 둔 질문 2번에서 사용자가 "실제로 느려지면 그때"로 결정했다(§7.3-2).**
- ✅ **G18/G19 평면 아크**: 이미 정확했다 — 중심은 평면의 두 축 워드(I/J/K 를 평면 축으로 사상),
  평면 밖 축은 나선으로 보간한다. 회귀 테스트로 고정했고, 그 과정에서 **`R` 워드 아크가 전 평면에서
  한 번도 성립하지 않던 결함**을 찾아 함께 고쳤다(§7.4).
  **남은 것**: G65 매크로, O-word 흐름 제어는 여전히 단순 처리다(§3.4). `M30 M9`처럼 흐름 제어와
  다른 M 워드가 겹치는 블록은 이제 정확히 판정한다(`ProgramEnd`).
- ✅ 레거시 `RefreshView`의 `Mode2DYZ` 카메라 버그는 구현하지 않았다(올바른 YZ 뷰를 넣었다).

### 7.3 열어 둘 질문

1. **가공물 형상 시뮬레이션(재료 제거)** 이 요구사항인가? ④로는 불가하다. 필요하면 그때 ③(Windows 외 포함)이나 ①(Windows 한정)을 `IToolpathRenderer` 뒤에 추가한다 — 3D 셰이딩과 클리핑 평면 시뮬레이션이 필요한 순간이 그 전환점이다.
2. **대상 프로그램 규모의 상한**은? — **닫음(2026-10-04, 사용자 결정)**: 실사용 상한을 지금 확정할 수 없으므로 **현재 상태로 둔다**. 실측에서 5만 세그먼트가 전체 프레임 100.2 ms / 이동 중 6.4 ms 였고, 드래그 상한은 스트라이드로 확보했다. 배치 경로(`ISkiaSharpApiLeaseFeature`)는 새 의존성과 두 번째 렌더 경로를 만드는 값비싼 변경이므로 **실제로 느려진 사례가 나오면 그때 추가**한다 — 그 판단 기준은 위 수치다(§4.5).
3. **Windows 이외 플랫폼이 실제 배포 대상**인가? Windows 전용이 확정이라면 후보 ①의 매력이 크게 올라간다(단, headless E2E 검증 상실은 여전한 비용).

### 7.4 잔여 정확도 항목 조치 (2026-10-04)

§7.2에서 "코드로 고칠 수 있는" 것으로 남겨 둔 항목을 조치했다.

| 항목 | 이전 | 조치 | 고정한 테스트 |
|------|------|------|---------------|
| G68 회전 중심 | `G68 X.. Y.. R..` 의 X/Y 중심을 무시하고 **항상 프로그램 원점** 기준으로 회전(이식 원본인 레거시 뷰어도 같았다) | 중심을 X/Y 워드에서 읽는다. 워드가 없는 축은 현재 프로그램 위치를 쓰므로(`G68 R..` → 공구 자리) Haas/FANUC 규약과 같다. 중심은 프로그램 좌표이고 G51 스케일과 함께 변환된다. G69·G50·실행 초기화가 중심까지 지운다 | `Rotation_IsAboutTheCentreG68Names`, `Rotation_WithoutACentre_IsAboutTheCurrentPosition`, `RotationCentre_IsDroppedByG69`, `RotationCentre_IsInProgramCoordinates` |
| **`R` 워드 아크 (전 평면)** | `GCArc.IsRadiusMode` 가 I/J/K **값**의 `NaN` 을 검사했는데 토크나이저는 없는 워드를 `0` 으로 채운다 → R 형식이 **한 번도 성립하지 않았다**. `G3 X50 Y10 R5` 는 중심 `(0,0)`·반지름 5의 **원 한 바퀴**로 전개되고 끝점으로 튀는 선이 붙었다 | 블록이 실제로 가진 워드(`IjkFlags == None`)로 판정한다. 반지름으로 호를 만들 수 없는 블록(현 > 지름)은 NaN 대신 시작점 중심·반지름 0으로 퇴화시켜 끝점까지 직선으로 그린다 | `Arc_WithARadiusWord_StaysOnTheProgrammedRadius`, `Arc_WithARadiusWord_InTheXZPlane_StaysOnTheProgrammedRadius`, `Arc_WithAnImpossibleRadius_DoesNotPoisonTheToolpath` |
| G18/G19 평면 아크 | §3.4에 "단순 처리"로 남아 있었다 | 조사 결과 **이미 정확했다** — 중심은 평면의 두 축 워드(I/J/K 를 `Plane.Axis0/Axis1` 로 사상), 평면 밖 축은 나선으로 보간한다. 회귀 테스트로 고정만 했다 | `Arc_InTheXZPlane_StaysOnTheProgrammedRadius`, `Arc_InTheYZPlane_StaysOnTheProgrammedRadius`, `Arc_InTheXZPlane_InterpolatesTheOutOfPlaneAxis` |
| G28/G30/G92 publish | `$#` 응답이 G28/G30/G92 를 버려 `#5161`/`#5181`/`#5211` 이 항상 0이었고 `G92Active` 도 거짓이었다 | `WorkOffsetSource` 가 G28/G30 을 보관하고(`GetPredefinedPosition`), 오프셋 패널이 G92 를 `IMachineState.SetG92Offset` 으로 publish 한다 | `GetPredefinedPositions_ReadTheOffsetsTheControllerReported`, `GetG92Offset_ReadsTheMachineModel`, `ParseOffsets_PublishesThePredefinedPositionsAndTheG92Offset` |

**실측** (2026-10-04, Debug, 워킹 트리):

| 검증 | 결과 |
|------|------|
| `dotnet build GrblPilot.slnx` | 경고 0 · 오류 0 |
| `dotnet test GrblPilot.Core.Tests` | **384 통과** (신규 12) |
| `dotnet test GrblPilot.IntegrationTests` | **298 통과 + 1 skip** (신규 1) |
| `dotnet test GrblPilot.E2ETests` | **23 통과**(최종 실행). 같은 트리에서 간헐적으로 1건 실패 — §7.5의 기존 결함 |
| 실기(앱 + GrblSimulator:2324) | 시작 → 자동 연결 → `test_gcode.nc` 126행 로드 → 상태 보고 폴링 지속 |
| 실렌더 프레임 대조 | E2E 실패 번들의 `screen.png` 를 같은 영역으로 크롭·확대: 수정 전은 원점 주위에 반지름 5/10/15 원이 겹치고 끝점으로 튀는 선이 섞인 뒤엉킨 형상, 수정 후는 의도한 형상(면가공 사각형 + 코너 라운드 포켓 + 안쪽 사각형 + 나선)이 구분되어 보인다 |

**남긴 것**

- ~~G68 은 XY 회전만 모델링한다~~ — **닫음**: 회전 평면을 G68 시점에 잡아 일반화했다(§7.6).
- ~~컨트롤러에 이미 걸린 G92 를 툴패스 배치에 심지 않는다~~ — **닫음**: `IGCodeEmulator.SetG92Offset`
  + 기하 빌더 배선으로 닫았다(§7.6).
- ~~G59.1~G59.3 좌표계는 컨트롤러가 `$#` 로 보고해도 0으로 본다~~ — **닫음(2026-10-09)**: 해석 계층이
  아홉 시스템을 같은 번호로 다룬다(`docs/project-status.md` §3.14).
- ~~G65 매크로와 O-word 흐름 제어는 여전히 단순 처리다(§3.4)~~ — **닫음(2026-10-09)**:
  `GCodeProgramCompiler` 가 프로그램을 실행 순서로 전개하고, G65는 인자를 지역 파라미터로 넘긴다
  (같은 절). 확장하지 않는 흐름 낱말(DO/END, GOTO, …)은 이슈로 보고한다.

### 7.5 E2E 간헐 실패 — 원인 규명과 조치 (2026-10-04)

`GrblPilot.E2ETests` 의
`ToolChangeE2ETests.CycleStartWhileTheSettingsHandshakeRuns_ParksTheJob_AndTheAppKeepsReceiving`
가 간헐적으로 실패했다(변경 트리 전체 실행 4회 중 2회, 27건 스위트에서 2회 연속). 실패 지점은
`E2EInput.WaitFor(() => session.Job.State == JobState.AwaitingToolChange, 10초)` 였다.

**원인은 시뮬레이터였다** — 앱이 아니라, 그리고 스레드 타이밍도 아니었다.

| 단계 | 근거 |
|------|------|
| 앱은 정상이었다 | 시나리오에 프로브를 넣어 세어 보니 앱은 **10초 동안 상태 보고 38건을 정상 수신**했고, 그중 **`Tool` 은 0건, 전부 `Idle`** 이었다. 즉 파킹된 컨트롤러가 `Idle` 을 보고했다 |
| 시뮬레이터도 `?` 에 답하고 있었다 | `LogCapture` 가 연속 동일 로그를 `(x34)` 로 접어 기록한다. 그 x34 는 "7.5초 동안 아무것도 없다가 몰려 왔다"가 아니라 "그 사이에도 계속 도착했다"는 뜻이다 |
| 파킹 감지 경로 | `JobRunner.OnStatusReport` 는 **`report.State == Tool` 일 때만** `AwaitingToolChange` 로 간다. 시뮬레이터가 `Idle` 을 보고하는 동안에는 영영 도달할 수 없다 |
| 근본 원인 | `MovePlanner.PumpAsync` 가 이동을 끝내면 **무조건** `SetState(Idle)` 을 호출했다. 이동의 `ok` 는 planner 가 받아들일 때 나가므로(§6.2) `T1 M6` 는 **직전 이동이 아직 도는 동안** 해석되고, 그 이동이 끝나는 순간 M6 이 세운 `Tool` 이 `Idle` 로 덮였다. 겹치는지 여부에 따라 결과가 달라져 간헐적이었고, 시뮬레이터 자체 테스트는 이동 없이 M6 만 보내서 이 창을 재현하지 못했다 |

**조치**: pump(이동 종료)와 `Run` 진입 모두 **공구 교체 대기 중에는 상태를 건드리지 않는다**.
회귀 테스트는 이동 중에 M6 를 넣고 이동이 끝난 뒤 상태를 묻는다
(`GrblSessionIntegrationTests.ManualToolChange_WhileThePreviousMoveIsStillRunning_KeepsTheToolState`).

**실측**: 수정 후 E2E **27/27 을 4회 연속** 통과(수정 전에는 같은 조건에서 2/3~2/2 실패).
프로브는 진단용이었으므로 제거했다.

### 7.6 잔여 항목 두 번째 묶음 (2026-10-04)

§7.4에 남긴 것 중 코드로 닫을 수 있는 것과, 재검증에서 새로 드러난 "설정만 있고 동작이 없는" 항목을
조치했다.

| 항목 | 이전 | 조치 | 고정한 테스트 |
|------|------|------|---------------|
| 컨트롤러가 적용 중인 **G92 가 툴패스에 반영되지 않음** | G32/G54~G59 만 알고 있어서, 작업자가 G92 로 축을 영점한 뒤 돌린 프로그램을 원래 자리에 그렸다 | `IGCodeEmulator.SetG92Offset` 이 프로그램 시작 시점의 G92 를 받아 실행 초기화에도 살아남게 하고(공구는 움직이지 않는다), 기하 빌더가 `IMachineState.GetG92Offset()` 을 심는다 | `AnActiveG92Offset_ShiftsTheWholeProgram`, `AG92BlockInTheProgram_ReplacesTheOffsetTheMachineAlreadyHad`, `G92Point1_ClearsTheOffsetTheMachineHad`, `AnActiveG92Offset_PlacesTheProgramWhereTheMachineWillCutIt` |
| `G92.1` 이 프로그램 좌표를 다시 계산하지 않음 | 오프셋을 지운 뒤에도 프로그램 좌표가 옛 값으로 남아, 블록이 언급하지 않은 축이 다음 이동에서 튀었다 | `UpdateProgramPosition()` 으로 공구를 움직이지 않고 좌표만 다시 표현(좌표계 선택과 같은 방식) | `CancellingG92_DoesNotMoveTheUntouchedAxes` |
| **`ShowCoordinateSystem`·`ShowViewCube` 가 죽은 설정** | 설정 패널에 있고 값도 저장되지만 아무 렌더러도 읽지 않아 두 토글이 아무 일도 하지 않았다 | Core `ViewCube`(카메라 방향 → 화면 방향·큐브 꼭짓점·면 꼭짓점·클릭→뷰 매핑) + 데코 렌더러가 오른쪽 아래 축 삼각대·오른쪽 위 큐브를 그리고, 캔버스가 큐브 클릭을 뷰 요청으로 넘긴다(가운데=자유 시점, 면=그 면이 뜻하는 뷰). 큐브의 여섯 면은 각 축의 글자를 쓴다 | `ViewCubeTests`(16), `CoordinateSystem_IsDrawnOnlyWhenItIsAskedFor`, `ViewCube_IsDrawnOnlyWhenItIsAskedFor`, `ViewCube_FollowsTheCameraOrientation`, `ClickingTheViewCube_AsksForTheViewThatSideStandsFor` |
| **G68 이 G17/G18/G19 평면과 무관하게 XY 에서만 회전** | 평면에서 도는 프로그램이 다른 방향으로 그려졌다 | 회전 평면을 `G68` 시점에 잡아 두고 평면의 두 축을 `(Axis0, Axis1)` 순서로 회전 = 평면 법선 기준 오른손 회전 | `Rotation_InTheXZPlane_TurnsThatPlaneInstead`, `Rotation_InTheYZPlane_TurnsThatPlaneInstead`, `Rotation_KeepsTurningInItsOwnPlane_WhenThePlaneChangesAfterwards` |

**실측** (2026-10-04, Debug): 빌드 경고 0 · Core **408** · Integration **298(+1 skip)** ·
E2E **27/27 통과**(최종 실행 — 같은 트리에서 §7.5의 간헐 1건이 나온 적이 있다).

두 위젯은 픽셀 차이 테스트만으로는 부족했다: 렌더 결과를 **눈으로** 확인해 두 결함을 더 찾았다
(면 꼭짓점 4개를 잘못 골라 +X 면이 -Z 면으로 그려지던 문제, +X/+Y/+Z 에만 라벨을 붙여 궤도
회전 시 보이는 세 면 중 하나만 글자가 있던 문제). 둘 다 고치고 `ViewCube.FaceCorners` 를 Core 로
옮겨 단위 테스트로 고정했다 — "그려지는가"가 아니라 "제대로 그려지는가"를 묻는 테스트다.

---

## 8. 참고 자료

**저장소 내부**
- `CNC GCodeViewer/CNC GCodeViewer/Renderer.xaml(.cs)` — 레거시 뷰어(기능 명세 원본)
- `GrblPilot.Core/GCode/Viewer/` — 파서·에뮬레이터·기하·카메라·투영(구현 본체)
- `GrblPilot.Avalonia.App/Controls/ToolpathCanvas.cs`, `Rendering/` — 뷰포트 컨트롤과 그리기
- `docs/project-status.md` §3.4(파서 수정 이력), §3.6(결함 조치·뷰어 연결)
- `GrblPilot.E2ETests/Scenarios/ViewerE2ETests.cs` — 실픽셀로 확인하는 뷰어 시나리오
- `GrblPilot.E2ETests/TestAppBuilder.cs` — `UseSkia()` + `UseHeadlessDrawing = false`

**외부**
- [HelixToolkit.Avalonia.SharpDX (NuGet)](https://www.nuget.org/packages/HelixToolkit.Avalonia.SharpDX/) · [Getting Started (DirectX on Windows)](https://helix-toolkit.github.io/helix-toolkit/articles/intro.html) · [Issue #2318 (Windows 한정 확인)](https://github.com/helix-toolkit/helix-toolkit/issues/2318)
- [HelixToolkit.Nex.Avalonia (NuGet)](https://www.nuget.org/packages/HelixToolkit.Nex.Avalonia/) · [HelixToolkit Nex API](https://helix-toolkit.github.io/helix-toolkit-nex/api/HelixToolkit.Nex.Avalonia.html)
- [Avalonia discussion #14151 — 커스텀 GPU 렌더링 경로](https://github.com/AvaloniaUI/Avalonia/discussions/14151) · [#18281 — `OpenGlControlBase`/`MakeCurrent` 제약](https://github.com/AvaloniaUI/Avalonia/discussions/18281) · [#18655 — GL 백엔드 선택과 Vulkan interop 방향](https://github.com/AvaloniaUI/Avalonia/discussions/18655)
- [kekekeks/Avalonia-Silk.NET-Example](https://github.com/kekekeks/Avalonia-Silk.NET-Example) — Silk.NET 경로의 표준 참조 구현
- [Veldrid issue #435 — Avalonia 패널 임베딩 난점](https://github.com/veldrid/veldrid/issues/435) · [AvaloniaRender (임베디드 창 방식)](https://explore.market.dev/ecosystems/avalonia/projects/avaloniarender)
- [OrcaSlicer GCode Viewer 아키텍처](https://deepwiki.com/SoftFever/OrcaSlicer/3.3-gcode-viewer-and-preview) — 정점 버퍼·기능별 색·순차 애니메이션 설계 참고
- [Michael-F-Bryan/gcodes (MIT)](https://github.com/Michael-F-Bryan/gcodes) — 재사용 가능한 .NET 파서(이미 상위 호환 보유)

---

*작성: 2026-10-04 · 갱신: 2026-10-04(단계 1~7 구현 및 구현 중 발견한 결함 조치 §7.0, 잔여 정확도 항목 조치 §7.4·§7.6 반영).
채택안은 4번(Avalonia/Skia 2D 투영)이고 뷰어는 앱에 연결됐다. 남은 항목은 §7.2의 미조치 항목(G65/O-word, G59.1~3)과 §7.3.*
