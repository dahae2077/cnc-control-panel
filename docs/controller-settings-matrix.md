# 컨트롤러 설정(`$`) 전체 매트릭스

펌웨어 소스 코드와 `GrblPilot` 카탈로그를 직접 대조해 정리한 컨트롤러 `$` 설정 전체 매트릭스입니다.

## 1. 조사 출처

| 구분 | 경로 | 비고 |
| --- | --- | --- |
| 펌웨어 코어 열거형 | `GrblHAL Board Project/src/grbl/settings/settings.h` | `setting_id_t` 전체 정의 |
| 펌웨어 코어 테이블/설명 | `GrblHAL Board Project/src/grbl/settings/settings.c` | `setting_detail[]`, `setting_descr[]` |
| 펌웨어 플러그인 | `src/plugins/networking/wiznet/enet.c`, `src/grbl/hal/ioports.c`, `src/grbl/comms/modbus_rtu.c`, `src/grbl/comms/canbus.c`, `src/grbl/peripherals/spindle_control.c`, `src/plugins/io/eventout.c`, `src/plugins/motion/homing_pulloff.c`, `src/plugins/networking/modbus/client.c`, `src/plugins/tooling/probe_relays.c`, `src/plugins/ui/fans/fans.c`, `src/plugins/ui/keypad/keypad.c` | 옵션/드라이버 설정 |
| Pilot 카탈로그 | `GrblPilot.Core/Grbl/GrblSettingCatalog.cs` | 명시 102개 + 축 반복(`$100`~`$195`) |
| Pilot 다국어 | `GrblPilot.App/Locale/Strings.ko-KR.xaml`, `Strings.en-US.xaml` | 한/영 이름·설명 |
| Pilot 시뮬레이터 | `GrblPilot.Simulator/ResponseBuilder.cs` | `$$` 응답 31개 |

> 참고: 카탈로그에 **없는** 설정이 실기 컨트롤러에서 응답으로 들어오면 `GrblSettingCatalog.ResolveGroupKey`가 `General`(일반)로 떨어뜨리고 `Description`은 빈 값으로 표시됩니다. (`$56`이 `일반`에 설명 없이 뜬 이유)

---

## 2. 안 쓰는 값 / 제외 / 조건부 / 폐기 항목 (별도 정리)

### 2.1 사용자 지시로 제외·수정된 항목

| ID | 펌웨어 심볼 | 펌웨어 명칭 | 현재 Pilot 상태 | 비고 |
| --- | --- | --- | --- | --- |
| **`$307`** | `Setting_WebSocketPort` | Websocket port | **UI 숨김** (`HiddenSettingIds`) | 지원 계획 없음. 카테고리 트리·목록·검색에서 숨김. 내보내기/가져오기 시 값 유실 방지를 위해 내부 `Settings` 테이블에는 유지. |
| **`$305`** | `Setting_TelnetPort` | Telnet port | **명칭 변경: `TCP 포트` / `TCP port`** | Raw TCP G코드 스트리밍 포트로 표시. |
| **`$302`** | `Setting_IpAddress` | IP Address | **조건부 비활성** | `$301`(IP 할당 모드)이 `0`(고정 IP)이 아닌 경우(`1`=DHCP, `2`=AutoIP) UI에서 비활성화. |
| **`$303`** | `Setting_Gateway` | Gateway | **조건부 비활성** | 위와 동일 (`$301 != 0`이면 비활성화). |
| **`$304`** | `Setting_NetMask` | Netmask | **조건부 비활성** | 위와 동일 (`$301 != 0`이면 비활성화). |

### 2.2 펌웨어상 폐기(Deprecated) / 주석 처리 / 예약 항목

| ID | 펌웨어 심볼 | 상태 | 비고 |
| --- | --- | --- | --- |
| `$7` | `Setting_SpindlePWMBehaviour` | **Deprecated** | `$9` (`Setting_SpindlePWMOptions`)로 대체됨. |
| `$60` (별칭) | `Setting_RestoreOverrides` | **Deprecated** | `Setting_EndProgramActions`로 통합됨. |
| `$373` | `Settings_IoPort_OD_Enable` | **주석 처리** | `ioports.c`에서 비활성화됨. |
| `$482` | `Setting_TimeZoneOffset` | **주석 처리** | `settings.c`에서 비활성화됨. |
| `$672` | `Setting_Reserved672` | **예약** | 미사용. |
| `$683`~`$689` | (미정의) | **예약** | Sienci 예약 영역. |
| `$773`~`$779` | (미정의) | **예약** | 스핀들 오프셋 예약 영역. |
| `$900`~`$999` | (미정의) | **예약** | 자동 공구 교체(ATC) 예약 영역. |

