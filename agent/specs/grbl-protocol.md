# Grbl / grblHAL 프로토콜 명세 (GrblPilot 기준)

> **이 문서의 목적**: GrblPilot(앱)과 GrblPilot.Simulator(시뮬레이터)가 따르는 **컨트롤러 프로토콜**을
> GitHub 원문에서 확인한 사실만으로 정리한다. 추측·기억으로 채우지 않았고, 모든 표에는
> **검증 방법**(원문 대조 스크립트 / 적합성 테스트)이 붙어 있다.
>
> - 상태: 이 문서는 **살아 있는 문서**다. 원문이 바뀌면 `agent/tools/verify-grbl-protocol.ps1` 이
>   불일치를 보고한다(§11).
> - 이 문서의 표를 고치면 §11 의 검증 루프를 반드시 함께 돌린다.

---

## 1. 범위와 출처

| 항목 | 값 |
|------|-----|
| 대상 컨트롤러 | **grblHAL**(주 대상, 시뮬레이터가 흉내내는 펌웨어)과 **클래식 Grbl v1.1**(호환 대상) |
| 수집 시점 | 2026-10-04 |
| 원문 위치(고정 커밋) | `grblHAL/core@451a539c6ed0f00499b8b48258f9aa7971fac384`, `gnea/grbl@bfb67f0c7963fe3ce4aaf8a97f9009ea5a8db36e`, `John-Schreiber/grblHAL@cee7b95bedd5bc5bc63e14f96eaf28b0d2fd4d17`(문서) |
| 라이선스 주의 | 원문(grblHAL/Grbl)은 **GPL**이다. 이 저장소(BSD)에는 **사실(바이트 값·이름·형식)만** 인용하고 원문 코드를 복제하지 않는다 |

원문 대조에 사용한 파일:

| 파일 | 용도 |
|------|------|
| `grblHAL/core:grbl.h` | 실시간 명령 바이트 정의 (§4) |
| `grblHAL/core:report.c`, `report.h` | 상태 보고 형식·상태 이름·필드 (§5) |
| `grblHAL/core:gcode.c`, `protocol.c` | 라인 처리·응답·흐름 제어 (§3, §6) |
| `grblHAL/core:planner.c`, `planner.h` | planner 버퍼 (§6) |
| `John-Schreiber/grblHAL:doc/markdown/grblHAL extensions.md` | grblHAL 확장(Tool 상태·옵션 보고) (§8) |
| `gnea/grbl:grbl/planner.h`, `planner.c`, `protocol.c` | 클래식 Grbl의 버퍼·동기화 (§6) |

---

## 2. 계층

```
송신자(GrblPilot)  ⇄  직렬/TCP 링크  ⇄  컨트롤러(Grbl/grblHAL, 또는 GrblPilot.Simulator)
```

- **라인 명령**: `\n`(또는 `\r\n`) 으로 끝나는 텍스트. 컨트롤러가 **줄 단위로** 해석하고 응답한다.
- **실시간 명령**: **1바이트**. 버퍼·모션과 무관하게 **수신 즉시** 처리된다 (§4, §6.3).
- 두 종류는 같은 링크에 섞여 흐른다. 송신자는 실시간 바이트가 라인 사이에 끼어들 수 있음을
  전제로 설계해야 한다.

---

## 3. 라인 응답

| 응답 | 의미 |
|------|------|
| `ok` | 그 줄을 **받아들였다**. 모션 줄이면 planner 버퍼에 **들어간 시점**이며, 이동이 끝난 시점이 아니다 (§6.2) |
| `error:<n>` | 그 줄을 거부했다(구문·범위·상태). 프로그램은 멈추지 않고 계속 보낼 수 있다 |
| `ALARM:<n>` | 알람 상태로 들어갔다. 모션 정지 |
| `[VER:...]`, `[OPT:...]`, `[NEWOPT:...]`, `[AXS:...]`, `[FIRMWARE:...]`, `[T:...]` | 정보/옵션 보고 (`$I+` 등) |
| `[MSG:...]` | 사람이 읽는 메시지 |
| `[PRB:...]` | 프로빙 결과 |

