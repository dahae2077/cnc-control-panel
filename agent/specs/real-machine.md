# 실기 grblHAL 머신 — 접속과 모션 안전 계약

이 저장소의 실기 테스트가 붙는 컨트롤러는 **하나뿐**이고 주소는 고정이다.

| 항목 | 값 | 정의 위치 |
|------|-----|-----------|
| 호스트 | `192.168.0.30` | `GrblPilot.Core/Protocol/RealMachineEndpoint.cs` |
| 포트 | `8887` (raw TCP) | 같은 파일 |
| 연결 문자열 | `192.168.0.30:8887` | 같은 파일 |
| 설정 사본 | `GrblPilot.App/appsettings.json` → `RealMachine` 절 | `RealMachineEndpointTests`(UnitTests) 가 코드 상수를, `AppSettingsTests`(UITests) 가 사본과 코드의 일치를 고정한다 |

주소를 환경 변수·인자·설정으로 바꾸는 경로는 없다. 실기 테스트가 엉뚱한 호스트로 흘러가는 것 자체가
사고이므로, 주소는 코드가 유일한 출처다.

## 선반 모드와 G7/G8

이 컨트롤러는 `[AXS:4:XYZA]` 4축이고 `$32=0`(일반)이 기본이다. `NEWOPT` 에 `LATHE` 가 없지만 `$32=2` 로 선반 모드를 켜면 `G7`/`G8` 이 허용된다(2026-11-13 실측: `$32=0` 에서 `error:20`, `$32=2` 에서 `ok`). `G18` 은 선반 모드와 무관하게 `ok` 다.

- 선반 GCode(`G21 G90 G18 G7 ...`)를 실행하려면 먼저 `$32=2` 를 보내고 `G7` 응답에 `error` 가 없는지 확인한다.
- `$32` 는 저장 설정이다. 라우터 용도로 되돌릴 때는 `$32=0` 을 보낸다.
- `G7`/`G8` 은 X를 지름/반지름으로 해석하는 모드일 뿐, 축의 물리 의미를 바꾸지 않는다. 이 기계가 선반(X=크로스 슬라이드, Z=베드)인지와 G54 X0=중심·Z0=소재 오른쪽 끝은 **운용자가 확인해야 한다** — 확인 없이 선반 프로그램을 스트리밍하지 않는다.
- **에러 지속 주의**: `G7` 이 낸 `error:20` 은 리셋·빈 줄·`$` 명령 전까지 이후 GCode에 계속 붙는다. 한 줄의 에러로 미지원을 단정하지 말고 `$G` 로 지운 뒤 다시 확인한다.

## 접속 프로세스

`RealMachineSession.OpenAsync()` 가 순서대로 수행한다(`GrblPilot.Infrastructure/RealMachine/RealMachineSession.cs`).

1. `ICommunicationService.ConnectAsync(RealMachineEndpoint.StreamType, RealMachineEndpoint.ConnectionString)` — 소켓이 열리지 않으면 `LastError` 를 담아 실패한다.
2. `$I+` 로 컨트롤러를 식별한다(`GetIdentityAsync`). 대답이 없으면 **모션 테스트를 시작하지 않는다**.
3. `?` 상태를 받아 `Idle` 인지 확인한다(`RequireIdle`). `Alarm` 이면 운용자가 기계에서 직접 해제해야 하고, 스위트는 `$X`(unlock)를 보내지 않는다.
4. 그 자리에서 `MotionSafetyGuard.Arm(현재 위치)` — 이후 모든 이동은 이 위치 기준 ±5 mm 안에서만 허용된다.
5. `G54` + `G10 L20 P0 X0 Y0 Z0` 로 **현재 위치를 작업 원점으로 잡는다**(`SetWorkZeroAsync`). 이동은 없다 — 오프셋만 바뀐다. 이전 G54 오프셋을 읽어 두고 세션을 닫을 때 되돌린다.
6. 세션을 닫을 때(`DisposeAsync`) 원위치 복귀(`ReturnToOriginAsync`) → 검증(`VerifyAtOriginAsync`: `ReturnToleranceMm` 0.05 mm, WPos 영점 `WorkZeroToleranceMm` 0.05 mm) → G54 오프셋 복원 → 링크 종료 순서로 되돌린다. 복귀에 실패하면 예외로 알린다(삼키지 않는다).

