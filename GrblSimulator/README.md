# GrblSimulator — 가상 GrblHAL CNC 머신

GrblPilot의 동작 검증을 위한 TCP 기반 3축 카테시안 CNC 시뮬레이터.
grblHAL 펌웨어 통신 명세를 구현하며, 모션은 이동 거리/속도에 비례한 시간 지연으로 모사한다.

## 빠른 시작

```bash
cd GrblSimulator
dotnet run
```

기본 포트 2323으로 리슨 시작. 다른 포트 지정:

```bash
dotnet run -- --port 2324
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

## 설정 (appsettings.json)

```json
{
  "GrblSimulator": {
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
| `PlanBufferSize` | 15 | 플랜 버퍼 크기 |
| `RxBufferSize` | 128 | 수신 버퍼 크기 |
| `FirmwareVersion` | `1.1f` | 펌웨어 버전 문자열 |
| `FirmwareBuild` | `20230401` | 펌웨어 빌드 번호 |
| `Identity` | `grblHAL` | 펌웨어 식별자 (`Grbl` / `grblHAL`) |
| `AutoReportIntervalMs` | 200 | 자동 상태 보고 간격 (ms) |
| `EnableAutoReporting` | false | 자동 보고 활성화 여부 |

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
| `$G` | 파서 모달 상태 | `[GC:G0 G54 ...]` + `ok` |
| `$#` | GCode 파라미터 (G54~G59, G92) | `[G54:...]` ... `ok` |
| `$N` | 시작 라인 | `ok` |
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
| `M3 Sn` | 스핀들 CW + RPM |
| `M4 Sn` | 스핀들 CCW + RPM |
| `M5` | 스핀들 정지 |
| `M7` | 미스트 쿨런트 ON |
| `M8` | 플러드 쿨런트 ON |
| `M9` | 쿨런트 OFF |
| `T` | 툴 선택 |

### 지원하지 않는 명령

응답으로 `error:20` (지원하지 않는 명령) 반환:

- `$ES`, `$EG`, `$EA`, `$EE` (메타데이터 — 정적 CSV 대체)
- SD 카드 명령 (`$F`, `$FM`, `$FR`, `$F=`)
- 프로빙 (`G38.x`)
- 레이저 모드
- 스핀들 PID
- MPG 모드

## 모션 시뮬레이션

모든 이동 명령(G0/G1/G28/$H)은 실제 이동 시간만큼 지연 후 `ok` 응답.

- **거리**: 3D 유클리드 거리 `√(Δx² + Δy² + Δz²)`
- **시간**: `거리(mm) ÷ 이송속도(mm/min) × 60`
- **오버라이드**: 이송 오버라이드(%) 적용
- **지연 상한**: 최대 30초

예: `G1 X100 F500` → 거리 100mm ÷ 500mm/min × 60 = **12초** 후 `ok`

> 💡 **팁**: 빠른 테스트에는 높은 FeedRate(`F5000`)와 짧은 거리를 사용하거나, `G0`(급속)를 사용하라.

## 시뮬레이터 로그

실행 중 콘솔에 다음과 같은 로그가 출력된다:

```
[23:15:01] Grbl Simulator listening on port 2323
[23:15:01] Virtual machine: 3 axes, 300x200x100mm
[23:15:01] Firmware: grblHAL 20230401
[23:15:01] Press Ctrl+C to stop.
[23:15:05] Client connected: 127.0.0.1:54321
[23:15:05]   ← LINE: $$
[23:15:05]   → ok (delay: 0ms)
[23:15:10]   ← LINE: G1 X50 F500
[23:15:16]   → ok (delay: 6000ms)
[23:15:20]   ← RT: FEED_HOLD (0x82)
[23:15:21]   ← RT: STATUS_REPORT
[23:15:25] Client disconnected: 127.0.0.1:54321
```

## 멀티 클라이언트

여러 GrblPilot 인스턴스(또는 다른 클라이언트)가 동시에 접속 가능.
각 연결은 독립된 가상 머신 인스턴스(`GrblSession`)를 갖는다.

## 테스트 실행

```bash
cd GrblSimulator
dotnet test
```

87개 테스트 — 단위(71) + TCP 통합(16):

```
통과! - 실패: 0, 통과: 87, 건너뜀: 0, 전체: 87, 기간: 40s
```

## 프로젝트 구조

```
GrblSimulator/
├── Program.cs                  # 진입점
├── SimulatorConfig.cs          # appsettings.json 바인딩
├── TcpGrblServer.cs            # TCP 리스너
├── GrblSession.cs              # 클라이언트 세션 (프레이밍 + RT처리)
├── GrblCommands.cs             # 30+ RT 명령 상수
├── VirtualMachine.cs           # CNC 상태 (위치, 스핀들, 오버라이드 등)
├── MotionEngine.cs             # 유클리드 거리 → 시간 → Task.Delay
├── GCodeInterpreter.cs         # G/M 코드 정규식 파서
├── ResponseBuilder.cs          # GrblHAL 응답 생성기
├── Logger.cs                   # 콘솔 로거
├── appsettings.json            # 시뮬레이터 설정
├── docs/
│   └── grblhal-protocol.md     # GrblHAL 프로토콜 기술 명세
└── GrblSimulator.Tests/        # xUnit 테스트 프로젝트 (87 tests)
    ├── GrblCommandsTests.cs
    ├── VirtualMachineTests.cs
    ├── ResponseBuilderTests.cs
    ├── GCodeInterpreterTests.cs
    └── GrblSessionIntegrationTests.cs
```

## 라이선스

BSD 3-clause — GrblPilot 프로젝트의 라이선스를 따른다.
