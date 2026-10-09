# GrblHAL Protocol Reference

> GrblPilot.Simulator가 구현하는 GrblHAL 통신 프로토콜 명세.
> GrblPilot (`GrblPilot.Core` + `GrblPilot.Infrastructure`) 소스에서 추출.
>
> **버전**: 1.1 / 2025-06-20

---

## 1. 전송 계층

### 1.1 TCP 프레이밍

GrblPilot는 `TelnetCommunicationStream` (실제로는 raw TCP)을 통해 연결한다.

```
클라이언트 → 서버: ASCII 텍스트 + "\r" (CR) 또는 raw 바이트
서버 → 클라이언트: ASCII 텍스트 + "\r\n" (CRLF)
```

- **GCode/시스템 명령**: 문자열 + `\r` → `WriteCommand()`
- **실시간 명령**: 단일 바이트 → `WriteByte()`
- **응답**: `\n` 기준 라인 분할, trailing `\r` 제거 → `DataReceived` 이벤트

### 1.2 흐름 제어 (Flow Control)

GCode 스트리밍은 **버퍼 관리 기반 흐름 제어**로 동작한다:

```
송신자 (GrblPilot)                           수신자 (컨트롤러/시뮬레이터)
     │                                              │
     ├─ GCode line 1 → "G0 X10\r"                  │
     │                                    ┌─ Plan 버퍼에 추가
     │                                    └─ "ok" ← (처리 완료)
     ├─ "ok" 수신 → 버퍼 공간 1 확보                │
     ├─ GCode line 2 → "G1 X20 F500\r"             │
     │                                    ┌─ Plan 버퍼에 추가 (남은 공간: N)
     │                                    └─ "ok" ←
```

- **Bf 필드**: `Bf:plan,rx` — `plan`은 Plan 버퍼의 **남은** 슬롯 수, `rx`는 수신 버퍼 잔량
- 송신자는 `Bf:plan`이 0이면 전송을 멈추고, > 0이면 최대 plan 개수만큼 라인을 미리 전송할 수 있다
- **적극적 버퍼링** (`UseBuffering`): plan 버퍼가 허용하는 한 여러 GCode 라인을 `ok` 응답 없이 연속 전송. grblHAL 전용
- `ok` 응답: 한 GCode 블록이 파싱/검증 완료되어 Plan 버퍼에서 제거되었음을 의미 (모션 완료를 의미하지 않음)

### 1.3 CommandState

GrblPilot가 응답 라인을 분류하는 enum:

```csharp
enum CommandState {
    AwaitAck,       // 응답 대기 중
    DataReceived,   // "ok"도 "error"도 아닌 데이터
    ACK,            // "ok"
    NAK             // "error:..." 시작
}
```

---

## 2. 실시간 명령 (Real-time Commands)

GCode 스트림 중간에도 **언제든지** 삽입 가능한 단일 바이트 명령.
바이너리 RT 명령은 **직렬 라인에 raw 바이트로 직접 기록**되며, 현재 처리 중인 GCode 블록보다
우선하여 실행된다.

### 2.1 바이너리 RT 명령 (grblHAL 확장, `>= 0x80` + `0x03, 0x18, 0x19`)

