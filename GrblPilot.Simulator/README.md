# GrblPilot.Simulator — 가상 GrblHAL CNC 머신

GrblPilot의 동작 검증을 위한 TCP 기반 3축 카테시안 CNC 시뮬레이터.
grblHAL 펌웨어 통신 명세를 구현하며, 모션은 이동 거리/속도에 비례한 **시간**으로 모사한다
(각 이동은 명목 시간 동안 진행되고, 그 사이 위치는 시간에 따라 보간된다).

## 빠른 시작

```bash
cd GrblPilot.Simulator
dotnet run
```

기본 포트 2323으로 리슨 시작. 다른 포트 지정:

```bash
dotnet run -- --port 2324
```

수동 테스트에서 송신자(앱)의 진행이 축 이송과 **한 줄씩** 맞물리게 하려면 planner 버퍼를 1로:

```bash
dotnet run -- --port 2324 --plan-buffer 1
```

## GrblPilot 연결

1. GrblPilot 실행
2. 연결 유형: **Telnet** 선택
3. 호스트: `localhost` (또는 `127.0.0.1`)
4. 포트: `2323` (기본값)
5. 연결 클릭

연결되면 GrblPilot 콘솔에 웰컴 메시지가 출력된다:

```
grblHAL 20230401 ['$' or '$I' for help]
```

## 명령줄 옵션

| 옵션 | 기본값 | 설명 |
|------|--------|------|
| `-h`, `--help` | — | 도움말 출력 후 종료 |
| `-v`, `--version` | — | 버전 출력 후 종료 |
| `-p`, `--port N` | 2323 | TCP 리슨 포트 |
| `-b`, `--plan-buffer N` | 15 | 컨트롤러가 이동보다 **앞서 수락**하는 블록 수. `1` = 라인 단위 동기(모션 시뮬레이션 참조) |

## 설정 (simulator.json)

```json
{
  "GrblPilot.Simulator": {
    "Port": 2323,
    "Axes": 3,
    "MaxTravelX": 300.0,
    "MaxTravelY": 200.0,
    "MaxTravelZ": 100.0,
    "MaxFeedRate": 2000.0,
    "RapidFeedRate": 5000.0,
    "SpindleMaxRPM": 12000,
    "PlanBufferSize": 15,
    "RxBufferSize": 128,
    "FirmwareVersion": "1.1f",
    "FirmwareBuild": "20230401",
    "Identity": "grblHAL",
    "AutoReportIntervalMs": 200,
    "EnableAutoReporting": false
  }
}
```

| 설정 | 기본값 | 설명 |
|------|--------|------|
| `Port` | 2323 | TCP 리슨 포트 |
| `Axes` | 3 | 축 개수 (X,Y,Z) |
| `MaxTravelX/Y/Z` | 300/200/100 | 각 축 최대 이동 범위 (mm) |
| `MaxFeedRate` | 2000 | 최대 이송 속도 (mm/min) |
| `RapidFeedRate` | 5000 | 급속 이송 속도 (mm/min) |
| `SpindleMaxRPM` | 12000 | 최대 스핀들 RPM |
| `PlanBufferSize` | 15 | 플랜 버퍼 크기 — 실제 컨트롤러와 같은 깊이. `1` 이면 라인 단위 동기 |
| `RxBufferSize` | 128 | 수신 버퍼 크기 |
| `FirmwareVersion` | `1.1f` | 펌웨어 버전 문자열 |
| `FirmwareBuild` | `20230401` | 펌웨어 빌드 번호 |
| `Identity` | `grblHAL` | 펌웨어 식별자 (`Grbl` / `grblHAL`) |
| `AutoReportIntervalMs` | 200 | 자동 상태 보고 간격 (ms) |
| `EnableAutoReporting` | false | 자동 보고 활성화 여부 |
| `ProbeSurfaceX/Y/Z` | (없음) | 각 축에서 프로브가 신호하는 기계 좌표. **비워 두면 프로브는 이동 끝에서 신호**하므로 벤치에서 항상 성공한다. 값을 주면 그 지점에서 멈추고, 닿지 못하거나 이미 닿아 있으면 각각 `ALARM:5`/`ALARM:4` 로 실패한다 |

