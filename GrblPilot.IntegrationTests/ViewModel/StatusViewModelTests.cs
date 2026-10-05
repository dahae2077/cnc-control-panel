/*
 * StatusViewModelTests.cs - part of GrblPilot integration tests
 *
 * 드라이런(check mode) 상태: 컨트롤러가 알려주는 값이지, 앱이 기억하는 값이 아니다.
 *
 * v0.01 / 2026-10-06 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Grbl;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Features.MachineStatus;
using NSubstitute;
using Xunit;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// 읽기 전용 파생 값들. 바인딩되는 상태는 컨트롤러가 보고한 것에서 나와야 한다 — 앱이 마지막으로
/// 보낸 명령을 기억하면 리셋이나 다른 송신기 때문에 화면이 실제와 어긋난다.
/// </summary>
public sealed class StatusViewModelTests
{
    private static StatusViewModel CreateStatus() =>
        new(Substitute.For<IGrblProtocol>(), Substitute.For<ICommunicationService>());

    /// <summary>
    /// 드라이런 중 Grbl 은 상태를 <c>Check</c> 로 보고한다. 체크 표시가 그 값을 따르므로, 리셋으로
    /// 드라이런이 풀리면 앱이 뭘 보냈는지와 무관하게 꺼진다.
    /// </summary>
    [Fact]
    public void CheckMode_FollowsTheReportedState()
    {
        StatusViewModel status = CreateStatus();

        status.IsCheckMode.Should().BeFalse("아무것도 연결되지 않았고 상태는 Unknown 이다");

        status.GrblState = GrblStates.Check;
        status.IsCheckMode.Should().BeTrue("컨트롤러가 드라이런 중이라고 보고했다");

        status.GrblState = GrblStates.Idle;
        status.IsCheckMode.Should().BeFalse("드라이런이 끝났다");
    }

    /// <summary>
    /// 메뉴의 체크 표시가 이 속성에 묶여 있으니, 상태가 바뀌면 통지가 나가야 한다 — 아니면 표시가
    /// 갱신되지 않는다.
    /// </summary>
    [Fact]
    public void CheckMode_RaisesAChangeWhenTheStateMoves()
    {
        StatusViewModel status = CreateStatus();
        var changed = new List<string?>();
        status.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        status.GrblState = GrblStates.Check;

        changed.Should().Contain(nameof(StatusViewModel.IsCheckMode),
            "the menu's check mark is bound to it");
    }
}
