# 밀링 — 설계 계약

## 1. 상태

- **한 화면 CAM**이다. 8단계 대화 콘솔(단계 띠·질문·답판·키패드)은 폐기됐다 — 무엇을 왜 바꿨는지는 git 이력에 있다.
- 현행(As-Is):
  - Core `GrblPilot.Core/Milling/` — 6작업 생성기(`MillingProgramGenerator`, 다중 작업·공구 교체 `M0`), 누적 미리보기(`MillingPreviewBuilder`), 추천(`MillingAdvisor`·`MillingLibrary`), 안전 게이트(`MillingSafety`), 해설(`MillingNarrator`), 공중 주행 프로그램(`MillingAirRun` — `Program`·`Box`·`Refusals`·`ReturnProgram`), 잡 모델(`MillingJob`·`MillingOperationSpec`·`MillingParameters`).
  - UI `GrblPilot.UI/Features/Milling/` — `MillingViewModel`(화면 상태·추천 적용·작업 목록·적재), `MillingSetup`(잡 조립: 소재·공구·재질·작업), `MillingRun`(게이트·공중 주행·일시정지/정지), `MillingMachine`(머신 어댑터: travel·작업 원점·잡 러너), `MillingSpeech`(주행 문구), `MillingJobEntry`(목록 한 줄), `MillingRunState`, `MillingFieldViewModel`(도면 치수 상자).
  - App `GrblPilot.App/Features/Milling/` — `MillingWizardView`(한 장: 머리말 + 세 열 배치), 그 열을 채우는 `MillingSetupPanel`(작업·소재·재질·공구)·`MillingCutPanel`(도면·가공 설정·단계별 설명)·`MillingJobPanel`(누적 그림·작업 목록)·`MillingRunPanel`(안전 점검·실행·G코드), 공용 양식 `MillingStyles.xaml`, 그림 `MillingDrawingPanel`·`MillingJobPreviewPanel`·`MillingProfileView`·`MillingRenderer`·`MillingIcons`. `GrblPilot.App/Services/MillingFeeds.cs` 가 `Milling:Feeds` 를 읽는다.
- 밀링 탭은 **한 화면**이다(`shell.tab.milling` → `milling.view`). 서브 탭은 없다.
- 운용자용 한 장 절차는 [운용자 한 장 절차](../../docs/milling-operator-one-page.md).
- 실기 계약(주소·공중 주행·운용자 입회)은 [실기 grblHAL](./real-machine.md)을 따른다.

## 2. 운용자와 성공 조건

| 항목 | 값 |
|------|-----|
| 운용자 | 70대, 수동 밀링 임가공, CNC 무경험 |
| 조작 환경 | 산업용 터치 패널 — 마우스·키보드를 전제하지 않는다(숫자는 도면 상자와 설정 상자에 넣는다) |
| 교육 | 1회 10분: 전원·비상정지·원점·공중 주행·첫 면치기 |
| 성공 | 소재 물리기 → 원점 → 면 → 포켓 → 구멍 → 적재를 **G코드 없이** 혼자 마친다 |
| 실패로 보는 것 | 숫자를 몰라 멈춤 · 원점 없이 시작 · 공구·소재 충돌 · 화면이 G코드를 요구함 |

## 3. 원칙

1. **한 화면이 화면이다** — 소재·재질·공구·작업·숫자·그림·목록·실행이 한 장에 있고, 채우는 순서를 강제하지 않는다. 단계 띠·질문·답판을 두지 않는다.
2. **추천은 버튼 하나** — `추천값`이 재질·공구에 맞는 회전·이송·한 번 깊이·줄 간격을 숫자에 바로 넣고, 그 근거를 운용자 문장으로 되읽는다(`MillingNarrator.ReadBack`). `더 천천히`는 70%로 줄인다.
3. **움직이기 전에 막고 말한다** — 게이트(`MillingSafety`)가 막는 것을 화면의 `안전 점검`에 문장으로 세우고, 막힌 버튼은 눌리지 않는다.
4. **공중 주행이 적재의 조건** — 소재 위에서 한 번 돈 작업만 `작업에 불러오기`가 열린다. 작업을 고치면 그 주행은 무효가 된다.
5. **되돌리기와 고치기는 목록에서** — 쌓인 작업은 줄마다 `빼기`, 목록 전체는 `비우기`로 되돌린다. 순서는 `↑`/`↓`로 운용자가 정하고(화면이 정렬하지 않는다), `고치기`는 그 작업을 도면으로 되불러 같은 버튼(`고친 것 저장`)으로 제자리에 덮어쓰며, `숫자`는 깊이·한 번 절입·이송을 목록 안에서 고친다. 앞 단계를 고치면 그 뒤 확인(공중 주행)이 무효가 되고 화면이 그 사실을 말한다.
6. **CNC 말을 숨긴다** — 화면에는 원점·이송·회전수·깊이만. G코드는 읽기 전용 상자에 있다.
7. **적재가 실행이 아니다** — 프로그램은 `IJobRunner.LoadProgram`으로 작업에 올라가고, 실행은 메인 화면의 사이클 시작 하나뿐이다.