## 모션 안전 계약

| 규칙 | 구현 |
|------|------|
| 테스트 이동은 **X/Y/Z 만** | `MotionSafetyGuard.EnsureAllowed` — 다른 축은 `MotionSafetyException` |
| **한 번의 조그 ≤ 5 mm**, 시작점 기준 **누적 ≤ ±5 mm** | 같은 메서드. 투영 위치(`현재 + 거리`)가 원점 ±5 mm 를 벗어나면 거부 |
| 5 mm 를 넘는 이동은 **전송 전에** 거부 | `GrblProtocol.JogAsync` 가 가드를 먼저 호출한다 — 호출자가 세션을 거치지 않고 프로토콜을 쥐어도 우회할 수 없다 |
| 원시 모션 GCode 금지 | `GrblProtocol.SendLineAsync`/`SendAndWaitAsync`/`SendAndCollectAsync` 가 `MotionSafetyGuard.EnsureSentLineAllowed` 로 `G0·G1·G2·G3·G10·G28·G29·G30·G38·G53·G90·G91·$J=·$H` 를 거부한다. 영점을 잡는 `G10 L20 Pn X0 Y0 Z0` 블록만 예외다 |
| **영점 없이는 어떤 조그도 없다 (실기 시험 세션 한정)** | `MotionSafetyGuard.EnsureAllowed` 가 `IsWorkZeroSet` 을 먼저 본다 — `Arm` 만으로는 부족하고 `MarkWorkZero`(세션의 `SetWorkZeroAsync`) 뒤에만 이동이 허용된다. 프로토콜이 가드를 쥐고 있어도 우회할 수 없다. **이 선행 조건은 시험 세션의 가드에만 있다** — 앱으로 사람이 조그할 때는 영점을 잡지 않아도 된다 |
| 위치가 봉투를 벗어나면 **즉시 실패** | `RecordPosition` 이 보고된 위치를 검사한다 — 가드를 우회한 이동이 있었다는 뜻이므로 테스트를 계속하지 않는다 |
| 원위치 복귀는 **검증까지** | `ReturnToOriginAsync` 는 축별로 되돌린 뒤 `VerifyAtOriginAsync` 로 0.05 mm 이내인지 확인한다 |
| 실패해도 복귀 시도 | 테스트가 중간에 던져도 `await using` 의 `DisposeAsync` 가 복귀를 시도한다 |
| 홈·리셋·프로그램 스트리밍 없음 (공개 표면) | 공개 세션 표면에는 아예 없다. 실시간 시험은 `internal Controller`(같은 링크·같은 가드)로 프로토콜을 직접 쓴다 — `Tests/GrblPilot.RealMachineTests/RealtimeTests.cs` |

조그 이송은 `RealMachineSession.JogFeedRate`(300 mm/min)로 고정된다.

## 실시간 명령 — 실기 계약 (2026-11-14 실측)

`GrblProtocol` 의 실시간 바이트는 컨트롤러가 **ack 하지 않는다**. 증거는 그 뒤의 상태 보고뿐이므로
`RealtimeTests`(`[RealMachineFact]`, 5건)는 모두 `?`/`0x87` 응답의 상태·`Ov:` 값으로 단언한다.