### 2.3 Pilot 정책상 미지원·사용 계획 확인 필요 항목 (플러그인/통신)

| 범위 | 펌웨어 항목 | 용도 | 현재 Pilot 카탈로그 |
| --- | --- | --- | --- |
| `$70` | `Setting_NetworkServices` | 네트워크 서비스 비트마스크(Telnet/WebSocket/HTTP/FTP/mDNS 등) | 미등록 |
| `$71`~`$72` | `Setting_BlueTooth*` | Bluetooth 이름/서비스 | 미등록 |
| `$73`~`$79`, `$310`~`$328`, `$337` | `Setting_Wifi*`, `*_2`, `*_3` | Wi-Fi AP/STA 설정 | 미등록 |
| `$308` | `Setting_FtpPort` | FTP 포트 | 미등록 |
| `$330`~`$331` | `Setting_AdminPassword`, `UserPassword` | WebUI 인증 비밀번호 | 미등록 |
| `$332`~`$336` | `Setting_NTPServerURI*`, `Timezone`, `DSTActive` | NTP 시간 동기화 | 미등록 |
| `$396`~`$397` | `Setting_WebUiTimeout`, `WebUiAutoReportInterval` | WebUI 타임아웃/보고 주기 | 미등록 |
| `$530`~`$533` | `Setting_MQTTBroker*` | MQTT 브로커 접속 정보 | 미등록 |
| `$535` | `Setting_NetworkMAC` | 이더넷 MAC 주소 | 미등록 |

---

## 3. 코어 설정 전체 매트릭스 (`settings.c`)

범례 — **Pilot**: `O`(카탈로그+한/영 설명 있음), `X`(미등록 → `일반`에 설명 없음), `숨김`(UI 숨김) / **Sim**: 시뮬레이터 `$$` 응답 여부

### 3.1 스테퍼 & 타이밍 (`Group_Stepper`)

| ID | 펌웨어 심볼 | 단위/타입 | 펌웨어 명칭 및 설명 | Pilot | Sim |
| --- | --- | --- | --- | --- | --- |
| `$0` | `Setting_PulseMicroseconds` | µs / **int (정수)** | Step pulse time — 스텝 펄스 폭 | O | O |
| `$1` | `Setting_StepperIdleLockTime` | ms / **int (정수)** | Step idle delay — 정지 후 모터 여자 유지(255=상시 유지) | O | O |
| `$2` | `Setting_StepInvertMask` | axis mask | Step pulse invert — 스텝 펄스 극성 반전 | O | O |
| `$3` | `Setting_DirInvertMask` | axis mask | Step direction invert — 이동 방향 반전 | O | O |
| `$4` | `Setting_InvertStepperEnable` | axis mask | Invert stepper enable output(s) — 인에이블 극성 반전 | O | O |
| `$8` | `Setting_GangedDirInvertMask` | bitfield | Ganged axes direction invert — 갱드 보조 모터 방향 반전 | O | - |
| `$29` | `Setting_PulseDelayMicroseconds` | µs / **int (정수)** | Pulse delay — 방향 변경 후 스텝 펄스 지연(최대 20µs) | O | - |
| `$37` | `Setting_SteppersEnergize` | axis mask | Steppers to keep enabled — 정지 중 여자 유지 축 | O | - |
| `$376` | `Settings_RotaryAxes` | bitfield | Rotary axes — 회전축 지정 (4축 이상) | **X** | - |
| `$538` | `Setting_RotaryWrap` | bitfield | Fast rotary go to G28 — 회전축 최단 G28 복귀 (4축 이상) | **X** | - |
| `$680` | `Setting_StepperEnableDelay` | ms / int16 | Stepper enable delay — 인에이블 후 첫 스텝 지연(0~500) | O | - |
| `$742` | `Setting_MotorWarningsEnable` | axis mask | Motor warning inputs enable — 모터 경고 입력 활성 | O | - |
| `$743` | `Setting_MotorWarningsInvert` | axis mask | Invert motor warning inputs — 모터 경고 입력 반전 | O | - |
| `$744` | `Setting_MotorFaultsEnable` | axis mask | Motor fault inputs enable — 모터 폴트 입력 활성 | O | - |
| `$745` | `Setting_MotorFaultsInvert` | axis mask | Invert motor fault inputs — 모터 폴트 입력 반전 | O | - |