## 지원 명령

### 실시간 명령 (RT Commands)

스트리밍 중 언제든지 전송 가능.

| 키 | Byte | 동작 |
|----|------|------|
| Reset | `0x18` | 소프트 리셋 → 웰컴 재출력 |
| ? | `0x3F` | 상태 보고 요청 |
| ~ | `0x7E` | 사이클 시작 (Hold 해제) |
| ! | `0x21` | 피드 홀드 |
| `0x80` | — | 상태 보고 (기본) |
| `0x87` | — | 상태 보고 (전체, WCO 포함) |
| `0x90`~`0x97` | — | 이송/급속 오버라이드 조정 |
| `0x99`~`0x9E` | — | 스핀들 오버라이드 조정 |
| `0xA0`/`0xA1` | — | 쿨런트 토글 |
| `0x8C` | — | 자동 보고 토글 |

### 시스템 명령

| 명령 | 설명 | 응답 |
|------|------|------|
| `$I` | 펌웨어 정보 (레거시) | `[$I:grblHAL ...]` + `ok` |
| `$I+` | 확장 펌웨어 정보 | `[VER:...]` ... `ok` |
| `$$` | 설정값 목록 | `$0=10` ... `ok` |
| `$ES` | 설정 메타데이터 | `0\|0\|Step pulse time\|us\|…` ... `ok` |
| `$EG` | 설정 그룹 이름 | `0\|Motor control` ... `ok` |
| `$EA` | 알람 코드 목록 | `1\|Hard limit` ... `ok` |
| `$EE` | 오류 코드 목록 | `1\|Expected command letter` ... `ok` |
| `$G` | 파서 모달 상태 | `[GC:G0 G54 ...]` + `ok` |
| `$#` | GCode 파라미터 (G54~G59, G92) | `[G54:...]` ... `ok` |
| `$N` | 시작 라인 | `ok` |
| `$N=value` | 설정 쓰기 | `ok` (값을 저장하지는 않는다) |
| `$X` | 알람 해제 | `ok` |
| `$H` | 홈잉 시작 | `ok` (원점 복귀 시뮬레이션) |
| `$C` | 체크 모드 토글 | `ok` |

### GCode

| 코드 | 설명 |
|------|------|
| `G0` | 급속 이동 (RapidFeedRate) |
| `G1` | 직선 보간 (FeedRate) |
| `G2`/`G3` | 원호 보간 (직선 근사) |
| `G4 Pn` | 드웰 (n초) |
| `G17`/`G18`/`G19` | 평면 선택 (XY/XZ/YZ) |
| `G20`/`G21` | 인치 / 밀리미터 |
| `G28`/`G30` | 원점 복귀 |
| `G54`~`G59` | 작업 좌표계 선택 |
| `G90`/`G91` | 절대 / 증분 좌표 |
| `G92` | 좌표계 오프셋 설정 |
| `G38.2`/`G38.4` | 프로빙 — 접촉까지 / 이탈까지 (아래 **프로빙** 항목) |
| `M3 Sn` | 스핀들 CW + RPM |
| `M4 Sn` | 스핀들 CCW + RPM |
| `M5` | 스핀들 정지 |
| `M7` | 미스트 쿨런트 ON |
| `M8` | 플러드 쿨런트 ON |
| `M9` | 쿨런트 OFF |
| `T` | 툴 선택 |

### 프로빙 (G38.x)

프로브는 일반 이동이 아니다 — 신호가 들어오는 순간 그 자리에서 멈추므로 **명령한 거리는 상한**이다.

| 줄 | 동작 |
|----|------|
| `G91 G38.2 Z-10 F50` | 아래로 10 mm 까지 접촉을 찾는다(상대 프로브) |
| `G91 G38.4 Z10 F50` | 접촉이 끊기는 순간 멈춘다(툴세터에서 물러나기) |
| `G38.3` / `G38.5` | 같지만 실패를 알람 대신 `[PRB:…:0]` + `ok` 로 보고한다 |