| Byte | 이름 | 동작 |
|------|------|------|
| `0x03` | CMD_EXIT | 연결 종료 (TCP 전용) |
| `0x18` | CMD_RESET | 소프트 리셋 → 웰컴 메시지 출력 |
| `0x19` | CMD_STOP | 즉시 정지 (모션 취소 + 버퍼 초기화) |
| `0x80` | CMD_STATUS_REPORT | 상태 보고 요청 (`?`와 동일) |
| `0x81` | CMD_CYCLE_START | 사이클 시작 (`~`와 동일) |
| `0x82` | CMD_FEED_HOLD | 피드 홀드 (`!`와 동일) |
| `0x83` | CMD_GCODE_REPORT | 현재 실행 중인 GCode 라인 보고 |
| `0x84` | CMD_SAFETY_DOOR | 안전문 열기/닫기 토글 |
| `0x85` | CMD_JOG_CANCEL | 조그 취소 |
| `0x87` | CMD_STATUS_REPORT_ALL | 전체 상태 보고 (WCO 포함) |
| `0x88` | CMD_OPTIONAL_STOP_TOGGLE | M1 옵셔널 스톱 토글 |
| `0x89` | CMD_SINGLE_BLOCK_TOGGLE | 싱글 블록 모드 토글 |
| `0x8A` | CMD_OVERRIDE_FAN0_TOGGLE | 팬 토글 (팬 플러그인 필요) |
| `0x8B` | CMD_MPG_MODE_TOGGLE | MPG 모드 토글 |
| `0x8C` | CMD_AUTO_REPORTING_TOGGLE | 자동 보고 토글 |
| `0x90` | CMD_FEED_OVR_RESET | 이송 오버라이드 100% |
| `0x91` | CMD_FEED_OVR_COARSE_PLUS | 이송 오버라이드 +10% |
| `0x92` | CMD_FEED_OVR_COARSE_MINUS | 이송 오버라이드 -10% |
| `0x93` | CMD_FEED_OVR_FINE_PLUS | 이송 오버라이드 +1% |
| `0x94` | CMD_FEED_OVR_FINE_MINUS | 이송 오버라이드 -1% |
| `0x95` | CMD_RAPID_OVR_RESET | 급속 오버라이드 100% |
| `0x96` | CMD_RAPID_OVR_MEDIUM | 급속 오버라이드 50% |
| `0x97` | CMD_RAPID_OVR_LOW | 급속 오버라이드 25% |
| `0x99` | CMD_SPINDLE_OVR_RESET | 스핀들 오버라이드 100% |
| `0x9A` | CMD_SPINDLE_OVR_COARSE_PLUS | 스핀들 오버라이드 +10% |
| `0x9B` | CMD_SPINDLE_OVR_COARSE_MINUS | 스핀들 오버라이드 -10% |
| `0x9C` | CMD_SPINDLE_OVR_FINE_PLUS | 스핀들 오버라이드 +1% |
| `0x9D` | CMD_SPINDLE_OVR_FINE_MINUS | 스핀들 오버라이드 -1% |
| `0x9E` | CMD_SPINDLE_OVR_STOP | 스핀들 정지 |
| `0xA0` | CMD_COOLANT_FLOOD_OVR_TOGGLE | 플러드 쿨런트 토글 |
| `0xA1` | CMD_COOLANT_MIST_OVR_TOGGLE | 미스트 쿨런트 토글 |
| `0xA2` | CMD_PID_REPORT | PID 데이터 요청 |
| `0xA3` | CMD_TOOL_ACK | 수동 툴 체인지 확인 응답 |
| `0xA4` | CMD_PROBE_CONNECTED_TOGGLE | 프로브 연결 토글 |

### 2.2 레거시 ASCII RT 명령

| 문자 | Byte | 동작 |
|------|------|------|
| `?` | `0x3F` | 상태 보고 요청 |
| `~` | `0x7E` | 사이클 시작 |
| `!` | `0x21` | 피드 홀드 |

> **레거시/확장 전환**: `$I+` 응답의 `NEWOPT`에 `RT+`(확장) / `RT-`(레거시) 플래그로 결정.
> `RT+` → 바이너리 명령만 사용, ASCII `?`/`~`/`!`는 무시됨.
> `RT-` → ASCII 명령도 유효 (하위 호환).

### 2.3 오버라이드 범위

| 오버라이드 종류 | 범위 | 증가 단위 | Coarse | Fine |
|----------------|------|-----------|--------|------|
| Feed override | 10% ~ 200% | ±10% coarse, ±1% fine | 0x91/0x92 | 0x93/0x94 |
| Rapid override | 25% / 50% / 100% | 3단계 고정 | — | — |
| Spindle override | 50% ~ 200% | ±10% coarse, ±1% fine | 0x9A/0x9B | 0x9C/0x9D |

---

## 3. 시스템 명령 ($-Commands)

### 3.1 기본 시스템 명령

| 명령 | 설명 | 응답 예시 |
|------|------|----------|
| `$I` | 빌드 정보 (레거시) | `[$I:grbl 1.1f ['$' for help]]` |
| `$I+` | 확장 빌드 정보 | `[VER:1.1f.20230401:grblHAL]\n[AXS:3:XYZ]\n...` |
| `$$` | 설정 값 조회 | `$0=10\n$1=255\n...$341=0\nok` |
| `$+` | 확장 설정 포함 (모든 설정) | `$$` + grblHAL 확장 설정 ($300~$699 등) |
| `$G` | 파서 모달 상태 | `[GC:G0 G54 G17 G21 G90 G94 M5 M9 T0 F0 S0]` |
| `$#` | GCode 파라미터 (좌표계 오프셋) | `[G54:0,0,0]\n[G55:...]\n[G92:0,0,0]\nok` |
| `$N` | 시작 라인 조회 | `$N0=G90G20\nok` (부팅 시 자동 실행 블록) |
| `$Nx=...` | 시작 라인 설정 | `ok` (x = 0~1, 최대 2개 라인) |
| `$X` | 알람 해제 | `ok` |
| `$H` | 홈잉 시작 | `ok` → (homing cycle) → `<Idle\|...>` |
| `$C` | 체크 모드 토글 | `ok` (GCode 파싱만 하고 모션 실행 안 함) |
| `$SPINDLESH` | 스핀들 정의 조회 | `[SPINDLE:0:...]\nok` |
| `$PWD` | 파일시스템 비밀번호 설정 | `ok` |
| `$N=value` | 설정 저장 | `ok` |
| `%` | 프로그램 경계 | `ok` (스트리밍 모드 진입/이탈) |