### 3.2 제어 신호 / 절삭유 / 리밋 / 호밍 / 프로빙

| ID | 펌웨어 심볼 | 펌웨어 그룹 | 단위/타입 | 펌웨어 명칭 및 설명 | Pilot | Sim |
| --- | --- | --- | --- | --- | --- | --- |
| `$5` | `Setting_LimitPinsInvertMask` | Limits | axis mask | Invert limit inputs — 리밋 입력 극성 반전 | O | O |
| `$6` | `Setting_InvertProbePin` | Probing | bitfield | Invert probe inputs — 프로브 입력 반전 | O | O |
| `$14` | `Setting_ControlInvertMask` | Control signals | bitfield | Invert control inputs — 제어 입력 반전 | O | - |
| `$15` | `Setting_CoolantInvertMask` | Coolant | bitfield | Invert coolant outputs — 절삭유 출력 반전 | O | - |
| `$17` | `Setting_ControlPullUpDisableMask` | Control signals | bitfield | Pullup disable control inputs — 제어 입력 풀업 해제 | O | - |
| `$18` | `Setting_LimitPullUpDisableMask` | Limits | axis mask | Pullup disable limit inputs — 리밋 입력 풀업 해제 | O | - |
| `$19` | `Setting_ProbePullUpDisable` | Probing | bitfield | Pullup disable probe inputs — 프로브 입력 풀업 해제 | O | - |
| `$20` | `Setting_SoftLimitsEnable` | Limits | bool | Soft limits enable — 소프트 리밋 사용 | O | O |
| `$21` | `Setting_HardLimitsEnable` | Limits | xbitfield | Hard limits enable — 하드 리밋(Enable, Strict, 회전축 제외) | O | O |
| `$22` | `Setting_HomingEnable` | Homing | xbitfield | Homing cycle — 호밍 사이클 및 옵션 | O | O |
| `$23` | `Setting_HomingDirMask` | Homing | axis mask | Homing direction invert — 호밍 방향 반전 | O | O |
| `$24` | `Setting_HomingFeedRate` | Homing | mm/min | Homing locate feed rate — 2차 정밀 탐색 속도 | O | O |
| `$25` | `Setting_HomingSeekRate` | Homing | mm/min | Homing search seek rate — 1차 고속 탐색 속도 | O | O |
| `$26` | `Setting_HomingDebounceDelay` | Homing | ms | Homing switch debounce delay — 디바운스 지연 | O | O |
| `$27` | `Setting_HomingPulloff` | Homing | mm | Homing switch pull-off distance — 풀오프 거리 | O | O |
| `$43` | `Setting_HomingLocateCycles` | Homing | int8 (1~128) | Homing passes — 호밍 반복 횟수 | O | - |
| `$44` | `Setting_HomingCycle_1` | Homing | axis mask | Axes homing, first phase — 1단계 호밍 축 | O | - |
| `$45` | `Setting_HomingCycle_2` | Homing | axis mask | Axes homing, second phase — 2단계 호밍 축 | O | - |
| `$46` | `Setting_HomingCycle_3` | Homing | axis mask | Axes homing, third phase — 3단계 호밍 축 | O | - |
| `$47` | `Setting_HomingCycle_4` | Homing | axis mask | Axes homing, fourth phase — 4단계 호밍 축 (4축 이상) | O | - |
| `$48` | `Setting_HomingCycle_5` | Homing | axis mask | Axes homing, fifth phase — 5단계 호밍 축 (5축 이상) | O | - |
| `$49` | `Setting_HomingCycle_6` | Homing | axis mask | Axes homing, sixth phase — 6단계 호밍 축 (6축 이상) | O | - |
| `$65` | `Setting_ProbingFlags` | Probing | bitfield | Probing options — 피드 오버라이드/소프트 리밋/툴세터 자동선택/보호 | O | - |
| `$347` | `Setting_DualAxisLengthFailPercent` | Dual axis | % (0~100) | Dual axis length fail — 듀얼 축 길이 오차 허용 비율 | O | - |
| `$348` | `Setting_DualAxisLengthFailMin` | Dual axis | mm | Dual axis length fail min — 최소 오차 거리 | O | - |
| `$349` | `Setting_DualAxisLengthFailMax` | Dual axis | mm | Dual axis length fail max — 최대 오차 거리 | O | - |
| `$671` | `Setting_HomePinsInvertMask` | Limits | axis mask | Invert home inputs — 전용 홈 입력 극성 반전 | O | - |
| `$673` | `Setting_CoolantOnDelay` | Coolant | s (0.5~20) | Coolant on delay — 절삭유 시작 지연 | O | - |

