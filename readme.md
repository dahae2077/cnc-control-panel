# GrblPilot

Grbl/GrblHAL 컨트롤러로 GCode를 전송하는 C# / .NET 10 데스크톱 애플리케이션. UI는 **WPF 단일 헤드**입니다.

원본 **ioSender**(WPF, v2.x — Io Engineering, Terje Io)를 기반으로 재작성한 v3 앱입니다.
레거시 v2 트리(`CNC *`·`ioSender`·`ioSender XL`·`Grbl Config App`)는 저장소에서 제거했고 이력은 git에 남아 있습니다.

## 프로젝트 구성

| 프로젝트 | 역할 |
|----------|------|
| `GrblPilot.Core` | 순수 비즈니스 로직 — GCode 파싱, Grbl 프로토콜·상태, 기계 상태, 잡 러너 |
| `GrblPilot.Infrastructure` | 통신 구현 — Serial · Telnet · WebSocket |
| `GrblPilot.UI` | ViewModel + 서비스 계약 (UI 프레임워크 무의존) |
| `GrblPilot.App` | WPF 뷰 + Generic Host (**단일 UI 헤드**) |
| `GrblPilot.ViewerHarness` | 뷰어 단독 하네스 — G코드 주입·FPS 계기판 |
| `Tests/GrblPilot.UnitTests` · `Tests/GrblPilot.IntegrationTests` · `Tests/GrblPilot.UITests` | 단위 · 순수 통합 · UI 시나리오 테스트 |
| `GrblPilot.Simulator` (그 테스트는 `Tests/GrblPilot.Simulator.Tests`) | TCP 기반 가상 GrblHAL 컨트롤러 (UITests가 in-process로 띄운다) |

벡터 수학은 외부 라이브러리 없이 BCL `System.Numerics`(`Vector3`·`Vector2`, float)로 씁니다. 예전에 벤더로 들여온 `Vector-master/`(RP.Math — Richard Potter, CPOL 1.02)는 쓰는 곳이 없어 제거했습니다.

저장소 수준 폴더: `Tests/`(모든 테스트), `agent/assets/`(GCode 샘플·픽스처 — `test_gcode.nc`·`sample_face_100x100.nc`),
`agent/specs/`(에이전트가 따르는 명세 — 프로토콜 등), `agent/tools/`(빌드·실행·디버깅 스크립트),
`agent/scratch/`(에이전트 임시 — 커밋 금지), `docs/`(**사용자 보고서 전용** — 에이전트는 읽지 않습니다).
**루트에는 새 파일을 만들지 않습니다** — 자세한 규칙은 `AGENTS.md` 의 "파일 배치 — 루트는 최소로" 참조.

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
```

`GrblPilot.UITests`는 실제 창(활성화하지 않음)을 렌더하고 실제 TCP로 시뮬레이터에 연결하는 실기 경로 시나리오입니다.
UI를 관찰·검증할 때는 이 in-process 경로를 먼저 씁니다.

## 문서

- `AGENTS.md` — 아키텍처·코딩 원칙·검증 절차 (작업 시작 전 필독)
- `agent/specs/` — 에이전트가 따르는 명세 (`agent/specs/grbl-protocol.md` 는 `agent/tools/verify-grbl-protocol.ps1` 이 검증). 이력·회고 문서는 두지 않습니다 — 이력은 git 이 담당합니다. `docs/` 는 사용자 보고서 자리입니다
- `changelog.md` — 버전 이력

## 라이선스 / 귀속

BSD 3-clause. 원저작 **ioSender / Io Engineering (Terje Io)** 의 라이선스와 저작권 고지를 따릅니다 —
`LICENSE` 및 각 소스 파일의 `part of ioSender ...` 헤더를 참조하십시오.