### 3.2 조그 명령 ($J=)

GrblHAL의 조그 명령은 `$J=` 접두어로 시작한다:

```
형식: $J=G91 <축방향><거리> F<속도>

예시:
$J=G91 X10 F500       # X축 +방향으로 10mm, 500mm/min
$J=G91 Y-5 F1000      # Y축 -방향으로 5mm, 1000mm/min
$J=G91 Z5 X10 F300    # Z+5, X+10 동시 조그
$J=G91 A45 F5000      # A축 45도 회전
```

| 파라미터 | 설명 |
|---------|------|
| `G91` | 증분 모드 필수 |
| `X/Y/Z/A/B/C/U/V/W` | 축 방향 및 거리 (음수 가능) |
| `F` | 이송 속도 (mm/min) |

응답: `ok` (조그 시작), 실행 중에는 `<Jog|...>` 상태 보고.
중단: `0x85` (JOG_CANCEL) 또는 `0x18` (RESET).

### 3.3 SD 카드 명령 ($F*)

파일시스템이 있는 grblHAL 컨트롤러에서 사용 가능. `NEWOPT`에 `SD` 또는 `FS` 플래그 필요.

| 명령 | 설명 | 응답 |
|------|------|------|
| `$FM` | SD 카드 마운트 | `ok` 또는 `error:N` |
| `$F` | 현재 디렉터리 파일 목록 | 파일명 라인들 + `ok` |
| `$F+` | 전체 파일 목록 (필터 없음) | 파일명 라인들 + `ok` |
| `$FR` | SD 카드 파일 되감기 | `ok` |
| `$F=<경로>` | SD 카드에서 GCode 실행 | `<Run|SD:1,0>` + 진행 보고 |
| `$FD=<경로>` | 파일 삭제 | `ok` |
| `$F<=<경로>` | 파일 내용 덤프 (텍스트) | 파일 내용 + `ok` |

---

## 4. $I+ 응답 및 메타데이터

### 4.1 $I+ 응답 필드

```
[VER:1.1f.20230401:grblHAL]   # 버전:빌드:식별자
[AXS:3:XYZ]                  # 축 수:축 문자
[OPT:VZ,15,128,3]            # 옵션:플래그,계획버퍼,시리얼버퍼,축수
[NEWOPT:ENUMS,EXPR,TC,ES,FS,SD,RT-,HOME]  # 확장 옵션
[FIRMWARE:grblHAL]           # 펌웨어 식별자
[SIGNALS:PDHRS]              # 부가 신호 (Probe,Door,Hold,Resume,Start)
[FANS:1]                     # 팬 수
ok
```

### 4.2 NEWOPT 플래그

| 플래그 | 의미 |
|--------|------|
| `ENUMS` | 설정 enum 지원 |
| `EXPR` | NGCExpr 수식 지원 |
| `TC` | 수동 툴 체인지 |
| `ATC` | 자동 툴 체인지 |
| `HOME` | 호밍 활성화 (HOME force) |
| `FS` | 파일 시스템 (내장 Flash) |
| `SD` | SD 카드 |
| `SED` | 설정 설명 ($ES 지원) — `$ES` 명령으로 메타데이터 제공 |
| `ES` | EStop 신호 감지 |
| `RT+`/`RT-` | 확장(`RT+`) / 레거시(`RT-`) 실시간 명령 모드 |
| `THC` | 토치 높이 제어 |
| `RTC` | 실시간 클록 |
| `ETH` | 이더넷 (Telnet 등) |
| `PID` | PID 로깅 |
| `YM` | YModem 파일 전송 |
| `FTP` | FTP 서버 |
| `NOPROBE` | 프로브 미장착 |
| `BD` | 블루투스 |
| `MW` | ModBus |
| `OS` | 출력 신호 확장 |

### 4.3 $ES 메타데이터 형식

```
Id|GroupId|Name|Unit|DataType|Format|Min|Max|[RebootRequired]|[AllowNull]
```