### 3.3 파킹 / 안전문 (`Group_SafetyDoor`) & 조깅 (`Group_Jogging`)

| ID | 펌웨어 심볼 | 펌웨어 그룹 | 단위/타입 | 펌웨어 명칭 및 설명 | Pilot | Sim |
| --- | --- | --- | --- | --- | --- | --- |
| `$40` | `Setting_JogSoftLimited` | Jogging | bool | Limit jog commands — 호밍된 축 조그 소프트 리밋 | O | - |
| `$41` | `Setting_ParkingEnable` | Parking/Safety door | xbitfield | Parking cycle — 파킹 사용 여부/옵션 | O | - |
| `$42` | `Setting_ParkingAxis` | Parking/Safety door | radio (X/Y/Z) | Parking axis — 파킹 수행 축 | O | - |
| **`$56`** | `Setting_ParkingPulloutIncrement` | Parking/Safety door | **mm / float** | **Parking pull-out distance — 안전문/파킹 시 증분 후퇴·복귀 거리 (기본 5.0)** | O | - |
| `$57` | `Setting_ParkingPulloutRate` | Parking/Safety door | mm/min | Parking pull-out rate — 풀아웃/플런지 저속 이송 속도 | O | - |
| `$58` | `Setting_ParkingTarget` | Parking/Safety door | mm | Parking target — 파킹 목표 절대 기계 좌표 | O | - |
| `$59` | `Setting_ParkingFastRate` | Parking/Safety door | mm/min | Parking fast rate — 목표 지점 고속 이동 속도 | O | - |
| `$61` | `Setting_DoorOptions` | Parking/Safety door | bitfield | Safety door options — 유휴 시 무시, 절삭유 유지 | O | - |
| `$392` | `Setting_DoorSpindleOnDelay` | Parking/Safety door | s (0.5~60) | Spindle on delay — 도어 복귀 시 스핀들 지연 | O | - |
| `$393` | `Setting_DoorCoolantOnDelay` | Parking/Safety door | s (0.5~20) | Coolant on delay — 도어 복귀 시 절삭유 지연 | O | - |

### 3.4 일반 / 상태 보고 / 동작 모드 (`Group_General`)