| 명령 | 실기 동작 | 실측 |
|------|-----------|------|
| 피드 홀드 `0x82` | 정지 중에도 `Hold` 로 들어가고 `?` 가 계속 `Hold` 를 답한다. 사이클 시작 `0x81` 이 `Idle` 로 돌린다 | Hold → Idle, 위치 불변 |
| 조그 취소 `0x85` | 조그 중 `Jog` 상태·라이브 `MPos` 를 보고하고, `0x85` 가 명령 끝 전에 세운다 | `$J=G91 X4 F30` → Jog (X0.028) → `0x85` → Idle (X0.670) |
| 피드 홀드 vs 조그 | **grblHAL 은 `STATE_JOG` 에서 피드 홀드를 무시한다**(`state_machine.c`). 조그 정지는 `0x85` 하나다 — 앱의 `JogViewModel` 이 그렇게 배선돼 있다 | 홀드 후에도 `Jog` 유지 |
| 오버라이드 | `0x91/0x92/0x93/0x94`, `0x96/0x97/0x95`, `0x9A…` 가 다음 `Ov:` 에 그대로 실린다. 100% 초기화는 한 프레임(`0x90` 피드·`0x99` 스핀들)으로 끝나고 다음 `Ov:` 가 100 을 답한다 — -10% 씩 되돌릴 필요가 없다 | feed 100→110→90, spindle 100→110, rapid 100→50→25, 초기화 후 100/100/100 |
| 소프트 리셋 `0x18` (Idle) | 배너가 돌아오고 상태는 `Idle`. 알람 없음, 위치 불변. `ResetReceived` 는 배너와 별개로 송신 측에서도 발화한다 | Idle → Idle |
| 소프트 리셋 `0x18` (조그 중) | `ALARM:3`(AbortCycle) — 위치가 손실됐을 수 있다는 뜻이다. `$X` 로 해제하면 `Idle`, `G54` 영점은 유지된다 | Alarm:3 (X0.237) → `$X` → Idle → 원위치 복귀 |

- **프로그램 이동 중 홀드는 이 시험(세션) 범위 밖**이다: 가드가 원시 `G1` 을 거부하므로(위 모션
  안전 계약) `RealMachineSession` 으로는 만들 수 없다. 그 경로는 공중 주행 게이트의
  `LatheAirRunLongStreamRealMachineTests` 가 덮는다 — 아래 「긴 프로그램 스트리밍 + 일시정지/재개」.
- 조그 시험은 X +4 mm · F30(8초)로 하고 취소·리셋 모두 5 mm 봉투 안에서 끝난다. 리셋 시험의
  `finally` 는 `$X`, 조그 시험의 `finally` 는 `0x85`, 홀드 시험의 `finally` 는 `0x81` 을 보내
  다음 시험이 `Idle` 에서 시작하게 한다.

검증:

```powershell
$env:GRBLPILOT_REAL_MACHINE = "1"
dotnet test Tests/GrblPilot.RealMachineTests --filter "FullyQualifiedName~Realtime" `
  --logger "console;verbosity=detailed"
```

## 링크 단절·재접속 — 실기 계약 (2026-11-14 실측)

앱의 같은 조립(`CommunicationService` + `GrblProtocol` + `GCodeStreamer` + `JobRunner` +
`LinkWatchdog`)을 실기에 붙이고, `Tests/GrblPilot.RealMachineTests/LinkBlackhole.cs` 의 TCP 릴레이로
링크를 끊었다. 릴레이는 **업스트림(컨트롤러 쪽)만 닫고 송신자 소켓은 열어 둔 채 침묵**시킨다 —
랜선을 뽑았을 때의 모양이다. 프로그램은 `$G` 세 줄이고 **끊은 뒤에** 쓰므로 컨트롤러는 아무것도 받지
않는다(모션 없음, 영점·`$32` 불변).

| 경로 | 10초 경고 | 작업 종료 | `LinkLost` | 왜 |
|------|-----------|-----------|------------|-----|
| 실행 중(Running) | 10.0 s (11초 침묵으로 보고) | 30.0 s `Error` | 0회 | `GCodeStreamer` 의 ack 타임아웃(30초)이 먼저 끝낸다 |
| 홀드(Paused) | 11.0 s | 61.0 s `Error` | 1회 | 스트리머가 홀드 중에는 ack 타임아웃을 넘기므로(`keepWaitingWhenLate`) 60초 `LinkLost` 가 유일한 종료자 |

- **60초 `LinkLost` 는 실행 중인 잡을 끝내지 않는다** — 30초 ack 타임아웃이 먼저 `Error` 를 낸다.
  60초 문턱이 실제로 쓰이는 자리는 홀드·공구교체 대기다. 「실행 중에도 60초」를 원하면
  `GCodeStreamer` 와 `LinkWatchdog` 의 시간 관계를 바꾸는 코드 변경이 필요하다.
- **끊긴 TCP 는 계속 열려 있다** — `TelnetCommunicationStream.IsOpen` 은 `true` 다. 연결 상태로는
  단절을 알 수 없고, 경고는 감시자만 낸다.
- **자동 재접속은 없다** — 운용자가 다시 연결한다(`ConnectionViewModel.ConnectCommand` → 같은
  `ConnectAsync`). 실기에서 단절 후 `CommunicationService.ConnectAsync(RealMachineEndpoint…)` →
  `$I+` 식별 → `Idle` 를 확인했다.
- **화면 문구는 이 시험이 재지 않는다** — 상태 표시줄 경고의 표시는 `LinkLossUiTests`(시뮬레이터)가
  고정한다. 이 실기 시험은 10초 경고·종료 시각·재접속을 잰다.
- 한계(코드 경로, 화면 실측 아님): `LinkWatchdog.Stop()` 은 `SilenceChanged(0)` 을 내지 않고,
  `JobViewModel` 은 그 이벤트로만 경고를 지운다 — 작업이 `Error` 로 끝난 뒤·재접속 뒤에도 경고가
  남을 수 있다.

검증:

```powershell
$env:GRBLPILOT_REAL_MACHINE = "1"
dotnet test Tests/GrblPilot.RealMachineTests --filter "FullyQualifiedName~LinkLossRealMachineTests" `
  --logger "console;verbosity=detailed"
```