- `ok`/`error:` 는 **한 줄에 하나** 나온다. 여러 줄을 한 번에 보내면 응답도 순서대로 돌아온다(§6.2).
- 프로그램 구분자 `%` 와 빈 줄도 `ok` 로 응답한다.

---

## 4. 실시간 명령 (1바이트)

**검증**: `agent/tools/verify-grbl-protocol.ps1` 이 `grblHAL/core:grbl.h` 의 `#define CMD_*` 값과 아래 표를 기계적으로 대조한다.

### 4.1 grblHAL 확장 영역 (0x80 이상)

| 바이트 | 이름 | 의미 |
|--------|------|------|
| `0x80` | `CMD_STATUS_REPORT` | 상태 보고 요청 (레거시 `?` 와 동일) |
| `0x81` | `CMD_CYCLE_START` | 사이클 시작 / 재개 (레거시 `~`) |
| `0x82` | `CMD_FEED_HOLD` | 피드 홀드 (레거시 `!`) |
| `0x83` | `CMD_GCODE_REPORT` | 파서 상태 보고 (`$G`) |
| `0x84` | `CMD_SAFETY_DOOR` | 안전 도어 |
| `0x85` | `CMD_JOG_CANCEL` | 조그 취소 |
| `0x87` | `CMD_STATUS_REPORT_ALL` | 전체 실시간 보고 |
| `0x88` | `CMD_OPTIONAL_STOP_TOGGLE` | 옵션 정지 토글 |
| `0x89` | `CMD_SINGLE_BLOCK_TOGGLE` | 단일 블록 토글 |
| `0x8A` | `CMD_OVERRIDE_FAN0_TOGGLE` | 팬0 토글(코어 미구현) |
| `0x8B` | `CMD_MPG_MODE_TOGGLE` | MPG 모드 토글 |
| `0x8C` | `CMD_AUTO_REPORTING_TOGGLE` | 자동 실시간 보고 토글 |
| `0x90` | `CMD_OVERRIDE_FEED_RESET` | 피드 오버라이드 100% |
| `0x91` | `CMD_OVERRIDE_FEED_COARSE_PLUS` | 피드 +10% |
| `0x92` | `CMD_OVERRIDE_FEED_COARSE_MINUS` | 피드 -10% |
| `0x93` | `CMD_OVERRIDE_FEED_FINE_PLUS` | 피드 +1% |
| `0x94` | `CMD_OVERRIDE_FEED_FINE_MINUS` | 피드 -1% |
| `0x95` | `CMD_OVERRIDE_RAPID_RESET` | 래피드 100% |
| `0x96` | `CMD_OVERRIDE_RAPID_MEDIUM` | 래피드 50% |
| `0x97` | `CMD_OVERRIDE_RAPID_LOW` | 래피드 25% |
| `0x98` | `CMD_OVERRIDE_RAPID_EXTRA_LOW` | 래피드 초저속 |
| `0x99` | `CMD_OVERRIDE_SPINDLE_RESET` | 스핀들 오버라이드 100% |
| `0x9A` | `CMD_OVERRIDE_SPINDLE_COARSE_PLUS` | 스핀들 +10% |
| `0x9B` | `CMD_OVERRIDE_SPINDLE_COARSE_MINUS` | 스핀들 -10% |
| `0x9C` | `CMD_OVERRIDE_SPINDLE_FINE_PLUS` | 스핀들 +1% |
| `0x9D` | `CMD_OVERRIDE_SPINDLE_FINE_MINUS` | 스핀들 -1% |
| `0x9E` | `CMD_OVERRIDE_SPINDLE_STOP` | 스핀들 정지 |
| `0x9F` | `CMD_SOFT_ESTOP` | 소프트 e-stop(알람+EStop 상태) |
| `0xA0` | `CMD_OVERRIDE_COOLANT_FLOOD_TOGGLE` | 플러드 토글 |
| `0xA1` | `CMD_OVERRIDE_COOLANT_MIST_TOGGLE` | 미스트 토글 |
| `0xA2` | `CMD_PID_REPORT` | PID 보고 요청 |
| `0xA3` | `CMD_TOOL_ACK` | **수동 공구 교체 확인** (§8) |
| `0xA4` | `CMD_PROBE_CONNECTED_TOGGLE` | 프로브 연결 토글 |
| `0xB0` | `CMD_MACRO_0` | 매크로 0 실행 |
| `0xB1` | `CMD_MACRO_1` | 매크로 1 실행 |
| `0xB2` | `CMD_MACRO_2` | 매크로 2 실행 |