## 4. 화면 — 세 열

```
┌ 작업 ┐ ┌───────────── 미리보기 ─────────────┐ ┌────────── 실행 ──────────┐
│ 작업  │ │  도면(현재 작업)  +  가공 설정      │ │ 안전 점검(막는 문장)      │
│ 소재  │ │  ─ 치수 상자       ─ 추천값/더 천천히│ │ [공중 주행][일시정지][계속]│
│ 재질  │ │  ─ 작업 추가/한 번 더/비우기        │ │ [정지]  진행 · 스핀들 확인 │
│ 공구  │ │  단계별 설명(깊이 레벨)             │ ├────────── G코드 ─────────┤
│       │ ├───────────── 작업 목록 ───────────┤ │ 요약 · 프로그램(읽기 전용) │
│       │ │  누적 그림 · 한 줄 요약 · 줄마다 빼기│ │ [작업에 불러오기] · 상태   │
└───────┘ └────────────────────────────────────┘ └──────────────────────────┘
```

- 작업을 고르면 그 작업의 기본 치수가 소재에서 다시 잡힌다(`MillingSetup.Defaults`). 도면의 치수 상자는 Enter·포커스 이탈에서만 커밋한다(`CommitOnEnter`).
- `작업 추가`는 지금 숫자로 만든 `MillingOperationSpec`을 잡에 넣는다. `한 번 더`는 마지막 작업을 한 번 더, `비우기`는 목록 전체.
- 목록 한 줄은 `↑`/`↓`(한 칸 앞·뒤로) · `고치기`(도면으로 되불러 수정 — 그동안 `작업 추가` 자리가 `고친 것 저장`이 되고 `그만두기`가 선다) · `숫자`(깊이·한 번 절입·이송을 줄 안에서) · `빼기` 다섯 버튼을 진다. 첫 줄의 `↑`, 마지막 줄의 `↓`는 죽어 있다.
  - **`숫자`가 다루는 것은 그 셋뿐**(2026-11-14 사용자 결정) — 폭·높이·지름은 도면을 보며 정하는 값이라 `고치기`로 옮겨 고친다. 세 줄을 더 넣으면 줄 높이가 도면 카드보다 커져 목록이 한눈에 들어오지 않는다.
- 왼쪽 열은 1920×1080 에서 재질·공구까지 스크롤 없이 들어간다(작업 타일 2열·소재 세 칸 한 줄·재질/공구 칩) — `TheSetupColumn_FitsWithoutAScroll_At1920x1080` 이 고정한다.
- 누적 그림(`MillingJobPreviewPanel`)은 잡의 모든 작업을 한 소재 위에 겹쳐 그린다 — 앞 작업 결과 위에 다음 작업이 얹힌다(`MillingPreview.Features`).
- 안전 점검의 목록은 **다음 동작**의 것이다: 공중 주행 전에는 공중 주행 게이트, 주행 뒤에는 적재 게이트(스핀들 확인 포함).
- 진행 표시는 공중 주행의 줄 수(`공중 주행 n/m`)이고, 문구는 `MillingSpeech`가 진다.

## 5. 안전 게이트

모든 게이트는 Core(`MillingSafety`)가 판정하고, 막힌 버튼은 보내지 않는다. 문구는 `MillingNarrator.Explain`(무엇이 일어났는지 + 무엇을 하면 되는지)이다.

| 게이트 | 막는 조건 | 화면의 말(요지) | 푸는 길 |
|--------|-----------|-----------------|---------|
| G1 원점 | X/Y/Z 중 하나라도 미설정 | "원점이 아직 없습니다 — X. 메인 화면의 '0으로'로 원점을 잡으세요." | 메인 화면 DRO |
| G2 행정 | 프로그램 상자 + 여유 5mm가 `$130`–`$132` 밖 | "X가 기계 행정을 12mm 넘습니다…" | 소재 이동·치수 수정 |
| G3 공구 높이 | 시작 위치 Z가 소재 윗면보다 아래 | "공구가 소재보다 3mm 아래에 있습니다…" | Z 올리기 |
| G4 공중 주행 | 이 작업의 공중 주행 미완료(적재 단계) | "이 작업은 아직 공중 주행하지 않았습니다…" | `공중 주행` |
| G5 스핀들 | 수동 설정인데 확인 미표시 / 프로그램 설정인데 회전 명령 없음 | "스핀들을 켜고 …에 표시하세요." | 확인 체크 |
| G6 공구 교체 | 화면의 공구와 잡의 첫 작업 공구가 다름 | "지금 꽂힌 공구가 작업의 공구와 다릅니다…" | 공구·지름 맞추기 |
| G7 링크 | 10초 침묵 / ack 30초 초과 | 기존 감시 계약(상태줄·`Error`) | 재접속 |
| G8 Z0 의심 | Z0가 행정 밖 | "Z0가 기계 범위를 …mm 벗어납니다…" | 원점 재설정 |