| ID | 펌웨어 심볼 | 단위/타입 | 펌웨어 명칭 및 설명 | Pilot | Sim |
| --- | --- | --- | --- | --- | --- |
| `$10` | `Setting_StatusReportMask` | bitfield | Status report options — 실시간 상태 보고 포함 항목 | O | O |
| `$11` | `Setting_JunctionDeviation` | mm / float | Junction deviation — 코너링 허용 편차 | O | O |
| `$12` | `Setting_ArcTolerance` | mm / float | Arc tolerance — 원호 분할 허용 오차 | O | O |
| `$13` | `Setting_ReportInches` | bool | Report in inches — 인치 단위 보고 | O | O |
| `$28` | `Setting_G73Retract` | mm / float | G73 Retract distance — G73 펙 드릴 후퇴 거리 | O | - |
| `$32` | `Setting_Mode` | radio (0/1/2) | Mode of operation — 일반 밀링/레이저/선반 | O | O |
| `$39` | `Setting_EnableLegacyRTCommands` | bool | Enable legacy RT commands — `?`, `!`, `~` 허용 | O | - |
| `$60` | `Setting_EndProgramActions` | bitfield | End program actions — M2/M30 시 오버라이드/G54 복원 | O | - |
| `$62` | `Setting_SleepEnable` | bool | Sleep enable — 슬립 모드 활성 | O | - |
| `$63` | `Setting_HoldActions` | bitfield | Feed hold actions — 홀드 중 레이저 끔/재개 시 복원/최소 RPM | O | - |
| `$64` | `Setting_ForceInitAlarm` | bool | Force init alarm — 콜드 리셋 후 알람 상태로 시작 | O | - |
| `$384` | `Setting_DisableG92Persistence` | bool | Disable G92 persistence — G92 비영속화 | O | - |
| `$398` | `Setting_PlannerBlocks` | int16 (30~1000) | Planner buffer blocks — 플래너 버퍼 블록 수 | O | - |
| `$481` | `Setting_AutoReportInterval` | ms (100~1000, 0=끔) | Autoreport interval — 자동 상태 보고 주기 | O | - |
| `$484` | `Setting_UnlockAfterEStop` | bool | Unlock required after E-Stop — 비상정지 해제 후 `$X` 필수 | O | - |
| `$486` | `Setting_OffsetLock` | bitfield | Lock coordinate systems — G59.1/G59.2/G59.3 변경 잠금 | O | - |
| `$534` | `Setting_NGCDebugOut` | bool | Output NGC debug messages — `(debug, ...)` 출력 | O | - |
| `$650` | `Setting_FSOptions` | bitfield | File systems options — SD 자동 마운트, LittleFS 숨김, 계층 목록 | O | - |
| `$676` | `Setting_ResetActions` | bitfield | Reset actions — 소프트 리셋 시 초기화 대상 | O | - |
| `$700` | `Setting_SubroutineOptions` | bitfield | Subroutine options — M98 사전 스캔 | O | - |
| `$701` | `Setting_RotaryOptions` | bitfield | Rotary options — 이송속도 보정/미터법 복원 (4축 이상) | O | - |

> 참고: `$486`의 기존 오표기(*"리셋 후 잠금 / Unlock after reset"*)는 `Setting_OffsetLock`(G59.1/G59.2/G59.3 변경 잠금 비트필드)로 수정 완료했습니다.

### 3.5 스핀들 & 스핀들 동기 (`Group_Spindle`, `Group_Spindle_Sync`)

| ID | 펌웨어 심볼 | 단위/타입 | 펌웨어 명칭 및 설명 | Pilot | Sim |
| --- | --- | --- | --- | --- | --- |
| `$9` | `Setting_SpindlePWMOptions` | xbitfield | PWM spindle options — PWM 출력/RPM 제어/램핑 | O | - |
| `$16` | `Setting_SpindleInvertMask` | bitfield | Invert spindle signals — 스핀들 출력 신호 반전 | O | - |
| `$30` | `Setting_RpmMax` | RPM | Maximum spindle speed — 최대 회전수 | O | O |
| `$31` | `Setting_RpmMin` | RPM | Minimum spindle speed — 최소 회전수 | O | O |
| `$33` | `Setting_PWMFreq` | Hz | Spindle PWM frequency — PWM 주파수 | O | - |
| `$34` | `Setting_PWMOffValue` | % (0~100) | Spindle PWM off value — 정지 시 듀티비 | O | - |
| `$35` | `Setting_PWMMinValue` | % (0~100) | Spindle PWM min value — 최소 속도 듀티비 | O | - |
| `$36` | `Setting_PWMMaxValue` | % (0~100) | Spindle PWM max value — 최대 속도 듀티비 | O | - |
| `$38` | `Setting_SpindlePPR` | PPR / int16 | Spindle pulses per revolution — 엔코더 PPR | O | - |
| `$66`~`$69` | `Setting_LinearSpindlePiece1..4` | string | Spindle linearisation points — PWM 선형화 구간 | **X** | - |
| `$90`~`$92` | `Setting_PositionPGain/IGain/DGain` | float | Spindle sync P/I/D gain — 동기 제어 PID | O | - |
| `$95` | `Setting_PositionIMaxError` | float | Spindle sync PID max I error — 적분 오차 상한 | O | - |
| `$340` | `Setting_SpindleAtSpeedTolerance` | % | Spindle at speed tolerance — 정속 허용 오차 | O | - |
| `$394` | `Setting_SpindleOnDelay` | s (0.5~60) | Spindle on delay — 기동 지연 | O | - |
| `$395` | `Setting_SpindleType` | radio | Default spindle — 부팅 시 기본 스핀들 | O | - |
| `$519` | `Setting_EncoderSpindle` | radio | Encoder spindle — 엔코더 연결 스핀들 | O | - |
| `$539` | `Setting_SpindleOffDelay` | s (0.5~60) | Spindle off delay — 정지 지연 | O | - |