## 공중 주행(air run) — 대화 시퀀스를 실기에서 확인

이 컨트롤러는 카테시안 밀링(XYZA)이다. 선반 절삭(단면+외경)은 성립하지 않으므로, 대화로 쌓은
프로그램이 실기에서 끝까지 흐르는지는 **소재·공구 없이** 확인한다. 이것이 t4 의 실기 검증 방식이다.

| 구분 | 내용 |
|------|------|
| 확인됨(2026-11-13, 6/6) | 대화 → 18줄 프로그램 → 실기 스트리밍 완주, 시작 WPos 로 0.05 mm 이내 복귀, `$32` 원복 |
| **확인하지 못함** | **실제 절삭** — 소재 제거·치수·표면·공구 하중. 소재·공구를 물리지 않았으므로 공중 주행의 green 은 절삭 검증이 아니다 |
| **확인하지 못함** | 선반 좌표계 전제(X0=중심, Z0=소재 오른쪽 끝) — 이 기계의 축 배치는 라우터(X·Y 수평, Z 수직)다 |

이 기계에서 선반 절삭 확인을 시도하지 않는다. 선반 구조의 컨트롤러가 생기면 t4 를 다시 연다.

| 항목 | 값 |
|------|-----|
| 게이트 | `GRBLPILOT_REAL_MACHINE=1` **그리고** `GRBLPILOT_REAL_AIRRUN=1` |
| 프레임 | `$32=2`(선반 모드) → `G7` 응답에 `error` 가 없는지 확인(`RequireDiameterModeAsync`) → 프로그램의 `G21 G90 G18 G7` |
| 영점 | 모션 **전에** 현재 위치를 G54 원점으로 잡는다 — `G21 G90 G54 G10 L20 P0 X0 Y0 Z0`(같은 `IJobRunner`). 이전 G54 오프셋을 읽어 두고 끝나면 되돌린다 |
| 이송 | 래피드 오버라이드 25%(`SlowRapidPercent`), 절삭 피드는 프로그램 값 그대로 — `FeedRate` 150 · `PlungeFeedRate` 75 mm/min(마법사 기본 200·50). 사람이 지켜보는 주행이라 빠르게 갈 이유가 없다 |
| 스핀들·쿨런트·공구교체 | `M3/M4/M6/M7/M8` 이 없어야 한다 — `LatheAirRun.Refusals` 가 거부하고, `SpindleRpm=0` 이 `M3/M5` 를 프로그램에서 뺀다 |
| 이동 상자 | `LatheAirRunEnvelope.Standard` — X −1..40(지름), Z −25..10 |
| 사전 점검 | `LatheAirRun.Refusals` — `$`·`%` 명령 줄 · 상자 밖 이동 · 다른 축(Y/A/B/C/U/V/W) · G53(기계좌표) · G28/G30(홈·저장 위치) · G91(증분)을 **보내기 전에** 거부 |
| 스트리밍 | `IJobRunner` 하나 — 대화 → `LatheTranspiler` → `LoadProgram`/`StartAsync` |
| 복귀 | 프로그램 종료 뒤 `LatheAirRun.ReturnProgram` 이 `G8`(반지름) + `G0 X.. Z..` 로 시작 WPos 복귀, `ReturnToleranceMm`(0.05 mm) 이내 확인 |
| 설정 원복 | `$32` 를 원래 값으로 되돌린다 — 실패하면 출력에 남기고 손으로 되돌린다 |
| 운용자 | 소재·공구 없음, G54 X0/Z0 여유 확인, 비상정지 앞에 선다 |