- 성공: `[PRB:x,y,z:1]` → `ok`. 인용은 **이동이 끝난 뒤**에 온다(프로빙은 동기 블록이다).
- 접촉 실패: `ALARM:5` — 끝까지 갔는데 신호가 없었다. 컨트롤러는 알람 상태로 잠긴다(`$X`).
- 이동 전에 이미 닿아 있거나 프로브가 연결되지 않았음: `ALARM:4`.
- 보고되는 좌표는 **기계 좌표**이며, 멈춘 지점이다(명령한 끝점이 아니다).
- 프로브 접촉면은 설정의 `ProbeSurfaceX/Y/Z` 다. **비워 두면 이동 끝에서 신호**하므로 벤치에서
  프로브는 항상 성공한다 — 표면을 정하면 실제처럼 그 지점에서 멈추고, 닿지 못하면 실패한다.

### 지원하지 않는 명령

응답으로 `error:20` (지원하지 않는 명령) 반환 — 실측:

- 알 수 없는 `$` 명령 (예: `$ZZZ`)
- 레이저 모드 / 스핀들 PID / MPG 모드 토글
- SD 카드 명령 (`$F`, `$F+`, `$FM`, `$FR`, `$F=`, `$FD=`, `$F<=`) — 이 시뮬레이터에는 파일시스템이 없다
- `$PWD` 파일시스템 비밀번호 — 같은 이유(파일시스템 없음). ymodem 업로드도 없다

## 모션 시뮬레이션

각 이동(G0/G1/G2/G3/G28/$H)은 **명목 시간**(거리 ÷ 이송속도) 동안 진행되고, 그 사이 위치는
시간에 따라 보간된다. **`ok` 는 이동이 끝난 시점이 아니라 planner 가 줄을 받아들인 시점**에 나간다 —
실제 컨트롤러와 같다(`agent/specs/grblhal-protocol.md` §6.2).

- **거리**: 3D 유클리드 거리 `√(Δx² + Δy² + Δz²)`
- **시간**: `거리(mm) ÷ 이송속도(mm/min) × 60`
- **오버라이드**: 이송/급속 오버라이드(%) 적용
- **시간 상한**: 최대 30초

예: `G1 X100 F1200` → 100mm ÷ 1200mm/min × 60 = **5초** 동안 진행 (실측 20.00mm/s = 명목과 일치).

> ⚠️ `ok` 가 수용 시점에 나가므로 **송신자는 최대 `PlanBufferSize`(기본 15) 블록만큼 이동보다 앞서
> 나아간다**. 짧은 프로그램은 버퍼가 통째로 받아들여, 송신자(프로그램 목록·툴패스 뷰어의 진행)가
> 축이 움직이기도 전에 끝까지 가 버린다 — 실측: 6줄(명목 5초) 프로그램이 버퍼 15에서 **95ms** 에
> 전부 ack 되고 축은 그 뒤 **3.4초**를 더 움직였다. 실기 컨트롤러도 같은 방식이므로 결함이 아니라
> 버퍼 깊이의 결과다.

### 라인 단위 동기 (`--plan-buffer 1`)

수동 테스트에서 "송신자의 진행이 축 이송과 함께 가는지"를 보려면 버퍼를 1로 낮춘다. 둘째 줄부터는
**앞선 이동이 끝난 뒤에** `ok` 가 나가므로 진행 표시가 축과 한 줄씩 맞물린다 — 같은 6줄 프로그램에서
버퍼 1은 ack 가 이동 시간(1.0초 단위)에 맞춰 나가고, 마지막 ack 뒤 남은 이동은 **31ms** 였다.

