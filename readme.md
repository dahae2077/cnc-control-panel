# GrblPilot

> **Acknowledgements**
>
> This project is built upon the foundation of [**ioSender**](https://github.com/terjeio/ioSender), created by **Terje Io (Io Engineering)**.
> I hold the deepest respect and gratitude for Terje Io's dedication, craftsmanship, and generosity in creating and sharing `ioSender` and `grblHAL` with the open-source CNC community. Without his remarkable work, this project would not have been possible.
>
> **감사의 말씀**
>
> 이 프로젝트는 **Terje Io (Io Engineering)**가 만든 [**ioSender**](https://github.com/terjeio/ioSender)를 기반으로 합니다.
> `ioSender`와 `grblHAL`을 오픈소스로 꾸준히 만들어 공유해 주신 Terje Io께 진심으로 감사드립니다.

---

## 프로젝트 소개

**GrblPilot**은 아래 전용 제어기(컨트롤러) 펌웨어를 제어하기 위해 개발 중인 C# / .NET 10(WPF) 기반 데스크톱 조작반(콘솔)입니다.

- **대상 펌웨어 저장소**: [https://github.com/dahae2077/cnc-controller-6x](https://github.com/dahae2077/cnc-controller-6x.git)
- **저작자 / 메인테이너**: [`dahae2077`](https://github.com/dahae2077)

`grblHAL` 프로토콜을 기반으로 하지만, 전용 제어기(컨트롤러) 하드웨어와 현장 요구에 맞춘 **다수의 비표준·커스텀 기능**이 함께 구현될 예정입니다. 범용 GCode 송신기가 아니라 해당 펌웨어와 짝을 이루는 전용 조작반(콘솔)을 지향합니다.

## 개발 방향성

오랜 세월 수동 선반·수동 기계를 다뤄 오신 **60~70대 현장 숙련자분들이 풀 CNC 머신과 G코드를 새로 학습하기 어려운 현실**을 깊이 통감하며 시작한 프로젝트입니다.

- "G코드를 아는 개발자"의 기준이 아니라, **수동 기계를 손에 익힌 현장 작업자의 눈높이**에 맞춰 화면 흐름·용어·시각 안내를 최적화합니다.
- 복잡한 설정과 명령어 입력을 줄이고, 한글 대화형 흐름으로 직관적으로 가공을 구성할 수 있도록 발전시켜 나갑니다.
- 무설치 순수 포터블 배포와 로컬 네트워크 환경에서의 단순한 운용을 원칙으로 합니다.

## 프로젝트 구성

| 프로젝트 | 역할 |
|----------|------|
| `GrblPilot.Core` | 순수 비즈니스 로직 — GCode 파싱, Grbl 프로토콜·상태, 선반 마법사, 기계 상태, 잡 러너 |
| `GrblPilot.Infrastructure` | 통신 구현 — Serial · Telnet · WebSocket |
| `GrblPilot.UI` | ViewModel + 서비스 계약 (UI 프레임워크 무의존) |
| `GrblPilot.App` | WPF 뷰 + Generic Host (**단일 UI 헤드**) |
| `GrblPilot.ViewerHarness` | 뷰어 단독 하네스 — G코드 주입·FPS 계기판 |
| `Tests/GrblPilot.UnitTests` · `Tests/GrblPilot.IntegrationTests` · `Tests/GrblPilot.UITests` | 단위 · 순수 통합 · UI 시나리오 테스트 |
| `Tests/GrblPilot.RealMachineTests` | 실기 grblHAL 시험 — `GRBLPILOT_REAL_MACHINE=1` 없이는 전부 Skip (`agent/specs/real-machine.md`) |
| `GrblPilot.Simulator` (그 테스트는 `Tests/GrblPilot.Simulator.Tests`) | TCP 기반 가상 GrblHAL 컨트롤러 (UITests가 in-process로 띄운다) |

벡터 수학은 외부 라이브러리 없이 BCL `System.Numerics`(`Vector3`·`Vector2`, float)로 씁니다.

저장소 수준 폴더: `Tests/`(모든 테스트), `agent/assets/`(GCode 샘플·픽스처 — `test_gcode.nc`·`sample_face_100x100.nc`),
`agent/specs/`(에이전트가 따르는 명세 — 프로토콜 등), `agent/tools/`(빌드·실행·디버깅 스크립트),
`agent/scratch/`(에이전트 임시 — 커밋 금지), `docs/`(**사용자 보고서 전용** — 에이전트는 읽지 않습니다).
**루트에는 새 파일을 만들지 않습니다** — 자세한 규칙은 `AGENTS.md` 의 "저장소 배치 — 루트는 최소로" 참조.

## 빌드 · 실행

```bash
dotnet build GrblPilot.slnx

# 빌드 → 실행 (실행 중 인스턴스를 먼저 종료한다 — 떠 있는 앱은 .exe 를 잠근다)
pwsh agent/tools/build-and-run.ps1
pwsh agent/tools/build-and-run.ps1 -NoStart   # 빌드만
pwsh agent/tools/build-and-run.ps1 -Stop      # 종료만

# 시뮬레이터 + 앱을 함께 띄워 수동 디버깅 (-Stop 으로 정리)
pwsh agent/tools/run-app-with-simulator.ps1

# 뷰어 단독 하네스 (FPS 계기판)
dotnet run --project GrblPilot.ViewerHarness -- --measure=50000:10
```

## 테스트

```bash
dotnet test Tests/GrblPilot.UnitTests
dotnet test Tests/GrblPilot.IntegrationTests
dotnet test Tests/GrblPilot.UITests
dotnet test Tests/GrblPilot.Simulator.Tests/GrblPilot.Simulator.Tests.csproj
dotnet test Tests/GrblPilot.RealMachineTests   # 실기 — 기본 Skip
```

`GrblPilot.UITests`는 실제 창(활성화하지 않음)을 렌더하고 실제 TCP로 시뮬레이터에 연결하는 실기 경로 시나리오입니다.
UI를 관찰·검증할 때는 이 in-process 경로를 먼저 씁니다.

## 문서

- `AGENTS.md` — 아키텍처·코딩 원칙·검증 절차 (작업 시작 전 필독)
- `agent/specs/` — 에이전트가 따르는 명세 (`agent/specs/grbl-protocol.md` 는 `agent/tools/verify-grbl-protocol.ps1` 이 검증). 이력·회고 문서는 두지 않습니다 — 이력은 git 이 담당합니다. `docs/` 는 사용자 보고서 자리입니다.

## 라이선스 및 저작권 귀속

- 이 저장소(**GrblPilot**)는 **GNU General Public License v3.0 (GPL-3.0)** 라이선스로 배포됩니다.
  - Copyright (C) 2026 **dahae2077**
- 원본 [**ioSender**](https://github.com/terjeio/ioSender)에서 파생된 부분의 원저작권 및 면책 고지는 **BSD 3-Clause License**를 따르며, [`LICENSE`](LICENSE) 파일 하단과 각 소스 파일의 `part of ioSender ...` 헤더에 그대로 보존되어 있습니다.
  - Copyright (c) 2019-2023, Io Engineering (Terje Io)