`RealMachineSession` 은 여전히 프로그램 스트리밍을 하지 않는다(모션 테스트의 표면). 공중 주행은
그 세션이 아니라 **앱과 같은 조립**(`CommunicationService` + `GrblProtocol` + `GCodeStreamer` +
`JobRunner`)을 쓰는 별도 시험이며, 두 번째 게이트가 없으면 기본 실행에서 건너뛴다.

검증:

```powershell
# 사전 점검(기계 없이) — 공중 주행 계약과 긴 프로그램(상자·사전 점검·결정성)
dotnet test Tests/GrblPilot.UnitTests --filter "FullyQualifiedName~LatheAirRun"
dotnet test Tests/GrblPilot.RealMachineTests --filter "FullyQualifiedName~SerpentineAirRun"

# 실기 공중 주행 — 소재·공구를 빼고 운용자가 기계 앞에 선 뒤
# (~LatheAirRun 은 대화 주행과 긴 주행 두 시험을 모두 고른다)
$env:GRBLPILOT_REAL_MACHINE = "1"
$env:GRBLPILOT_REAL_AIRRUN = "1"
dotnet test Tests/GrblPilot.RealMachineTests --filter "FullyQualifiedName~LatheAirRun" `
  --logger "console;verbosity=detailed"
```

### 긴 프로그램 스트리밍 + 일시정지/재개 (2026-11-14 실측)

대화 주행은 18줄이라 플래너가 한 번에 받아들인다 — 흐름제어가 실제로 걸리는지, ack 이 이동에 묶이는지
그 시험으로는 알 수 없었다. 긴 주행은 상자 안 서펜타인 807블록을 흘려 그 둘을 잰다.

| 항목 | 값 |
|------|-----|
| 프로그램 | `Tests/GrblPilot.RealMachineTests/SerpentineAirRun.cs` — X 2..38(지름) 0.5 mm 걸음 72블록 × Z −8..2 1 mm 11패스 = 807줄, X 워드 396 mm, F400 |
| 실제 이동 | G7 은 X 워드를 지름으로 읽으므로 축은 그 절반(198 mm)을 간다 — 시간 계산의 기준 |
| 흐름제어 | 송신은 정지-대기(`GCodeStreamer`) — 한 줄 보내고 `ok` 를 기다리며, **문자 카운팅은 없다**. `ok` 는 컨트롤러가 블록을 플래너에 넣을 때 나므로 플래너가 차면 ack 이 이동 속도에 묶인다 |
| 실측 (2026-11-14) | 2.1 s 에 150줄 수용(그 시점 이동은 ~56블록) → 플래너가 ~94블록 앞섬. 807줄 완주 29.3 s(2초 홀드 포함, 사전 계산 30 s) |
| 일시정지 | 150줄에서 `PauseAsync` → `0x82`. 첫 상태 보고에 이미 `Hold:0`, WPos X24.854 Y0 Z-8 에서 정지. 2초 동안 `CurrentLine` 이 150 그대로 — **홀드 중에는 한 줄도 더 나가지 않는다** |
| 재개 | `ResumeAsync` → `0x81`. 컨트롤러가 붙잡고 있던 줄의 `ok` 가 사이클 스타트 뒤에야 도착해 151줄부터 이어진다 |
| 완주·복귀·원복 | `Completed`, 807/807, 거부 0. Idle 뒤 `G0 X0 Z0` 복귀가 0.05 mm 이내, G54·`$32` 원복 |
| 상태 보고의 함정 | `JobRunner` 는 보고가 `Hold` 면 `Paused` 로 되돌린다. 재개 직후 `?` 를 보내면 0x81 이 먹기 전 `Hold` 가 잡혀 작업이 다시 멈추고 아무도 재개하지 않는다 — 시험은 재개 뒤 진행을 `CurrentLine` 으로만 확인한다 |
| M6 공구교체 대기 | **공중 주행으로 덮지 않는다** — `LatheAirRun.Refusals` 가 M6 를 거부한다(공중 주행 계약). 이 경로는 시뮬레이터 시나리오(`Tests/GrblPilot.IntegrationTests/Scenarios/ManualToolChangeScenarioTests.cs`)가 고정한다. 실기에서 재려면 `$341` 값 확인과 **모션 없는 M6 단독** 시험이 따로 필요하다 |
| 운용자 | 소재·공구 없음, Z 가 세로축이므로 Z −8..+2 여유 확인, 비상정지 앞에 선다 |

### 밀링 헛돌리기 (2026-11-14 실측)

`Tests/GrblPilot.RealMachineTests/MillingAirRunRealMachineTests` — 콘솔과 같은 조립(소재·공구 →
`MillingAdvisor` 추천 적용)으로 만든 면치기 잡을 `MillingAirRun.Program` 으로 소재 위 10mm 에서 흘린다.
실측: 24×16×20 소재, 6mm 엔드밀, 깊이 0.5, 47줄, 1 m 47 s(예상 95 s + 복귀) — 4차 실행 통과.

| 항목 | 값 |
|------|-----|
| 게이트 | `GRBLPILOT_REAL_MACHINE=1` **그리고** `GRBLPILOT_REAL_AIRRUN=1` |
| 프레임 | `$32=0`(밀링) 으로 읽고 되돌린다. 프로그램은 `G21 G90 G17`, `M3/M5` 없음(수동 스핀들) |
| 사전 점검 | `MillingAirRun.Refusals(program, MillingAirRun.Box(job, height))` — 상자 밖 이동 · `G7/G8/G10/G18/G19` · `G28/G30` · `G53` · `G91` · `G92` · `M3/M4/M6/M7/M8` · `A/B/C/U/V/W` 를 보내기 전에 거부. 상자는 잡 상자를 프로그램과 같은 만큼 들어올린 것 |
| 행정 | `$130–$132` 을 읽어 경로 폭이 축 행정 − 2×5mm 안인지 확인한다. 이 기계는 **호밍 없음**(`$22=0`)이라 기계 좌표에 고정 원점이 없다 — 영점은 지금 서 있는 자리에 잡으므로 운용자가 그 자리 주변 여유(약 30mm)를 확인한다 |
| 영점·복귀 | 모션 전 `G21 G90 G54 G10 L20 P0 X0 Y0 Z0`, 끝나면 `MillingAirRun.ReturnProgram`(G0 Z → G0 X Y)으로 0.05mm 이내 복귀, G54·`$32`·래피드 오버라이드 원복 |
| 이송 | 래피드 25%, 절삭 피드는 추천값(이 시험 F300·플런지 F100) |
| 운용자 | 소재·공구 없음, 헤드를 +X/+Y/+Z 로 30mm 이상 남겨 두고, 비상정지 앞에 선다 |

- **`ok` 는 "플래너에 들어갔다"이지 "끝났다"가 아니다** — 47줄짜리 프로그램은 100블록 플래너에 통째로
  들어가고, 마지막 `M30` 의 `ok` 는 기계가 그 줄에 닿을 때(95초 뒤) 온다. 첫 두 실행은 30초 ack
  타임아웃으로 `Error` 가 났고 **그때도 기계는 프로그램을 끝까지 정상 주행했다**(실측). `JobRunner` 는
  이제 상태 보고가 `Run` 이면 계속 기다린다(`KeepWaitingWhenLate`) — 링크가 죽는 것은
  `ILinkWatchdog` 이 끝낸다. 시험은 앱과 같이 `StatusPollingService`(250ms)에 해당하는 상태 질의를
  돌려 그 보고를 만든다. 폴링을 접속 직후(식별·설정 읽기 전)에 시작하면 `$I`·설정 응답과 섞여
  `GetIdentityAsync` 가 null 이 된다 — 프로그램을 보내기 직전에 시작한다.
- **복귀 뒤 상태** — `M30` 뒤 `[MSG:Pgm End]`, Idle, WPos 0,0,0. 복귀·원복까지 끝나면 기계는 시험
  전 자리로 돌아온다.


## 앱 UI 경로 (2026-11-14 확인)

앱 화면에서 실기로 접속 → DRO 표시 → X/Y/Z 각 1 mm 조그 → 원위치 → 연결 종료까지 통과했다.
나머지 실기 시험은 `RealMachineSession`·스트리밍 조립을 직접 호출하므로, **앱 배선**
(`ConnectionViewModel` → `CommunicationService` → `GrblProtocol` → `StatusViewModel` → 뷰)이 실기에서
도는 것은 `Tests/GrblPilot.UITests/Scenarios/RealMachineUiSmokeTests.cs` 하나가 고정한다.

| 항목 | 값 |
|------|-----|
| 게이트 | `GRBLPILOT_REAL_MACHINE=1` (프로토콜 시험과 같은 변수, 두 번째 게이트 없음) |
| 이동 | 축별 +1 mm → −1 mm 한 번씩. 보고 위치가 0.05 mm 이내로 돌아와야 통과 |
| 프로그램 | 시작하지 않는다 — `Job.State` 가 `Idle` 인지 단언한다 |
| 가드 | 앱 구성에는 `MotionSafetyGuard` 가 없다(unarmed). ±5 mm 봉투와 **영점 선행 조건**은 실기 시험 **세션**의 것이고, 앱의 일반 조그에는 두 제약이 모두 없다 |
| 확인된 값(1회) | X 0.000 → 1.000 → 0.000, Y −177.322 → −176.322 → −177.322, Z 50.198 → 51.198 → 50.198 |

```powershell
$env:GRBLPILOT_REAL_MACHINE = "1"
dotnet test Tests/GrblPilot.UITests --filter "FullyQualifiedName~RealMachineUiSmokeTests" `
  --logger "console;verbosity=detailed"
```