```bash
dotnet run -- --port 2324 --plan-buffer 1

# 앱과 함께 띄우는 수동 디버깅 스크립트는 기본이 라인 동기다
pwsh agent/tools/run-app-with-simulator.ps1                       # -PlanBufferSize 1 (기본)
pwsh agent/tools/run-app-with-simulator.ps1 -PlanBufferSize 15    # 실제 컨트롤러와 같은 깊이
```

> 단위 테스트는 수용 시점 계약(버퍼 15)을 그대로 검증하므로 기본값을 바꾸지 않는다 —
> `GrblPilot.Simulator.Tests/ProtocolConformanceTests.cs` §6.2, `MovePlannerTests.cs`.

## 시뮬레이터 로그

실행 중 콘솔에 다음과 같은 로그가 출력된다. `delay:` 는 그 이동의 명목 시간이고,
`waited:` 는 planner 버퍼가 가득 차 기다린 시간이다(둘을 나눠 봐야 "통신이 느린가"를 오진하지 않는다):

```
[23:15:01] Grbl Simulator listening on port 2323
[23:15:01] Virtual machine: 3 axes, 300x200x100mm
[23:15:01] Firmware: grblHAL 20230401
[23:15:01] Press Ctrl+C to stop.
[23:15:05] Client connected: 127.0.0.1:54321
[23:15:05]   ← LINE: $$
[23:15:05]   → ok (delay: 0ms)
[23:15:10]   ← LINE: G1 X50 F500
[23:15:10]   → ok (delay: 6000ms)                          ← 수용 시점의 ack. 이동은 진행 중이다
[23:15:12]   ← LINE: G1 Y50
[23:15:12]   → ok (move: 6000ms, waited: 512ms for a free planner block)
[23:15:20]   ← RT: FEED_HOLD (0x82)
[23:15:21]   ← RT: STATUS_REPORT
[23:15:25] Client disconnected: 127.0.0.1:54321
```

## 멀티 클라이언트

여러 GrblPilot 인스턴스(또는 다른 클라이언트)가 동시에 접속 가능.
각 연결은 독립된 가상 머신 인스턴스(`GrblSession`)를 갖는다.

## 테스트 실행

```bash
cd GrblPilot.Simulator
dotnet test
```

109개 테스트 — 단위(GCode/명령/응답/VM/planner/CLI) + TCP 통합(세션·프로토콜 규약):

```
통과! - 실패: 0, 통과: 109, 건너뜀: 0, 전체: 109, 기간: 51 s
```

## 프로젝트 구조

```
GrblPilot.Simulator/
├── Program.cs                  # 진입점 (시작/종료만)
├── SimulatorArgs.cs            # CLI 인자 → SimulatorConfig
├── SimulatorConfig.cs          # simulator.json 바인딩
├── TcpGrblServer.cs            # TCP 리스너 (클라이언트마다 세션)
├── GrblSession.cs              # 클라이언트 세션 (프레이밍 + RT 처리)
├── GrblCommands.cs             # 30+ RT 명령 상수
├── VirtualMachine.cs           # CNC 상태 (위치, 스핀들, 오버라이드 등)
├── MovePlanner.cs              # 이동 시간/보간 + planner 버퍼 (명목 시간 기준)
├── GCodeInterpreter.cs         # G/M 코드 정규식 파서
├── ResponseBuilder.cs          # GrblHAL 응답 생성기
├── Logger.cs                   # 콘솔 로거
├── simulator.json              # 시뮬레이터 설정
├── docs/
│   └── grblhal-protocol.md     # GrblHAL 프로토콜 기술 명세
└── GrblPilot.Simulator.Tests/        # xUnit 테스트 프로젝트 (109 tests)
    ├── GrblCommandsTests.cs
    ├── VirtualMachineTests.cs
    ├── ResponseBuilderTests.cs
    ├── GCodeInterpreterTests.cs
    ├── SimulatorArgsTests.cs
    ├── MovePlannerTests.cs
    ├── GrblSessionIntegrationTests.cs
    └── ProtocolConformanceTests.cs
```

## 라이선스

BSD 3-clause — GrblPilot 프로젝트의 라이선스를 따른다.