### 4.2 레거시(ASCII) 영역

제어 문자(grblHAL이 `CMD_*` 로 정의하는 값):

| 바이트 | 이름 | 의미 |
|--------|------|------|
| `0x03` | `CMD_EXIT` | 종료 (Ctrl-C) |
| `0x14` | `CMD_REBOOT` | 재부팅 (Ctrl-T, `0x1B`(ESC) 뒤에서만 동작) |
| `0x18` | `CMD_RESET` | 소프트 리셋 (Ctrl-X) — 즉시 정지, 알람/재초기화 |
| `0x19` | `CMD_STOP` | 정지 (Ctrl-Y) — grblHAL에 실재하는 명령 |

출력 가능한 문자(grblHAL이 문자 리터럴로 정의하는 값. 위 표와 달리 `0x..` 정의가 아니다):

| 문자 | 이름 | 의미 |
|------|------|------|
| `?` | `CMD_STATUS_REPORT_LEGACY` | 상태 보고 |
| `~` | `CMD_CYCLE_START_LEGACY` | 사이클 시작 / 재개 |
| `!` | `CMD_FEED_HOLD_LEGACY` | 피드 홀드 |
| `%` | `CMD_PROGRAM_DEMARCATION` | 프로그램 구분자 |

> **호환 주의**: 클래식 Grbl v1.1 은 **ASCII 실시간 바이트(`?`, `~`, `!`, `0x18`, `0x84`, `0x85`,
> `0x90`~`0x9D`, `0xA0`, `0xA1`)만** 안다. `0x80`~`0x8C` 확장 영역은 **grblHAL 고유**이므로
> (grblHAL 원문에도 "TODO: use 0x05 ctrl-E … instead?" 같은 주석이 달려 있다) 클래식 Grbl 에게
> `0x81`/`0x82` 를 보내면 명령이 아니라 **줄 문자로 섞여 들어간다**. 펌웨어를 구분해 보내야 한다.

---

## 5. 상태 보고

형식(필드 순서는 컨트롤러가 정한다. 송신자는 **키로** 해석해야 한다):

```
<상태|필드:값|필드:값|...>
```

**검증**: 검증 스크립트가 `grblHAL/core:report.c` 의 상태 문자열과 필드 이름을 아래 표와 대조한다.

### 5.1 상태 이름

| 문자열 | 의미 |
|--------|------|
| `Idle` | 유휴 |
| `Run` | 프로그램/모션 실행 중 |
| `Hold:0` / `Hold:1` | 피드 홀드. `0`=감속 완료, `1`=감속 중 |
| `Jog` | 조그 중 |
| `Home` | 호밍 중 |
| `Alarm:<n>` | 알람 (코드 번호) |
| `Check` | 체크 모드(`$C`) |
| `Door:0`~`Door:3` | 안전 도어(파킹 단계) |
| `Sleep` | 슬립 |
| `Tool` | **수동 공구 교체 대기** (§8) |

### 5.2 필드

