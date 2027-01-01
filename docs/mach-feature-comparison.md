# Mach 기능 비교: Mach3 vs Mach4 vs MachPro

- **출처**: [Mach Feature Comparison: Mach3 vs Mach4 vs MachPro | Mach Labs](https://www.mach-labs.com/software/mach-feature-comparison/)
- **정리일**: 2027-01-01
- **제조사/플랫폼**: Mach Labs (ArtSoft + MachMotion)

> **표기 기준 (원본 페이지 기준)**
> - `X`: 지원
> - `X*` / `X**`: 원본 페이지의 조건부/제한적 표기 (**주의**: 원본 페이지에는 `*`·`**`에 대한 각주/설명 텍스트가 별도로 제공되지 않음)
> - `In Process`: 개발/진행 중
> - `-`: 원본 표의 공란(미지원 또는 미표기)

---

## 카테고리별 요약

| 카테고리 | 항목 수 | Mach3 | Mach4 | MachPro | MachPro 진행 중 (`In Process`) |
| :--- | ---: | ---: | ---: | ---: | ---: |
| Core Motion (핵심 모션) | 19 | 5 (`X**` 2건 포함) | 15 (`X*` 2건, `X**` 1건 포함) | 18 | 1 |
| Machine Specific Features (장비 특화 기능) | 6 | 1 | 2 | 5 | 1 |
| Control Performance (제어 성능) | 6 | 1 | 3 | 6 | 0 |
| Usability (사용성) | 6 | 0 | 0 | 6 | 0 |
| Connectivity (연결성) | 3 | 1 | 2 | 3 | 0 |
| Machine Options (장비 옵션) | 11 | 1 | 4 | 7 | 1 |
| Customization (커스터마이징) | 3 | 0 | 2 | 3 | 0 |
| Subscription (구독/확장) | 3 | 0 | 0 | 1 | 1 |
| **합계** | **57** | **9** | **28** | **49** | **4** |

> 참고: 원본 표에서 3개 제품 모두 공란인 항목이 2개(`Siemens PLC Library`, `Machine-to-Machine Synchronization`) 있으며, `Mach4`만 `X`이고 `MachPro`가 공란인 항목이 2개(`Camera Integration`, `Tool Life Management`) 있습니다.

---

## 1. Core Motion (핵심 모션)

| 기능 (Feature) | Mach3 | Mach4 | MachPro | 설명 |
| :--- | :---: | :---: | :---: | :--- |
| Linear Trajectory Planner | X | X | X | 축 전반에 걸쳐 부드럽고 예측 가능한 보간을 제공하여 경로 오차를 줄이고, 별도 모션 튜닝 없이도 일관된 가공 품질을 유지합니다. |
| Standard G-Codes | X** | X | X | 밀링, 라우팅, 플라즈마, 워터젯, 선반 등 산업 표준 G코드 세트를 지원하여 CAM 소프트웨어 및 다양한 장비와의 연동을 단순화합니다. |
| Backlash Compensation | X | X | X | 구동계의 기계적 유격(백래시)을 보정하여 표준 볼스크류나 노후 기구에서도 더 높은 정밀도를 확보합니다. |
| Work Offsets (110 Available) | - | X | X | 치구·부품·지그별로 최대 110개의 독립적인 워크 오프셋을 생성·관리할 수 있어 다중 셋업 및 반복 생산 시 재프로그래밍 없이 작업할 수 있습니다. |
| Head Shift & Work Shift Offsets | - | X | X | 모든 워크 좌표계에 임시 오프셋(예: Z축 시프트)을 전역 적용하여 각 오프셋을 개별 보정하지 않고도 셋업 높이·공구를 미세 조정합니다. |
| Tool Height & Radius Offsets (999 Available) | X** | X | X | 최대 999개의 공구 길이/반경 오프셋 라이브러리를 지원하여 다중 스핀들 또는 다품종 장비의 빠른 셋업 변경을 돕습니다. |
| Tool Offsets | - | X | X | 각 공구별 X, Y, Z 길이 및 마모 오프셋을 개별 지원하여 공구 교체·마모에 따른 정밀도 보정과 다중 드릴·스핀들·레이저 셋업을 단순화합니다. |
| Gantry Mode / Axis Slaving (6 Motors) | X | X | X | 갠트리 시스템의 슬레이브 축을 동기화하여 항상 직각 모션을 유지합니다(최대 6모터). |
| Macro B Gcode Programming | - | X* | X | G코드 내부 프로그래밍 로직(변수 `#` 및 시스템 변수)을 제공하여 외부 PLC 코딩 없이 자동화·프로빙·장비 전용 사이클을 구현합니다. |
| G65 Macro Calls | - | X* | X | G코드에서 재사용 가능한 서브루틴을 호출하여 부품 사이클을 표준화하고 프로그램 복잡도를 낮춥니다. |
| Cut Recovery | - | X | X | 공구 파손이나 정전 시 작업의 임의 지점에서 재시작할 수 있도록 하여 가동률을 높이고 불량을 줄입니다. |
| Soft PLC (PMC) | - | X | X | 내장 PLC 엔진으로 장비 로직을 처리하여 외부 PLC를 대체하고 하드웨어 비용을 절감합니다. |
| Cutter Compensation (Type A, B, & C in G17, G18, G19) | - | X** | X | 모든 평면(G17, G18, G19)에서 Type A, B, C 공구경 보정 모드를 지원하여 CAM 포스트프로세서 및 복잡한 가공 경로와의 호환성을 제공합니다. |
| Scale Feedback Dual Loop | - | X | X | 모터 엔코더와 리니어 스케일 피드백을 결합(듀얼 루프)하여 고정밀 장비를 구현합니다. |
| Z Surface Map | - | X | X | 테이블 표면을 보정(매핑)하여 작업 영역 전반의 높이 편차를 정확하게 보상합니다. |
| Axis Motor Swapping | - | - | X | 프로그램 실행 중 M코드로 모터를 동적으로 재할당하여 축 공유, 비정형 기구학, 복잡한 멀티 스테이션 장비 구성을 지원합니다. |
| Job Que | - | - | X | 대기열 기반 작업(Job) 실행을 지원하여 무인 생산 및 야간 가동(lights-out machining)에 대응합니다. |
| Linear Ballscrew Mapping | - | - | X | 이동 구간 전체의 리드스크류 오차를 보정하여 고급 스크류 없이도 정밀도를 높입니다(간편 설정 마법사 포함). |
| S Curve Trajectory Planner | - | - | In Process | 고속 모션 시 가속 프로파일을 부드럽게 제어하여 진동·마모를 줄이고 표면 조도를 개선합니다. |

---

## 2. Machine Specific Features (장비 특화 기능)

| 기능 (Feature) | Mach3 | Mach4 | MachPro | 설명 |
| :--- | :---: | :---: | :---: | :--- |
| Lathe Threading | X | X | X | 스핀들과 축을 동기화하여 안정적이고 정확한 선반 나사 가공을 수행합니다. |
| Automate Tool Changer Types (Rack ATC / Carousel / Multiple ATCs) | - | - | X | 랙식, 캐러셀식, 다중 ATC 등 여러 자동 공구 교환 방식을 기본 지원하여 별도 커스텀 로직 없이 확장 가능한 자동화를 제공합니다. |
| Spindle Orient | - | - | X | ATC 또는 후속 작업을 위한 정밀 스핀들 각도 위치 제어를 제공합니다. |
| Rigid Tapping | - | - | In Process | 스핀들과 Z축 모션을 동기화하여 텐션/컴프레션 홀더 없이도 리지드 태핑을 수행합니다. |
| C-Axis Functionality | - | X | X | 풀 C축 제어를 지원하여 목재·플라스틱·석재 톱날 가공 및 수동/서보 구동 애그리게이트 툴링을 활용한 다각도 가공에 적합합니다. *(참고: MachPro 선반에서는 C축 미지원)* |
| Multi Drill Bank Setup | - | - | X | 수직/수평 드릴을 포함한 멀티 드릴 뱅크 구성을 기본 지원하여 가구·패널 가공 및 고속 생산 환경의 홀 패턴·엣지 드릴링을 단순화합니다. |

---

## 3. Control Performance (제어 성능)

| 기능 (Feature) | Mach3 | Mach4 | MachPro | 설명 |
| :--- | :---: | :---: | :---: | :--- |
| Coordinated Axes (6) | X | X | X | 최대 6축 동시 보간 제어를 지원합니다. |
| Out of Band (6) | - | X | X | 메인 가공 경로와 독립적으로 동작하는 보조 축 모션(최대 6축)을 제공하여 프로브·로더 등 추가 자동화에 유용합니다. |
| Lookahead (Unlimited) | - | X | X | 무제한 선행 계산(Lookahead)으로 고속 장비에서 더 부드러운 모션과 단축된 사이클 타임을 제공합니다. |
| 64 Bit Performance | - | - | X | 최신 64비트 플랫폼에서 동작하여 더 높은 성능과 OS 호환성을 확보합니다. |
| Automatic Backup Feature | - | - | X | CNC 제어 설정, 프로그램, 구성 파일의 예약 백업을 자동 생성하여 장애·정비 시 다운타임을 최소화합니다. |
| Certified CNC Controls & Motion Controllers | - | - | X | 사전 검증된 산업용 하드웨어/소프트웨어 패키지를 제공하여 인증 및 테스트 부담을 줄입니다. |

---

## 4. Usability (사용성)

| 기능 (Feature) | Mach3 | Mach4 | MachPro | 설명 |
| :--- | :---: | :---: | :---: | :--- |
| 300+ Built In Widgets | - | - | X | 300개 이상의 내장 UI 위젯을 제공하여 HMI 커스터마이징을 가속합니다. |
| 1000+ Click-Ready Functions | - | - | X | 코딩 없이 즉시 장비를 셋업·운전할 수 있는 1,000개 이상의 사전 내장 CNC 기능을 제공합니다. |
| 2 Click Navigation | - | - | X | 운전 중 최대 2클릭으로 원하는 기능에 접근할 수 있어 작업자 워크플로를 단순화합니다. |
| 5 Click Dashboard Customization | - | - | X | 5클릭으로 장비 또는 사용자 선호에 맞게 HMI 대시보드를 빠르게 조정할 수 있습니다. |
| Configure User Access | - | - | X | 역할 기반 접근 권한(Role-based access)을 제공하여 작업자로부터 고급 설정을 보호합니다. |
| Global Monitoring System | - | - | X | 실시간 장비 상태 및 진단을 중앙화하여 성능 추적, 선제적 이상 감지, 트러블슈팅을 지원합니다. |

---

## 5. Connectivity (연결성)

| 기능 (Feature) | Mach3 | Mach4 | MachPro | 설명 |
| :--- | :---: | :---: | :---: | :--- |
| Serial Modbus | X | X | X | 레거시 Modbus 장치와의 시리얼 연동을 지원하여 개조(레트로핏) 작업에 유리합니다. |
| TCP Modbus | - | X | X | 확장 가능한 네트워크 기반 TCP Modbus를 지원합니다. |
| EtherCAT | - | - | X | 실시간 모션 및 I/O 네트워크로, 배선을 최소화하면서 분산 드라이브·모듈을 통합하고 전류·알람·I/O 상태 등 상세 진단을 HMI에 직접 표시합니다. |

---

## 6. Machine Options (장비 옵션)

| 기능 (Feature) | Mach3 | Mach4 | MachPro | 설명 |
| :--- | :---: | :---: | :---: | :--- |
| Servos / Steppers | X | X | X | 서보 및 스테퍼 모터를 모두 지원합니다. |
| Tool Setters | - | X | X | 자동 공구 길이 측정(툴 세터)을 지원하여 가공 정밀도를 높입니다. |
| Camera Integration | - | X | - | 프로빙, 정렬, 검사 작업을 위한 비전(카메라) 연동을 지원합니다. |
| Absolute Encoder | - | - | X | 전원 인가 시 실제 위치 기준을 유지하는 절대치 엔코더를 지원하여 원점 복귀(호밍) 복잡도를 줄입니다. |
| Expandable IO Modules | - | - | X | 디지털/아날로그 입출력을 무제한으로 확장할 수 있어 커스텀 센서·액추에이터 통합이 유연합니다. |
| Barcode Scanner | - | - | X | 부품/작업 식별을 통한 파일 자동 로드를 지원하여 생산 흐름을 자동화합니다. |
| Safety Relay Interface | - | - | X | 안전 회로 통합을 단순화하여 산업 안전 규정 준수를 돕습니다. |
| Laser Pointer | - | - | X | 시각적 정렬 보조(레이저 포인터)를 제공하여 셋업 시간을 단축합니다. |
| Phone App | - | - | In Process | 모바일 앱을 통한 원격 모니터링을 제공합니다. |
| Siemens PLC Library | - | - | - | Siemens PLC 블록 호환성을 제공하여 Siemens 기반 자동화와의 연동을 돕습니다. *(원본 표 3개 제품 모두 공란)* |
| Tool Life Management | - | X | - | 공구 교체 시기를 추적하는 공구 수명 관리 기능을 제공합니다. |

---

## 7. Customization (커스터마이징)

| 기능 (Feature) | Mach3 | Mach4 | MachPro | 설명 |
| :--- | :---: | :---: | :---: | :--- |
| Lua Programming | - | X | X | Lua 스크립팅으로 장비 로직을 세밀하게 제어할 수 있습니다. |
| Custom Screen Design | - | X | X | 외부 도구 없이 브랜드/장비 전용 HMI 화면을 직접 설계할 수 있습니다. |
| GC Adaptor | - | - | X | 서드파티 G코드 소스와 연결하여 폭넓은 CAM 호환성을 제공합니다. |

---

## 8. Subscription (구독/확장)

| 기능 (Feature) | Mach3 | Mach4 | MachPro | 설명 |
| :--- | :---: | :---: | :---: | :--- |
| Industry 4.0 | - | - | In Process | 스마트 팩토리 통합을 위한 IIoT 연결성을 추가합니다. |
| MT-Connect | - | - | X | MTConnect 표준 프로토콜을 지원하여 플러그 앤 플레이 리포팅을 제공합니다. |
| Machine-to-Machine Synchronization | - | - | - | 여러 장비 간 협조 운전을 통해 자동화 셀을 구성할 수 있습니다. *(원본 표 3개 제품 모두 공란)* |

---

## 원본 페이지 부가 정보

- **MachPro / Orion CNC Control**: Mach Labs는 MachPro를 완전 라이선스·사전 설치된 턴키 제어 시스템 **Orion CNC Control**로도 제공합니다.
- **문의**: `sales@mach-labs.com` / 14518 County Road 7240 Newburg, MO 65550, USA