- **원점은 컨트롤러가 아는 값이다** — `MillingMachine.WorkZero` = `MPos − WPos`(Z는 크기). 화면은 버튼 기록을 따로 들지 않으므로 앱을 다시 켜도 같은 원점을 읽는다. 축 오프셋이 0이면 그 축은 미설정으로 본다.
- 공중 주행은 `MillingAirRun.Program(job, generator, height)`(모든 Z를 `깊이 + Milling:AirRunHeight`만큼 들어올리고 `M3/M5` 없음)을 `IJobRunner`로 보낸다. 보내기 전 `MillingAirRun.Refusals`가 상자 밖 이동·다른 축·`G53`·`G28/G30`·`G91`·스핀들/쿨런트 명령을 거부한다.
- 앱의 일반 조그에는 실기 시험용 ±5mm 가드를 걸지 않는다.

## 6. 추천값 — 디팩토(잠정)

재질·공구 → 회전수·이송·내려꽂기·한 번 깊이·줄 간격. 책값의 60–70%로 보수적으로 시작한다.

| 재질 | 6mm 엔드밀 회전 | 이송 (mm/min) | 내려꽂기 | 한 번 깊이 | 줄 간격 |
|------|-----------------|---------------|----------|------------|---------|
| 알루미늄 | 8,000 | 300 | 100 | 0.5 mm | 45% |
| 목재 | 12,000 | 800 | 250 | 1.5 mm | 50% |
| MDF | 12,000 | 700 | 200 | 1.0 mm | 45% |
| 아크릴 | 10,000 | 500 | 150 | 0.8 mm | 40% |
| 황동 | 6,000 | 200 | 80 | 0.3 mm | 40% |

- 조정 경로: ① `appsettings.json` 의 `Milling:Feeds` 표 ② 화면의 `더 천천히` ③ 재질·공구 추가.
  - `Milling:Feeds` 는 재질 한 줄씩(`Material`·`SpindleRpm`·`FeedRate`·`PlungeFeedRate`·`StepDown`·`StepOverPercent`·`ToolDiameter`)이고, `GrblPilot.App/Services/MillingFeeds.cs` 가 출고 표(`MillingLibrary.Shipped`) 위에 덮어쓴다 — 파일이 빠뜨린 재질은 출고 행 그대로, 0 이하 값은 무시, 옆 이동은 100% 로 당긴다. 화면이 모르는 재질 이름은 버린다.
  - **앱 안에 표 편집 화면을 두지 않는다**(2026-11-14 사용자 결정) — `appsettings.json` 이 유일한 조정 자리이고, 그 배포·값은 `Tests/GrblPilot.UITests/Services/AppSettingsTests` 가 고정한다. 공통규칙 §10-4 의 ③(화면 옵션)은 이 값에 두지 않는다.
- 스핀들: `Milling:SpindleControl` = `Manual`(기본) | `Program`.
  - `Manual` — 프로그램에 `M3/M5`를 넣지 않는다(`SpindleRpm = 0`). 회전수는 안내값이고, 화면은 "스핀들을 켜고 확인했습니다"를 받는다.
  - `Program` — `M3`/`M5`를 넣고 실행 전 회전 상태를 확인한다.
- 공중 주행: `Milling:AirRunHeight` 기본 10mm.
- 좌표 약속: **X0 Y0 = 소재 왼쪽 앞 모서리, Z0 = 소재 윗면**, 모든 절삭은 −Z.

## 7. 한 셋업 다중 작업

- `MillingJob` = 소재 + 순서 있는 `MillingOperationSpec` 목록 + 작업별 공구 + `SafeZ`.
- 한 프로그램으로 만든다. 작업 사이에는 안전 높이로 물러나고, 공구가 바뀌면 `M0`에서 서서 공구 교체를 기다린 뒤 잇는다.
- 미리보기는 누적이다 — 앞 작업의 결과 위에 다음 작업이 얹히고, 지금 작업의 길만 강조한다.
- 작업을 더할 때 검사한다: 같은 원점 · 공구가 들어감 · 행정 안 · 총 깊이 < 소재 두께 · 순서.
- 프로그램 이름: `밀링 마법사 · 면치기 → 사각 포켓 → 드릴`.

## 8. 코드 지도