| 키 | 의미 |
|----|------|
| `MPos:x,y,z` | 기계 좌표 **현재** 위치 (§7.1) |
| `WPos:x,y,z` | 작업 좌표 현재 위치 (`settings.status_report.machine_position` 에 따라 `MPos` 와 택일) |
| `Bf:<planner>,<rx>` | planner 여유 블록 수, RX 버퍼 여유 (흐름 제어, §6.2) |
| `FS:<feed>,<rpm>` | 현재 피드/회전수 (`F:` 만 보고하는 컨트롤러도 있다) |
| `WCO:x,y,z` | 작업 좌표계 오프셋 |
| `Ov:<feed>,<rapid>,<spindle>` | 오버라이드 비율 |
| `A:<문자열>` | 액세서리 상태(예: `S` 스핀들 CW, `C` CCW, `F` 플러드, `M` 미스트, `T` 공구 교체 중) |
| `Pn:<문자열>` | 입력 핀 상태 |

---

## 6. 흐름 제어와 planner

### 6.1 planner 버퍼

- 컨트롤러는 들어온 모션 줄을 **planner 버퍼**에 쌓고, 실행은 그보다 앞서 진행된다.
- 클래식 Grbl 의 깊이는 `BLOCK_BUFFER_SIZE`(기본 15, `VARIABLE_SPINDLE` 정의 시 16)이다.
  **검증**: 검증 스크립트가 `gnea/grbl:grbl/planner.h` 의 정의와 대조한다.
- 버퍼가 가득 찼는지는 `plan_check_full_buffer()`(=  head 와 tail 이 만나는가)로 판단한다.

### 6.2 `ok` 와 흐름 제어 (보내는 쪽 규칙)

1. **`ok` 는 "받아들였다"이고, 실행 완료가 아니다.** 따라서 `ok` 를 기다리며 한 줄씩 보내는
   송신자는 **버퍼 깊이만큼 앞서** 나갈 수 있다(느린 이동 하나가 스트림 전체를 막지 않는다).
2. 컨트롤러는 버퍼에 자리가 없으면 **다음 줄을 받아들이지 않는다**(`ok` 를 주지 않는다).
   grblHAL 은 흐름 제어가 필요한 상황에서 `Status_FlowControlOutOfMemory` 를 쓴다.
3. 송신자는 `Bf:` 의 첫 값(planner 여유)을 보고 너무 앞서 보내지 않도록 조절할 수 있다.
   `ok` 를 기다리는 방식만으로도 정확하지만, 그 경우 진행 표시는 실행이 아니라 **전송**을
   반영한다는 점을 알아야 한다.

### 6.3 실시간 명령은 모션에 막히지 않는다

