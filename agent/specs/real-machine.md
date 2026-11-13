# 실기 grblHAL 머신 — 접속과 모션 안전 계약

이 저장소의 실기 테스트가 붙는 컨트롤러는 **하나뿐**이고 주소는 고정이다.

| 항목 | 값 | 정의 위치 |
|------|-----|-----------|
| 호스트 | `192.168.0.17` | `GrblPilot.Core/Protocol/RealMachineEndpoint.cs` |
| 포트 | `8887` (raw TCP) | 같은 파일 |
| 연결 문자열 | `192.168.0.17:8887` | 같은 파일 |
| 설정 사본 | `GrblPilot.App/appsettings.json` → `RealMachine` 절 | `RealMachineEndpointTests` 가 코드 상수와 일치하는지 고정한다 |

주소를 환경 변수·인자·설정으로 바꾸는 경로는 없다. 실기 테스트가 엉뚱한 호스트로 흘러가는 것 자체가
사고이므로, 주소는 코드가 유일한 출처다.

## 선반 모드와 G7/G8

이 컨트롤러는 `[AXS:4:XYZA]` 4축이고 `$32=0`(일반)이 기본이다. `NEWOPT` 에 `LATHE` 가 없지만 `$32=2` 로 선반 모드를 켜면 `G7`/`G8` 이 허용된다(2026-11-13 실측: `$32=0` 에서 `error:20`, `$32=2` 에서 `ok`). `G18` 은 선반 모드와 무관하게 `ok` 다.

- 선반 GCode(`G21 G90 G18 G7 ...`)를 실행하려면 먼저 `$32=2` 를 보내고 `G7` 이 `ok` 인지 확인한다.
- `$32` 는 저장 설정이다. 라우터 용도로 되돌릴 때는 `$32=0` 을 보낸다.
- `G7`/`G8` 은 X를 지름/반지름으로 해석하는 모드일 뿐, 축의 물리 의미를 바꾸지 않는다. 이 기계가 선반(X=크로스 슬라이드, Z=베드)인지와 G54 X0=중심·Z0=소재 오른쪽 끝은 **운용자가 확인해야 한다** — 확인 없이 선반 프로그램을 스트리밍하지 않는다.
- **에러 지속 주의**: `G7` 이 낸 `error:20` 은 리셋·빈 줄·`$` 명령 전까지 이후 GCode에 계속 붙는다. 한 줄의 에러로 미지원을 단정하지 말고 `$G` 로 지운 뒤 다시 확인한다.

## 접속 프로세스

`RealMachineSession.OpenAsync()` 가 순서대로 수행한다(`GrblPilot.Infrastructure/RealMachine/RealMachineSession.cs`).

1. `ICommunicationService.ConnectAsync(Tcp, "192.168.0.17:8887")` — 소켓이 열리지 않으면 `LastError` 를 담아 실패한다.
2. `$I+` 로 컨트롤러를 식별한다. 대답이 없으면 **모션 테스트를 시작하지 않는다**.
3. `?` 상태를 받아 `Idle` 인지 확인한다. `Alarm` 이면 운용자가 기계에서 직접 해제해야 하고, 스위트는 `$X`(unlock)를 보내지 않는다.
4. 그 자리에서 `MotionSafetyGuard.Arm(현재 위치)` — 이후 모든 이동은 이 위치 기준 ±5 mm 안에서만 허용된다.
5. 세션을 닫을 때(`DisposeAsync`) 원위치 복귀 → 검증 → 링크 종료 순서로 되돌린다. 복귀에 실패하면 예외로 알린다(삼키지 않는다).

## 모션 안전 계약

| 규칙 | 구현 |
|------|------|
| 테스트 이동은 **X/Y/Z 만** | `MotionSafetyGuard.EnsureAllowed` — 다른 축은 `MotionSafetyException` |
| **한 번의 조그 ≤ 5 mm**, 시작점 기준 **누적 ≤ ±5 mm** | 같은 메서드. 투영 위치(`현재 + 거리`)가 원점 ±5 mm 를 벗어나면 거부 |
| 5 mm 를 넘는 이동은 **전송 전에** 거부 | `GrblProtocol.JogAsync` 가 가드를 먼저 호출한다 — 호출자가 세션을 거치지 않고 프로토콜을 쥐어도 우회할 수 없다 |
| 원시 모션 GCode 금지 | `GrblProtocol.SendLineAsync`/`SendAndWaitAsync`/`SendAndCollectAsync` 가 `G0·G1·G2·G3·G10·G28·G29·G30·G38·G53·G90·G91·$J=·$H` 를 거부 |
| 위치가 봉투를 벗어나면 **즉시 실패** | `RecordPosition` 이 보고된 위치를 검사한다 — 가드를 우회한 이동이 있었다는 뜻이므로 테스트를 계속하지 않는다 |
| 원위치 복귀는 **검증까지** | `ReturnToOriginAsync` 는 축별로 되돌린 뒤 `VerifyAtOriginAsync` 로 0.05 mm 이내인지 확인한다 |
| 실패해도 복귀 시도 | 테스트가 중간에 던져도 `await using` 의 `DisposeAsync` 가 복귀를 시도한다 |
| 홈·리셋·프로그램 스트리밍 없음 | 세션 표면에 아예 없다. 필요한 테스트는 손으로 돌린다 |

조그 이송은 `RealMachineSession.JogFeedRate`(300 mm/min)로 고정된다.

## 테스트 실행

실기 테스트는 **기본으로 건너뛴다**. 명시적으로 켤 때만 움직인다.

```powershell
# 접속·식별만 (모션 없음)
$env:GRBLPILOT_REAL_MACHINE = "1"
dotnet test Tests/GrblPilot.RealMachineTests --filter "FullyQualifiedName~Connection"

# 가드된 모션 ±5 mm + 원위치 복귀
dotnet test Tests/GrblPilot.RealMachineTests --filter "FullyQualifiedName~Motion"
```

- `GRBLPILOT_REAL_MACHINE=1` 이 없으면 `[RealMachineFact]` 가 `Skip` 사유와 함께 건너뛴다.
- **테스트는 어셈블리 단위로 직렬화한다**(`Tests/GrblPilot.RealMachineTests/AssemblyInfo.cs` 의 `DisableTestParallelization`). 기계는 하나이고 가드 봉투는 세션 단위라, 두 세션이 동시에 조그하면 서로의 원점이 틀어진다(실측 2026-11-13: X 2.530 mm 이탈 보고, 실제 `MPos` 는 0.000).
- 모션 테스트는 한 번에 한 축씩 1 mm 만 움직이고, 각 이동 뒤 원위치로 돌아온 뒤 다음 축으로 간다.
- 기계가 `Idle` 이 아니거나 알람이면 테스트는 시작하지 않는다(운용자가 기계에서 정리한다).
- 테스트가 끝나면 앱을 새로 띄우지 않는다 — 실기는 UI 없이 프로토콜 계층만 쓴다.