| 필드 | 설명 |
|------|------|
| Id | 설정 번호 (0~699) |
| GroupId | 그룹 ID (`$EG` 참조) |
| Name | 설정 이름 (영문) |
| Unit | 단위 문자열 (예: `mm`, `ms`, `rpm`, `%`) |
| DataType | 값 유형 (아래 enum 참조) |
| Format | 출력 형식 (C# format string) |
| Min | 최솟값 |
| Max | 최댓값 |
| RebootRequired | 재부팅 필요 여부 (`R` or empty) |
| AllowNull | Null 허용 여부 (`N` or empty) |

DataType enum:
```
0=BOOL, 1=BITFIELD, 2=XBITFIELD, 3=RADIOBUTTONS,
4=AXISMASK, 5=INTEGER, 6=FLOAT, 7=TEXT, 8=PASSWORD, 9=IP4
```

### 4.4 $EG 설정 그룹

```
0:Motor control
1:Work area
2:Spindle
... (컨트롤러별 상이)
```

---

## 5. 상태 보고 (Status Report)

### 5.1 형식

```
<State[[:Substate]|Field:Value|...]>
```

- 구분자 `|`로 필드 구분
- 첫 번째 필드는 항상 상태(State) + 선택적 하위 상태(Substate)
- 필드 순서는 고정되지 않음 (컨트롤러마다 다를 수 있음)
- 종료자 `>`로 끝남

### 5.2 Status Report 예시

```
# Idle 상태
<Idle|MPos:0.000,0.000,0.000|Bf:15,128|FS:0.0,0|WCO:0.000,0.000,0.000|Ov:100,100,100|A:>

# 실행 중 (스핀들 ON)
<Run|MPos:10.500,-5.250,2.100|Bf:12,128|FS:500.0,12000|WCO:0.000,0.000,0.000|Ov:100,100,100|A:S>

# 피드 홀드 (감속 완료)
<Hold:0|MPos:10.500,-5.250,2.100|Bf:14,128|FS:0.0,0|WCO:0.000,0.000,0.000>

# 피드 홀드 (감속 중)
<Hold:1|MPos:9.800,-4.900,2.000|Bf:14,128|FS:250.0,0|WCO:0.000,0.000,0.000|Ov:100,100,100>

# 알람 (알람 코드 2)
<Alarm:2|MPos:0.000,0.000,0.000|Bf:15,128|FS:0.0,0>

# 조그 중
<Jog|MPos:-15.230,20.100,0.000|Bf:15,128|FS:1000.0,0|WCO:0.000,0.000,0.000>

# 안전문 열림 (Door)
<Door|MPos:5.000,10.000,0.000|Bf:15,128|FS:0.0,0>

# 홈잉 중
<Home|MPos:3.230,2.100,-1.500|Bf:15,128|FS:200.0,0>

# 툴 체인지 중
<Tool|MPos:0.000,0.000,50.000|Bf:15,128|FS:0.0,0>

# SD 카드 실행 중
<Run|MPos:...|SD:1,45|...>  # SD:실행중(1),진행률(45%)
```

### 5.3 State enum

| 값 | 상태 | Substate 의미 |
|----|------|--------------|
| `Idle` | 대기 | — |
| `Run` | 실행 중 | — |
| `Tool` | 툴 체인지 | 대기 중 (M6) |
| `Hold` | 피드 홀드 | `0`=감속 완료 (완전 정지), `1`=감속 중 |
| `Home` | 홈잉 중 | — |
| `Check` | 체크 모드 | — (GCode 파싱만, 모션 없음) |
| `Jog` | 조그 중 | — |
| `Alarm` | 알람 | 알람 코드 번호 |
| `Door` | 안전문 열림 | — (Feed Hold와 유사하게 정지) |
| `Sleep` | 슬립 | — (저전력 모드) |

### 5.4 모든 필드

| 필드 | 형식 | 설명 |
|------|------|------|
| `MPos` | `x,y,z,...` | 머신 좌표 (Machine Position) |
| `WPos` | `x,y,z,...` | 작업 좌표 (Work Position) |
| `WCO` | `x,y,z,...` | Work Coordinate Offset |
| `Bf` | `plan,rx` | 버퍼: Plan 버퍼 가용량, Serial Rx 버퍼 가용량 |
| `FS` | `feedrate,spindle_rpm[,actual_rpm]` | 이송 속도(mm/min), 스핀들 설정 RPM [, 실제 RPM] |
| `F` | `feedrate` | 이송 속도 (`FS`의 첫 번째 값과 동일, 일부 컨트롤러만) |
| `Ov` | `feed,rapid,spindle` | 오버라이드 % (이송, 급속, 스핀들) |
| `A` | `SMFT` 등 | 보조 상태 (S=Spindle CW, C=Spindle CCW, M=Mist, F=Flood) |
| `Pn` | `XYZPDHRS` | 입력 신호 (X/Y/Z=리밋, P=Probe, D=Door, H=Hold, R=Resume, S=Start) |
| `WCS` | `G54` ... `G59` | 현재 작업 좌표계 |
| `Ln` | `N` | 현재 실행 라인 번호 |
| `T` | `N` | 현재 툴 번호 |
| `TLR` | `0` / `1` | TLO (Tool Length Offset) 레퍼런스 설정 여부 |
| `MPG` | `0` / `1` | MPG 모드 활성 여부 |
| `H` | `x,y` | 홈 상태 (x=홈 완료 축 비트마스크, y=homing 축 비트마스크) |
| `PWM` | `N` | PWM 출력 값 (0~255) |
| `Sc` | `XYZ` | 스케일링이 활성화된 축 |
| `Fan` | `N` | 팬 상태 (비트마스크) |
| `SD` | `state[,progress]` | SD 카드 상태 (0=비활성, 1=실행중, 2=완료; progress=진행률 %) |
| `AR` | `[interval]` | 자동 보고 활성화 (interval=보고 간격 ms, 생략 시 비활성) |
| `THC` | `voltage[,signals]` | 토치 높이 제어 (전압, 신호) |
| `In` | `N` | 보조 입력 (아날로그 등) |
| `Enc` | `x,y,z[,a,...]` | 엔코더 값 |

### 5.5 좌표계 관계

```
WPos = MPos - WCO
MPos = WPos + WCO

WCO = CoordinateSystemOrigin + G92Offset + ToolOffset
```

- `MPos`: 머신 원점(Home) 기준 절대 좌표
- `WPos`: 현재 작업 좌표계 내 좌표 (GCode에서 사용하는 좌표)
- `WCO`: G54~G59 좌표계 원점 + G92 오프셋 + 공구 오프셋의 합

---

## 6. GCode 응답 및 에러

### 6.1 성공 응답

```
ok                       # GCode 정상 처리 완료
```

### 6.2 에러/알람 응답

```
error:N                  # N = 에러 코드
ALARM:N                  # N = 알람 코드
[MSG:...]                # 정보성 메시지 (에러 아님)
[TLB:...]                # 툴 테이블 항목
```

### 6.3 Grbl 1.1 표준 에러 코드

| 코드 | 의미 |
|------|------|
| 1 | GCode 명령어가 'G', 'M', '$', 'T', 'N'으로 시작하지 않음 |
| 2 | 잘못된 값 (음수 등) |
| 3 | 잘못된 Grbl '$' 설정 |
| 4 | 음수 값이 허용되지 않음 |
| 5 | 호밍 사이클 실패 (리밋 스위치 활성화 실패) |
| 6 | 최소 스텝 펄스 시간보다 빠른 펄스 |
| 7 | EEPROM 읽기 실패 |
| 8 | GCode 명령이 길이 제한 초과 (256자) |
| 9 | 설정 값이 최대 Step Rate 초과 |
| 10 | '$' 명령 인식 실패 |
| 11 | 중간 지점이 같은 G2/G3 원호 |
| 12 | 잘못된 '$' 시스템 명령 |
| 13 | G59 이후 WCS 사용 불가 |
| 14 | GCode 블록에 G43/G49가 있지만 툴 번호(T) 누락 |
| 15 | Homing enable 설정 없이 홈잉 시도 |
| 17 | G38.x 프로빙 동작 실패 |
| 20 | GCode 블록에 지원되지 않는/잘못된 명령 |
| 22 | Feed rate가 설정되지 않음 |
| 23 | G28/G30 안전 이동 중 알람 |
| 24 | 9개 이상 축 사용 시도 |
| 33 | 모션 명령에 대상(target)이 없음 |
| 37 | G43.1 오프셋이 G49로 상쇄되지 않은 상태에서 재설정 |
| 38 | 도구 교환 모드에서 TLO 미설정 |

### 6.4 Grbl 1.1 표준 알람 코드

| 코드 | 의미 |
|------|------|
| 1 | 하드 리밋 트리거 (비상 정지) |
| 2 | 소프트 리밋 트리거 |
| 3 | 체크 모드 중 중단 |
| 4 | 초기화 실패 (파라미터 유효하지 않음) |
| 5 | 호밍 사이클 실패 |
| 6 | 모션 중 리밋 스위치 활성화 |
| 7 | 툴 체인지 실패 |
| 8 | Probe fail (프로브 접촉 없이 최대 이동 거리 도달) |
| 9 | 스핀들 알람 |
| 10 | 제어 핀 알람 |

> **참고**: grblHAL 컨트롤러는 `$EA` 명령으로 컨트롤러별 확장 알람 코드를 조회할 수 있다.

### 6.5 [MSG:] 메시지

정보성 메시지 (에러 아님). 주로 상태 알림에 사용:

```
[MSG:Tool change required]
[MSG:Program completed]
[MSG:Check mode enabled — motion disabled]
```

### 6.6 [TLB:] 툴 테이블

`$#`로 조회 가능한 툴 테이블 응답:

```
[TLB:1:0.000,0.000,5.000:6.0:Drill 6mm]
[TLB:2:0.000,0.000,12.500:3.175:End mill 1/8"]
...
ok
```

형식: `[TLB:ToolNumber:OffsetX,OffsetY,OffsetZ:Diameter:Description]`

---

## 7. 주요 시퀀스

### 7.1 접속 시퀀스 (Initialize)

```
클라이언트 연결
  ↓
← grblHAL 20230401 ['$' or '$I' for help]   ← 웰컴 메시지 (서버 → 클라이언트)
  ↓
→ $I+\r                                     ← 확장 정보 요청
← [VER:1.1f.20230401:grblHAL]
← [AXS:3:XYZ]
← [OPT:VZ,15,128,3]
← [NEWOPT:...]
← [FIRMWARE:grblHAL]
← [SIGNALS:PDHRS]
← [FANS:1]
← ok
  ↓
→ $$\r                                      ← 설정 로드
← $0=10
← $1=255
← ...
← ok
  ↓
→ 0x87 (STATUS_REPORT_ALL)                  ← 주기적 폴링 시작 (또는 $G, $# 추가)
← <Idle|...>
```

### 7.2 호밍 시퀀스

```
→ $H\r
← ok                     # 호밍 시작 확인
← <Home|MPos:...>        # (auto-reporting 활성화 시)
  ... (호밍 동작) ...
  ... (0,0,0 도달) ...
← <Idle|MPos:0,0,0|...>  # 호밍 완료
```

### 7.3 프로빙 시퀀스

```
→ G38.2 Z-10 F50\r
  ... (프로브 접촉) ...
← [PRB:-1.234,-2.345,-5.678:1]
← ok
```

`[PRB:]` 형식: `[PRB:pos_x,pos_y,pos_z:success]`
- `success`: `1`=프로브 접촉 성공, `0`=실패 (최대 이동 거리 도달, 프로브 미접촉)
- 좌표는 접촉 시점의 MPos

### 7.4 툴 체인지 시퀀스

```
  ... (GCode 실행 중 M6 도달) ...
← <Tool|MPos:...>
← [MSG:Tool change T2]
  ... (사용자가 수동 툴 교체) ...
→ 0xA3 (CMD_TOOL_ACK)\r    ← 툴 교체 완료 확인
← <Idle|MPos:...|T:2>      ← 새 툴로 복귀
  ... (GCode 계속 실행) ...
```

> **`Tool` 은 파킹이 풀릴 때까지 유지된다.** 이동의 `ok` 는 planner 가 그 이동을 받아들일 때
> 나가므로(§6.1), `T1 M6` 는 보통 **직전 이동이 아직 도는 동안** 해석된다. 그 이동이 끝났다고
> 상태를 `Idle` 로 되돌리면 송신자는 툴 체인지를 볼 수 없다 — 실제 컨트롤러도 파킹 중에는
> `Tool` 을 유지한다. (2026-10-04 `MovePlanner` 결함 수정: `SetState(Idle)` 이 `Tool` 을 덮었다.)
>
> **파킹은 리셋(`0x18`)·정지(`0x19`)로도 풀린다.** 프로그램이 끝났는데 대기 중인 줄을 붙잡고
> 있으면 줄 실행기가 영구히 멈춘다 — 시뮬레이터는 실시간 명령에는 답하면서 이후 GCode 줄을
> 조용히 삼켰다. 이 경우 보류된 줄은 `ok` 로 ack 하지 않는다(송신자가 그 줄을 받아들여졌다고
> 오해하고 계속 스트리밍하게 된다).

### 7.5 자동 보고 (Auto-reporting)

`0x8C` (CMD_AUTO_REPORTING_TOGGLE)로 활성화/비활성화:

```
→ 0x8C\r                    # 자동 보고 토글
← <Idle|...|AR:200>         # 200ms 간격 자동 보고 활성화
  ...
← <Idle|MPos:...|AR:200>    # 200ms마다 상태 보고 자동 전송
← <Idle|MPos:...|AR:200>
  ...
→ 0x8C\r                    # 다시 토글
← <Idle|...>                # AR 필드 없음 = 비활성화
```

자동 보고 활성화 시:
- 상태 변화 (Idle→Run, Run→Hold 등) 즉시 보고
- 설정된 인터벌로 주기적 보고
- `?` 또는 `0x80`/`0x87` 요청 시에도 응답

### 7.6 툴 테이블 — 길이 기록과 적용

툴 테이블은 **컨트롤러 자신의 저장소(NVS/EEPROM)에** 있다. 앱의 `tools.json` 은 다른 표이고,
그것을 저장해도 컨트롤러에는 닿지 않는다 — 길이를 컨트롤러에 남기는 문법은 `G10 L1` 하나다.

```
→ G10 L1 P7 Z-12.500\r     # 7번 공구의 길이 오프셋을 표에 기록 (Z가 툴 길이, 영구 저장)
← ok
→ G43 H7\r                 # 표에 있는 7번 공구의 길이를 적용
← ok                       #   (축은 움직이지 않는다 — 툴이 서 있는 자리의 작업 좌표가 옮겨 읽힌다)
→ G49\r                    # 적용된 툴 길이 오프셋 해제
← ok
```

- `G10 L1` 의 `L1` 만 **영구 저장**이다(grblHAL `grbl.tool_table.set_tool()`). `P` 는 툴 번호,
  `Z` 가 툴 길이, `R` 은 반경, `X`/`Y` 는 공구 오프셋이다. `L2`/`L20` 은 작업 좌표계를 쓰는 것이고
  툴 테이블과는 무관하다.
- 적용된 길이는 `WCO` 합에 들어간다(§5.5: `WCO = CoordinateSystemOrigin + G92Offset + ToolOffset`).
  그래서 `G43`/`G49` 는 툴을 움직이지 않고 작업 좌표만 옮긴다.
- `G43.1` 은 블록의 Z 워드가 곧 오프셋이라는 형태라 `H` 워드가 없다(grblHAL 은 `G43` 에 툴 번호가
  없으면 `error:14`).
- 소프트 리셋은 **적용된 오프셋만** 지운다. 표는 컨트롤러 저장소에 남는다.

---

## 8. GrblPilot.Simulator 한계

> 현재 GrblPilot.Simulator가 **의도적으로 미구현한** grblHAL 기능들.
> 가상 장치 테스트 시 이 한계를 인지해야 한다.

### 8.1 미구현 RT 명령

| 명령 | 상태 |
|------|------|
| `0x83` GCODE_REPORT | 상수 정의만, 처리 안 함 |
| `0x88` OPTIONAL_STOP_TOGGLE | 상수 정의만, 처리 안 함 |
| `0x89` SINGLE_BLOCK_TOGGLE | 상수 정의만, 처리 안 함 |
| `0x8A` FAN_TOGGLE | 상수 정의만, 처리 안 함 |
| `0x8B` MPG_MODE_TOGGLE | 상수 정의만, 처리 안 함 |
| `0xA2` PID_REPORT | 상수 정의만, 처리 안 함 |
| `0xA3` TOOL_ACK | 상수 정의만, 처리 안 함 |
| `0xA4` PROBE_CONNECTED_TOGGLE | 상수 정의만, 처리 안 함 |

### 8.2 미구현 $-시스템 명령

| 명령 | 상태 |
|------|------|
| `$ES` 설정 메타데이터 | 미구현 (정적 CSV 대체 필요) |
| `$EG` 설정 그룹 | 미구현 |
| `$EA` 알람 코드 | 미구현 |
| `$EE` 에러 코드 | 미구현 |
| `$+` 확장 설정 | 미구현 |
| `$J=` 조그 | 미구현 |
| `$SPINDLESH` | 미구현 |
| `$F*` SD 카드 명령 | 미구현 |
| `$PWD` | 미구현 |

### 8.3 미구현 GCode

| 기능 | 상태 |
|------|------|
| G2/G3 원호 보간 | 직선 근사 (실제 원호 아님) |
| G38.x 프로빙 | 미구현 |
| G73/G81-G89 고정 사이클 | 미구현 |
| G5 스플라인 | 미구현 |
| M0/M1/M2/M30 | 파싱만 하고 동작 없음 |

> **예외 — `G43`/`G49` 툴 길이 오프셋은 구현되어 있다**(§7.6): `G10 L1 Pn Z…` 가 표에 길이를 남기고,
> `G43 Hn`/`G43.1 Z…` 가 그것을 적용하며 `G49` 가 해제한다. 다만 표에 담는 것은 **길이(Z)** 뿐이다 —
> X/Y 오프셋과 R(반경) 워드는 받아도 저장하지 않는다.

### 8.4 기타 제한

- **Hold substate**: `Hold:0`/`Hold:1` 구분 없이 `Hold`만 출력
- **설정 저장 ($N=value)**: 쓰기 무시, 항상 `ok`만 반환
- **상태 머신**: Alarm 진입 경로 없음 (수동 설정 불가)
- **모션 취소**: 취소 시 위치 비례 업데이트 미구현
- **MPG 모드**: 실제 구현 없음
- **메시지 응답**: `[MSG:...]` 자발적 메시지 출력 없음
- **툴 테이블**: `[TLB:...]` 응답은 **길이만** 싣는다 — `[TLB:n:0.000,0.000,<길이>:0.000:]`.
  지름·설명은 `G10 L1` 의 어느 워드도 나르지 않으므로 시뮬레이터도 저장하지 않고, 지어내는 대신
  0 과 빈 값으로 보고한다

---

## 9. GrblPilot.Simulator 구현 매핑

| GrblPilot 소스 | GrblPilot.Simulator 파일 | 설명 |
|---|---|---|
| `GrblConstants.cs` | `GrblCommands.cs` | RT 명령 바이트 + 시스템 명령 |
| `GrblEnums.cs` | `VirtualMachine.cs` (GrblState) | 상태 enum |
| `GrblStateParser.cs` | `ResponseBuilder.cs` | BuildStatusReport() |
| `GrblFirmwareInfo.cs` | `ResponseBuilder.cs` | InfoLegacy, InfoExtended |
| `GrblSettingDetail.cs` | `ResponseBuilder.cs` | GetSettings() |
| `IGrblProtocol.cs` + `GrblProtocol.cs` | `GrblSession.cs` | 요청-응답 매칭 |
| `ICommunicationStream.cs` | `GrblSession.cs` (ReadLoopAsync) | 프레이밍 |
| `TelnetCommunicationStream.cs` | `TcpGrblServer.cs` + `GrblSession.cs` | TCP 통신 |
| `IMachineState.cs` + `MachineState.cs` | `VirtualMachine.cs` | CNC 상태 모델 |
| `IJobRunner.cs` + `JobRunner.cs` | `GCodeInterpreter.cs` + `MotionEngine.cs` | GCode 실행 |

---

## 부록 A. 전체 명령어 퀵 레퍼런스

### RT 명령 (바이트 → ASCII)
```
0x03 → EXIT          0x8C → AUTO_RPT_TOGGLE
0x18 → RESET         0x90 → FEED_OVR_RESET
0x19 → STOP          0x91 → FEED_OVR_COARSE+
0x80 → STATUS        0x92 → FEED_OVR_COARSE-
0x81 → CYCLE_START   0x93 → FEED_OVR_FINE+
0x82 → FEED_HOLD     0x94 → FEED_OVR_FINE-
0x83 → GCODE_REPORT  0x95 → RAPID_OVR_RESET
0x84 → SAFETY_DOOR   0x96 → RAPID_OVR_50%
0x85 → JOG_CANCEL    0x97 → RAPID_OVR_25%
0x87 → STATUS_ALL    0x99 → SPINDLE_OVR_RESET
0x88 → OPT_STOP_TOG  0x9A → SPINDLE_OVR_COARSE+
0x89 → SINGLE_BLK    0x9B → SPINDLE_OVR_COARSE-
0x8A → FAN_TOGGLE    0x9C → SPINDLE_OVR_FINE+
0x8B → MPG_TOGGLE    0x9D → SPINDLE_OVR_FINE-
                      0x9E → SPINDLE_STOP
                      0xA0 → FLOOD_TOGGLE
                      0xA1 → MIST_TOGGLE
                      0xA2 → PID_REPORT
                      0xA3 → TOOL_ACK
                      0xA4 → PROBE_TOGGLE
```

### $-명령 퀵 레퍼런스
```
$I     정보 (레거시)         $ES    설정 메타데이터
$I+    정보 (확장)           $EG    설정 그룹
$$     설정 조회             $EA    알람 코드
$+     확장 설정 조회        $EE    에러 코드
$G     파서 상태             $J=    조그 명령
$#     NGC 파라미터          $SPINDLESH  스핀들 정의
$N     시작 라인             $FM    SD 마운트
$X     알람 해제             $F     SD 파일 목록
$H     홈잉                  $F+    SD 전체 파일
$C     체크 모드             $FR    SD 되감기
$PWD   파일시스템 비밀번호    $F=    SD 실행
%      프로그램 경계          $FD=   SD 삭제
                              $F<=   SD 덤프
```