### 3.6 공구 교체 (`Group_Toolchange`)

| ID | 펌웨어 심볼 | 단위/타입 | 펌웨어 명칭 및 설명 | Pilot | Sim |
| --- | --- | --- | --- | --- | --- |
| `$341` | `Setting_ToolChangeMode` | radio | Tool change mode — M6 처리 방식(0~4) | O | - |
| `$342` | `Setting_ToolChangeProbingDistance` | mm | Tool change probing distance — 최대 프로빙 거리 | O | - |
| `$343` | `Setting_ToolChangeFeedRate` | mm/min | Tool change locate feed rate — 정밀 탐색 속도 | O | - |
| `$344` | `Setting_ToolChangeSeekRate` | mm/min | Tool change search seek rate — 고속 탐색 속도 | O | - |
| `$345` | `Setting_ToolChangePulloffRate` | mm/min | Tool change probe pull-off rate — 후퇴 속도 | O | - |
| `$346` | `Setting_ToolChangeOptions` | bitfield | Tool change options — M6 후 위치 복원, G30 교체, 고속 풀오프 | O | - |
| `$485` | `Setting_EnableToolPersistence` | bool | Keep tool number over reboot — 재부팅 시 공구 번호 유지 | O | - |

### 3.7 축별 설정 (`$100`~`$199`, `$290`~`$299`, `$800`~`$899`)

각 베이스 번호 `+0=X, +1=Y, +2=Z, +3=A, +4=B, +5=C`

| 베이스 ID | 펌웨어 심볼 | 단위 | 타입 | 명칭 | Pilot | Sim |
| --- | --- | --- | --- | --- | --- | --- |
| `$100`+i | `Setting_AxisStepsPerMM` | step/mm (회전축 deg) | float (소수) | Travel resolution | O (X~C) | - |
| `$110`+i | `Setting_AxisMaxRate` | mm/min | **int (정수)** | Maximum rate | O (X~C) | O (X~Z) |
| `$120`+i | `Setting_AxisAcceleration` | mm/sec² | **int (정수)** | Acceleration | O (X~C) | O (X~Z) |
| `$130`+i | `Setting_AxisMaxTravel` | mm | float (소수) | Maximum travel | O (X~C) | O (X~Z) |
| `$140`+i | `Setting_AxisStepperCurrent` | mA | **int (정수)** | Motor current (드라이버용) | O (X~C) | - |
| `$150`+i | `Setting_AxisMicroSteps` | steps | **int (정수)** | Microsteps (드라이버용) | O (X~C) | - |
| `$160`+i | `Setting_AxisBacklash` | mm | float (소수) | Backlash compensation | O (X~C) | - |
| `$170`+i | `Setting_AxisAutoSquareOffset` | mm (-10~10) | float (부호 소수) | Dual axis offset | O (X~C) | - |
| `$180`+i | `Setting_AxisHomingFeedRate` | mm/min | **int (정수)** | Axis homing locate feed rate | O (X~C) | - |
| `$190`+i | `Setting_AxisHomingSeekRate` | mm/min | **int (정수)** | Axis homing search seek rate | O (X~C) | - |
| `$290`+i | `Setting_AxisExtended9` (`homing_pulloff.c`) | mm | float (소수) | Axis homing switch pull-off distance | **X** | - |
| `$800`+i | `Setting_AxisJerk` | mm/sec³ | float (소수) | Axis jerk (`ENABLE_JERK_ACCELERATION`) | **X** | - |

### 3.8 MPG / 보조 출력 / LED