실시간 바이트는 **수신 즉시** 처리된다. 즉 컨트롤러가 긴 이동을 실행하는 중에도 `?`(상태),
`!`(피드 홀드), `~`(재개), Ctrl-X(리셋)가 **즉시** 반영된다. 이것이 "이동 중 라이브 상태"의
근거다. (원문 주석: 실시간 명령은 "picked off directly from the incoming stream … work even
while the machine is busy executing G-code".)

---

## 7. 모션 의미

### 7.1 위치는 실시간 값이다

상태 보고의 `MPos`/`WPos` 는 **보고 시점의 현재 위치**다(이동이 끝난 뒤의 값이 아니다).
컨트롤러는 스텝 생성기/보간기의 진행을 그대로 보고한다. 따라서 송신자는 이동 중에도
도구 위치가 서서히 움직이는 것을 볼 수 있다.

### 7.2 상태 전이(요약)

| 전이 | 조건 |
|------|------|
| `Idle` → `Run` | 모션 줄 수용 후 실행 시작 |
| `Run` → `Idle` | **planner 가 비었을 때**(개별 줄마다가 아니다) |
| `Run` → `Tool` | 프로그램 실행 중 `M6` (수동 공구 교체, §8) |
| `Run` → `Hold:1` → `Hold:0` | 피드 홀드: 감속 후 현재 위치에서 정지 |
| `Hold:0` → `Run` | 사이클 시작(`~`/`0x81`)으로 **남은 이동을 이어서** 재개 |
| 어느 상태 → `Alarm:<n>` | 소프트 리셋·한계 초과 등 |

### 7.3 피드 홀드 / 재개 / 리셋

- 피드 홀드는 **현재 위치에서** 멈춘다(이동 끝점으로 점프하지 않는다).
- 재개하면 **남은 구간**을 이어서 마친다.
- 소프트 리셋은 모션을 즉시 끊고 위치는 그대로 둔다(필요하면 `$X` 로 알람 해제).
- 리셋과 알람은 **프로그램이 끝났다**는 뜻이다: 컨트롤러는 보낸 줄을 다시 ack 하지 않으므로
  송신자는 잡을 멈춰야 한다(그냥 두면 ack 타임아웃만큼 "실행 중"으로 보인다). 리셋은 컨트롤러가
  **배너를 다시 보내는 것**이 유일한 통지이고, 그 배너가 없더라도 리셋을 보낸 쪽은 알고 있다.
  파킹된 `M6` 도 리셋·정지와 함께 버려진다(§8) — 안 그러면 대기 중인 줄이 영영 남는다.
- 반대로 **홀드(`Hold`)와 안전문(`Door`)은 프로그램이 끝난 것이 아니다**: 컨트롤러가 그 자리에서
  서서 사이클 시작까지 ack 를 붙잡을 뿐이다. 송신자는 잡을 "일시정지"로 보여 주고 기다려야 한다
  (ack 타임아웃으로 실패 처리하면 안 된다).

### 7.4 조그

- `$J=G91 X10 F1000` 형태의 라인 명령으로 실행된다. 조그도 **모션**이므로 planner 를 거치고,
  조그 중 상태는 `Jog`, 위치는 라이브로 보고된다.
- 취소는 `0x85`(조그 취소)다. **grblHAL 은 `STATE_JOG` 에서 피드 홀드(`!`/`0x82`)를 무시한다** — 조그 중 홀드를 보내도 `Jog` 가 유지된다(2026-11-14 실기). 송신기는 조그 정지에 `0x85` 를 쓴다.

---

## 8. 수동 공구 교체 (grblHAL)

원문(`grblHAL extensions.md`) 인용:

> After the sender application receives a `Tool` state RT report it should suspend sending further
> blocks and acknowledge by sending `0xA3 (CMD_TOOL_ACK)`. Grbl will then switch to a secondary
> input buffer allowing jogging commands etc, this until a cycle start is issued. Upon receiving the
> cycle start command grbl will revert to the primary input buffer and resume normal processing.

절차(송신자 기준):

1. 프로그램이 `M6` 를 실행하면 컨트롤러는 `Tool` 상태를 보고하고 **`M6` 줄의 `ok` 를 보류**한다.
2. 송신자는 더 보내지 않고 안내를 띄운다. (이때 조그는 보조 버퍼로 허용된다.)
3. 운전자가 공구를 교체하고 **`0xA3`** 를 보낸다.
4. 이어서 **사이클 시작(`~`/`0x81`)** 을 보내야 주 버퍼로 돌아와 프로그램이 재개된다.
   → **`0xA3` 만으로는 재개되지 않는다.**
5. `NEWOPT:` 보고에 `TC`(수동 M6 지원)·`ATC`(자동) 플래그가 실린다.

---

## 9. 주요 라인 명령 (그 밖)

| 명령 | 의미 |
|------|------|
| `$$`, `$+` | 설정 조회(값) |
| `$ES`, `$EG` | 설정 메타데이터/그룹 (grblHAL) |
| `$#` | 좌표계·오프셋 보고 (`G54`~`G59`, `G28`, `G30`, `G92`, 공구장) |
| `$G` | 파서 모달 상태 보고 |
| `$I`, `$I+` | 펌웨어 정보(확장 포함) |
| `$X` | 알람 해제 |
| `$H` | 호밍 |
| `$J=` | 조그 |
| `$RST=$`, `$RST=*` | 설정 초기화 (grblHAL) |
| `$N` | 시작 블록 조회 |
| `$EA`, `$EE` | 알람/에러 코드 목록 (grblHAL) |
| `G38.2`, `G38.4` | 프로빙 — 접촉까지 / 이탈까지 (§9.1) |
| `%` | 프로그램 구분자 |

> **이 프로젝트는 SD 카드 명령을 구현하지 않는다**(2026-10-08, 사용자 결정): `$F`, `$F+`, `$FM`, `$FR`,
> `$F=`, `$FD=`, `$F<=`. 앱에 SD 화면도 서비스도 없고, 시뮬레이터도 파일시스템을 두지 않으므로 `$F*`
> 에 `error:20` 을 돌려준다 — 한 일이 없는 명령이 `ok` 로 인용되지 않게 하기 위해서다.

자동 보고: `0x8C` 로 토글하며, 활성화되면 컨트롤러가 주기적으로 상태 보고를 **밀어준다**
(폴링 `?` 없이도 최신 상태가 온다).

### 9.1 `G38.x` — 프로빙

프로브는 **명령한 끝점까지 가는 이동이 아니다**: 프로브 신호가 들어오는 순간 컨트롤러가 그 자리에서
멈춘다. 그래서 주어진 거리는 **목적지가 아니라 상한**이다.

| 코드 | 의미 |
|------|------|
| `G38.2 <축><거리> F<이송>` | 접촉까지 이동(터치오프). 끝까지 가도 신호가 없으면 `ALARM:5`, 이동 전부터 신호하고 있으면 `ALARM:4` |
| `G38.4 …` | 이탈까지 이동 — 접촉이 끊기는 순간 멈춘다(툴세터에서 물러나기). 실패는 같은 두 알람 |
| `G38.3`/`G38.5` | 같은 동작이되 실패를 알람 대신 `[PRB:…:0]` 으로 보고하고 계속 간다 |

- 성공하면 `[PRB:<x>,<y>,<z>:1]` 이 **먼저** 나가고 그다음 `ok` 다 — 프로빙은 **동기 블록**이라
  인용이 이동이 끝난 뒤에 온다. 실패하면 `[PRB:…]` 없이 알람만 나가고 컨트롤러는 알람 상태로
  잠긴다(`$X` 로 풀어야 한다).
- 보고되는 위치는 **기계 좌표**이고, 그 값은 멈춘 지점이다(명령한 끝점이 아니다).
- 거리 모드·단위는 같은 블록의 모달 워드가 정한다 — `G91 G38.2 Z-10` 이 상대 프로브다. 모달이므로
  그 줄 **이후에도 남는다**: 그래서 보내는 쪽은 프로브 직후 `G90` 을 되돌려 놓는다.
- 프로브 신호 자체의 상태(`Pn:P` 필드)는 이 구현도, 시뮬레이터도 보고하지 않는다.

구현: `GrblPilot.Core/Probing/`(명령·결과·실행기) · `GrblPilot.Simulator/GCodeInterpreter.ExecuteProbeAsync`.
시뮬레이터의 접촉면은 `ProbeSurfaceX/Y/Z` 설정이다(`GrblPilot.Simulator/README.md`).

---

## 10. 이 프로젝트의 매핑

| 프로토콜 요소 | GrblPilot 구현 | GrblPilot.Simulator 구현 |
|----------------|-----------------|---------------------|
| 실시간 바이트 상수 | `GrblPilot.Core/Grbl/GrblConstants.cs` | `GrblPilot.Simulator/GrblCommands.cs` |
| 라인 수신·실행 | `IControllerProtocol`/`GrblProtocol` — 중립 계약(`GrblPilot.Core.Protocol`), 대화 직렬화: `ICommandArbiter` | `GrblSession`: 읽기 루프는 대기열에 넣기만, 실행은 별도 실행기 |
| 상태 보고 파싱 | `GrblStateParser` | `ResponseBuilder.BuildStatusReport` |
| 흐름 제어·planner | `GCodeStreamer`(줄 단위 `ok` 대기) | `MovePlanner`(버퍼 깊이·라이브 위치·홀드/재개, §6·§7) |
| 공구 교체 | `JobRunner.ResumeAsync` — `0xA3` 뒤 **사이클 시작**까지 전송 | `GrblSession` `0xA3` 보류 해제는 사이클 시작에서 |
| 프로그램 중단 | `JobRunner` 가 `AlarmReceived`/`ResetReceived` 를 구독해 실행을 즉시 끝낸다(알람=Error, 리셋=Idle) | 리셋·정지가 파킹된 `M6` 도 함께 버린다 |
| 명세 적합성 테스트 | `GrblPilot.UnitTests` (`JobRunnerTests` 등) | `GrblPilot.Simulator.Tests/ProtocolConformanceTests.cs`(6건) |

> 시뮬레이터는 이 명세에 맞춰 2026-10-04에 `MovePlanner` 구조로 개편되었고, 적합성 테스트 6건이
> 그 동작을 고정한다(조치 내역은 git 이력에 있다). 같은 날 실기 경로(E2E)에서
> 드러난 두 결함 — 파킹 중 상태를 이동 종료가 덮던 문제, 리셋/정지가 파킹을 풀지 못하던 문제 —
> 도 함께 고쳤다(`GrblPilot.Simulator.Tests`).

---

## 11. 검증 루프

이 문서는 **두 겹**으로 검증된다. 문서만 고치고 끝내지 않는다.

### 11.1 문서 ↔ 원문 대조 (스크립트)

```
pwsh agent/tools/verify-grbl-protocol.ps1            # 온라인: GitHub 원문 재수집 후 표 대조
pwsh agent/tools/verify-grbl-protocol.ps1 -Offline   # 오프라인: 저장소 안의 상수와만 대조
```

검사 항목:

| # | 검사 | 출처 |
|---|------|------|
| 1 | §4.1 실시간 바이트 값 | `grblHAL/core:grbl.h` (`#define CMD_*`) |
| 2 | §5.1 상태 이름 | `grblHAL/core:report.c` |
| 3 | §5.2 필드 이름 | `grblHAL/core:report.c` |
| 4 | §8 공구 교체 절차 문구 | `John-Schreiber/grblHAL:doc/markdown/grblHAL extensions.md` |
| 5 | §6.1 planner 깊이 | `gnea/grbl:grbl/planner.h` |
| 6 | §4·§7 의 시뮬레이터 상수 일치 | `GrblPilot.Simulator/GrblCommands.cs` (오프라인 가능) |

### 11.2 문서 ↔ 시뮬레이터 대조 (적합성 테스트)

```
dotnet test GrblPilot.Simulator.Tests --filter ProtocolConformance
```

§6.2(`ok` 시점)·§6.3(모션 중 실시간)·§7.1(라이브 위치)·§7.3(홀드/재개)·§8(공구 교체)을
**실행되는 테스트**로 고정한다. 문서가 말하는 동작과 시뮬레이터가 다르면 이 테스트가 실패한다.

### 11.3 문서를 고칠 때

1. 원문 확인 → 이 문서 수정
2. `pwsh agent/tools/verify-grbl-protocol.ps1` (불일치 0)
3. `dotnet test GrblPilot.Simulator.Tests --filter ProtocolConformance`
4. `dotnet test GrblPilot.UnitTests` / `GrblPilot.IntegrationTests` / `GrblPilot.E2ETests`