## 테스트 실행

실기 테스트는 **기본으로 건너뛴다**. 명시적으로 켤 때만 움직인다.

```powershell
# 접속·식별만 (모션 없음)
$env:GRBLPILOT_REAL_MACHINE = "1"
dotnet test Tests/GrblPilot.RealMachineTests --filter "FullyQualifiedName~Connection"

# 가드된 모션 ±5 mm + 원위치 복귀
dotnet test Tests/GrblPilot.RealMachineTests --filter "FullyQualifiedName~Motion"

# 실시간 명령 — hold/resume, jog cancel, override, reset, ALARM:3 복구
dotnet test Tests/GrblPilot.RealMachineTests --filter "FullyQualifiedName~Realtime"

# 링크 단절·재접속 — 실행 중 30초 Error, 홀드 60초 LinkLost, 직접 재접속
dotnet test Tests/GrblPilot.RealMachineTests --filter "FullyQualifiedName~LinkLossRealMachineTests"

# 공중 주행 — 대화 18줄 + 긴 서펜타인 807줄(일시정지/재개). 두 번째 게이트가 더 필요하다
$env:GRBLPILOT_REAL_AIRRUN = "1"
dotnet test Tests/GrblPilot.RealMachineTests --filter "FullyQualifiedName~LatheAirRun"

# 밀링 헛돌리기 — 콘솔의 면치기 잡 47줄을 소재 위 10mm 에서 (약 2분)
dotnet test Tests/GrblPilot.RealMachineTests --filter "FullyQualifiedName~MillingAirRun"
```

- `GRBLPILOT_REAL_MACHINE=1` 이 없으면 `[RealMachineFact]` 가 `Skip` 사유와 함께 건너뛴다.
- **테스트는 어셈블리 단위로 직렬화한다**(`Tests/GrblPilot.RealMachineTests/AssemblyInfo.cs` 의 `DisableTestParallelization`). 기계는 하나이고 가드 봉투는 세션 단위라, 두 세션이 동시에 조그하면 서로의 원점이 틀어진다(실측 2026-11-13: X 2.530 mm 이탈 보고, 실제 `MPos` 는 0.000).
- 모션 테스트는 한 번에 한 축씩 1 mm 만 움직이고, 각 이동 뒤 원위치로 돌아온 뒤 다음 축으로 간다.
- 기계가 `Idle` 이 아니거나 알람이면 테스트는 시작하지 않는다(운용자가 기계에서 정리한다).
- 테스트가 끝나면 앱을 새로 띄우지 않는다 — 실기는 UI 없이 프로토콜 계층만 쓴다.