| ID | 펌웨어 심볼 | 그룹 | 단위/타입 | 명칭 | Pilot |
| --- | --- | --- | --- | --- | --- |
| `$536` | `Setting_RGB_StripLengt0` | AuxPorts | int8 | LED strip 1 length | **X** |
| `$537` | `Setting_RGB_StripLengt1` | AuxPorts | int8 | LED strip 2 length | **X** |
| `$703` | `Setting_MPGAutoReportInterval` | MPG/Pendant | ms (25~1000, 0=끔) | MPG autoreport interval | **X** |
| `$720` | `Settings_MPG_BaudRate` | MPG/Pendant | radio | MPG baud rate | **X** |

---

## 4. 플러그인 설정 매트릭스

### 4.1 이더넷 (`src/plugins/networking/wiznet/enet.c`)

| ID | 펌웨어 심볼 | 타입/범위 | 펌웨어 명칭 | Pilot 상태 |
| --- | --- | --- | --- | --- |
| `$70` | `Setting_NetworkServices` | bitfield | Network Services | 미등록 |
| `$300` | `Setting_Hostname` | string(32) | Hostname | O |
| `$301` | `Setting_IpMode` | radio (0=Static, 1=DHCP, 2=AutoIP) | IP Mode | O |
| `$302` | `Setting_IpAddress` | IPv4 | IP Address | O (`$301 != 0` 시 **비활성**) |
| `$303` | `Setting_Gateway` | IPv4 | Gateway | O (`$301 != 0` 시 **비활성**) |
| `$304` | `Setting_NetMask` | IPv4 | Netmask | O (`$301 != 0` 시 **비활성**) |
| **`$305`** | `Setting_TelnetPort` | int16 (1~65535) | Telnet port | O (**`TCP 포트`로 명칭 변경**) |
| `$306` | `Setting_HttpPort` | int16 (1~65535) | HTTP port | O |
| **`$307`** | `Setting_WebSocketPort` | int16 (1~65535) | Websocket port | **숨김** (지원 계획 없음) |
| `$308` | `Setting_FtpPort` | int16 (1~65535) | FTP port | 미등록 |
| `$332`~`$334` | `Setting_NTPServerURI*` | string(64) | NTP server 1~3 | 미등록 |
| `$530`~`$533` | `Setting_MQTTBroker*` | IPv4/int16/str/pwd | MQTT broker 설정 | 미등록 |
| `$535` | `Setting_NetworkMAC` | string(17) | MAC Address | 미등록 |

### 4.2 보조 I/O (`src/grbl/hal/ioports.c`)

| ID | 펌웨어 심볼 | 타입 | 펌웨어 명칭 | Pilot |
| --- | --- | --- | --- | --- |
| `$370` | `Settings_IoPort_InvertIn` | bitfield | Invert I/O Port inputs | O |
| `$371` | `Settings_IoPort_Pullup_Disable` | bitfield | I/O Port inputs pullup disable | O |
| `$372` | `Settings_IoPort_InvertOut` | bitfield | Invert I/O Port outputs | O |
| `$373` | `Settings_IoPort_OD_Enable` | bitfield | *(주석 처리됨)* | - |

### 4.3 Modbus RTU / TCP / CANbus

| ID | 펌웨어 심볼 | 출처 | 타입/범위 | 명칭 | Pilot |
| --- | --- | --- | --- | --- | --- |
| `$374` | `Settings_ModBus_BaudRate` | `modbus_rtu.c` | radio | ModBus baud rate | **X** |
| `$375` | `Settings_ModBus_RXTimeout` | `modbus_rtu.c` | ms (50~250) | ModBus RX timeout | **X** |
| `$399` | `Setting_CANbus_BaudRate` | `canbus.c` | radio | CANbus baud rate | **X** |
| `$600`~`$639` | `Setting_ModbusTCPBase` | `modbus/client.c` | IPv4/int16 | Modbus TCP Unit IP/Port/ID (8세트) | **X** |
| `$681` | `Setting_ModBus_StreamFormat` | `modbus_rtu.c` | radio | ModBus serial format | **X** |

### 4.4 기타 플러그인 (활성 시 노출)