| 자리 | 지금 (As-Is) | 남은 것 |
|------|--------------|---------|
| 생성기·미리보기 | `Core/Milling/MillingProgramGenerator`(다중 작업·공구 교체 `M0`)·`MillingPreviewBuilder`(누적) | — |
| 추천·안전·해설 | `MillingAdvisor`·`MillingSafety`·`MillingNarrator`·`MillingLibrary` | 설정 파일 `Milling:Feeds` 표(§6 잠정값) |
| 공중 주행 | `Core/Milling/MillingAirRun`(§5) | — |
| 화면 상태 | `MillingViewModel` — `[RelayCommand]` `Recommend`/`Slower`/`AddOperation`(도면의 것이 하나면 덮어쓴다)/`CancelEdit`/`RepeatOperation`/`MoveOperationUp`/`MoveOperationDown`/`EditOperation`(도면으로 되부름)/`EditRow`/`ApplyInline`/`CancelInline`/`RemoveOperation`/`ClearJob`/`StartAirRun`/`PauseRun`/`ResumeRun`/`StopRun`/`LoadIntoJob`. 추천을 적용한 뒤 숫자를 고치면 추천 문장이 retire 된다(`HasAdvice`) | — |
| 잡 조립 | `MillingSetup` — `SetStock`/`SetTool`/`SetMaterial`/`Add`/`Repeat`/`Move`/`ReplaceAt`/`Retune`/`RemoveAt`/`Clear`/`Defaults`/`Slower` | — |
| 주행·게이트 | `MillingRun` — `Check(phase)`·`Explain(phase)`·`TryStartAirRun(job, name)`·`PauseAsync`/`ResumeAsync`/`StopAsync`·`Finished` | — |
| 머신 어댑터 | `MillingMachine` — `Travel`·`Current`·`WorkZero`·`Origin`·`RunAsync`·`Pause`/`Resume`/`Stop`·`LineCompleted` | — |
| 터치 화면 | `MillingWizardView.xaml`(머리말 + 세 열 배치 — `milling.setup.scroll`·`milling.center.scroll`) + `MillingSetupPanel`·`MillingCutPanel`·`MillingJobPanel`·`MillingRunPanel`·`MillingStyles`. AutomationId 는 `milling.*` | — |
| 시험 | 단위(추천·안전·작업·해설·공중 주행) + `Tests/GrblPilot.IntegrationTests/ViewModel/MillingViewModelTests`(실제 프로토콜·잡 러너로 잡 조립·게이트·공중 주행·적재·일시정지/정지) + `Tests/GrblPilot.UITests/Scenarios/MillingWizardUiTests`(화면 전수·조작·공중 주행 → 적재) + `Tests/GrblPilot.RealMachineTests/MillingAirRunRealMachineTests`(실기 공중 주행 — 두 번째 게이트) | — |

- 프로그램 전송 경로는 `IJobRunner.LoadProgram` 하나만 둔다. 화면이 직접 스트리밍하지 않는다.
- 지역화: 화면 문구는 `Strings.ko-KR.xaml`·`Strings.en-US.xaml` 같은 키로 넣는다. 주행 문구(`MillingSpeech`)와 해설(`MillingNarrator`)은 코드와 함께 간다.

## 9. 검증

```powershell
dotnet build GrblPilot.slnx
dotnet test Tests/GrblPilot.UnitTests --filter "FullyQualifiedName~Milling"
dotnet test Tests/GrblPilot.IntegrationTests --filter "FullyQualifiedName~Milling"
dotnet test Tests/GrblPilot.UITests --filter "FullyQualifiedName~Milling"

# 실기 공중 주행 — 소재·공구를 빼고, 헤드를 +X/+Y/+Z 로 40mm 이상 남겨 두고, 운용자가 비상정지 앞에 선 뒤
$env:GRBLPILOT_REAL_MACHINE = "1"
$env:GRBLPILOT_REAL_AIRRUN = "1"
dotnet test Tests/GrblPilot.RealMachineTests --filter "FullyQualifiedName~MillingAirRun" `
  --logger "console;verbosity=detailed"
```

- UI: in-process 시뮬레이터에서 원점을 잡고 → 작업을 추가 → 공중 주행 → 스핀들 확인 → 적재까지 완주하고, `milling-screen.png` 캡처를 비전 모델로 읽는다. 바인딩 경고 0, `AutomationId` 전수, ko/en 키 동일.
- 실기: 공중 주행만. `GRBLPILOT_REAL_MACHINE=1` **그리고** `GRBLPILOT_REAL_AIRRUN=1`, 소재·공구 없이, 운용자 입회. 절삭 검증은 이 계약의 완료 조건이 아니다.

## 10. 비목표

- 3D 서피싱 · V각인 글자 · 나선/탭 · 자동 공구 교환(ATC).
- 자동 측정 · 카메라 정렬 · 자동 프로빙.
- 선반 좌표계 · 선반 절삭.
- G코드 편집기 · 실기 절삭 검증.
- 단계별 대화·질문 화면(폐기됨).