| ID | 펌웨어 심볼 | 출처 | 명칭 | Pilot |
| --- | --- | --- | --- | --- |
| `$50`~`$55` | `Setting_Jog*Speed/Distance` | `keypad.c` | Step/Slow/Fast jog speed & distance | **X** |
| `$386`~`$389`, `$480`, `$483` | `Setting_Fan*` | `fans.c` | Fan port / off delay / spindle link | **X** |
| `$678`~`$679` | `Setting_RelayPort*` | `probe_relays.c` | Toolsetter / Probe 2 relay port | **X** |
| `$750`~`$769` | `Setting_Action*` / `ActionPort*` | `eventout.c` | Event out trigger & port | **X** |

---

## 5. Pilot 입력 타입 구분 및 컨트롤 반영 규칙 (`GrblSettingValueKind`)

`GrblSettingCatalog.GetValueKind()`와 `SettingInputFilter`(WPF `TextBox` 입력/붙여넣기 필터), `SettingsViewModel.TryValue()`(저장 시 검증)에 공통 적용되는 분류표입니다.

| 타입 | 컨트롤 / 입력 제약 | 해당 설정 ID |
| --- | --- | --- |
| **`Integer` (정수)** | `TextBox` + 숫자(`0–9`)만 허용 (소수점·문자 차단, 저장 시 소수부 있는 값 거부; `.000`은 허용) | **시간(µs/ms)**: `$0`, `$1`, `$26`, `$29`, `$481`, `$680` · **속도/주파수/가속도(mm/min, rpm, Hz, mm/s²)**: `$24`, `$25`, `$30`, `$31`, `$33`, `$57`, `$59`, `$110–$115`, `$120–$125`, `$180–$185`, `$190–$195`, `$343–$345` · **모터/드라이버**: `$140–$145`(mA), `$150–$155`(마이크로스텝) · **횟수/인덱스/포트/%**: `$38`(PPR), `$43`(호밍 횟수), `$305–$307`(포트), `$347`(%), `$395`, `$398`, `$519` |
| **`Decimal` (양수 소수)** | `TextBox` + 숫자(`0–9`) 및 소수점(`.`) 1개 허용 | **거리/오차(mm)**: `$11`, `$12`, `$27`, `$28`, `$56`, `$130–$135`, `$160–$165`, `$342`, `$348`, `$349` · **분해능**: `$100–$105`(steps/mm) · **지연(s)**: `$392–$394`, `$539`, `$673` · **비율(%)**: `$34–$36`, `$340` · **PID**: `$90–$92` |
| **`Decimal` (부호 허용 소수)** | `TextBox` + 숫자, 소수점 1개, 선두 `-` 허용 (`AllowsNegativeValue`) | `$58`(파킹 목표 좌표), `$95`(스핀들 동기 PID 적분 오차 상한), `$170–$175`(듀얼 축 오프셋 -10~10 mm) |
| **`Text` (자유 문자열/IPv4)** | `TextBox` + 제한 없음 (IME 허용) | `$300`(호스트명), `$302`(IP), `$303`(게이트웨이), `$304`(넷마스크) |
| **`Boolean`** | `CheckBox` (0/1) | `$6`, `$13`, `$19`, `$20`, `$39`, `$40`, `$62`, `$64`, `$384`, `$484`, `$485`, `$534` |
| **`Bitmask`** | `BitmaskField` 토글 필 (단, `축 및 모터` 탭에서는 `$2/$3/$4/$8/$37/$742–$745`를 각 축 탭의 개별 `CheckBox`로 분해) | `$2–$5`, `$8–$10`, `$14–$18`, `$21–$23`, `$37`, `$41`, `$44–$49`, `$60–$61`, `$63`, `$65`, `$346`, `$370–$372`, `$486`, `$650`, `$671`, `$676`, `$700–$701`, `$742–$745` |
| **`Enum`** | `BitmaskField` 단일 선택 라디오 | `$32`(동작 모드), `$42`(파킹 축), `$301`(IP 할당 모드), `$341`(공구 교체 모드) |

> 참고: `$100–$105`(`steps/mm`)는 보정 후 소수점 값이 정상적으로 들어가므로 **`Decimal`**, **`$150–$155`(마이크로스텝)**은 분해능 단계 값이므로 **`Integer`**로 구분했습니다.
