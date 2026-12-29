/*
 * StatusViewModelTests.cs - part of GrblPilot integration tests
 *
 * 드라이런(check mode) 상태: 컨트롤러가 알려주는 값이지, 앱이 기억하는 값이 아니다.
 *
 * v0.03 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.Protocol;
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
    private static StatusViewModel CreateStatus(IControllerProtocol? controller = null) =>
        new(controller ?? Substitute.For<IControllerProtocol>(),
            Substitute.For<Core.Machine.IMachineState>(),
            new OverrideViewModel(Substitute.For<IControllerProtocol>()),
            Substitute.For<ICommunicationService>());

    /// <summary>
    /// 홈·언락·리셋은 컨트롤러에만 의미가 있다 — 링크가 없으면 눌러도 아무도 받지 못하는 명령이 되므로
    /// 죽어 있어야 한다. 링크가 열린 채 만들어졌으면 살아 있다(링크가 없을 때의 기본값도 함께 고정한다:
    /// 스트림이 없는 채로 "연결됐다"가 되면 누를 수 있는데 아무 일도 일어나지 않는다).
    /// </summary>
    [Fact]
    public void ControllerControls_FollowTheLinkThatIsOpenAtConstruction()
    {
        CreateStatus().IsControllerConnected.Should().BeFalse("아직 아무 링크도 열리지 않았다");

        var stream = Substitute.For<ICommunicationStream>();
        stream.IsOpen.Returns(true);

        var comms = Substitute.For<ICommunicationService>();
        comms.ActiveStream.Returns(stream);

        var linked = new StatusViewModel(Substitute.For<IControllerProtocol>(),
                                         Substitute.For<Core.Machine.IMachineState>(),
                                         new OverrideViewModel(Substitute.For<IControllerProtocol>()), comms);

        linked.IsControllerConnected.Should().BeTrue("열린 링크가 있다");
        linked.CanControl.Should().BeTrue("명령이 컨트롤러에 닿는다");
    }

    /// <summary>
    /// 알람은 기계를 잠그고, 운용자는 왜 잠겼는지 알아야 한다. 상태 글자("Alarm")만으로는 할 수 있는
    /// 일이 없으므로 컨트롤러가 보낸 <c>ALARM:N</c> 줄을 상태표시줄에 남긴다 — 알람이 풀리면($X 뒤의
    /// 상태보고가 Alarm 이 아니면) 함께 사라진다. 보고가 계속 Alarm 이면 남는다: 재접속으로 알람에
    /// 들어간 경우엔 ALARM 줄 자체를 못 봤을 수 있다.
    /// </summary>
    [Fact]
    public void TheAlarmLineStaysInTheBarWhileTheAlarmIsInForce()
    {
        var controller = Substitute.For<IControllerProtocol>();
        StatusViewModel status = CreateStatus(controller);

        controller.AlarmReceived += Raise.Event<EventHandler<int>>(controller, 2);

        status.Message.Should().Be("Soft limit triggered", "운용자는 코드 번호가 아니라 무엇이 기계를 잠갔는지 읽어야 한다");
        status.Message.Should().NotContain("ALARM:", "코드 번호는 개발자 관심사다");

        status.OnStatusReportReceived(new ControllerState { State = ControllerStatus.Alarm });
        status.Message.Should().Be("Soft limit triggered", "알람이 이어지는 동안에는 내용이 남아야 한다");

        status.OnStatusReportReceived(new ControllerState { State = ControllerStatus.Idle });
        status.Message.Should().BeEmpty("알람이 풀리면 원인 줄도 함께 사라진다");
    }

    [Fact]
    public void TheAlarmLineUsesLocalizationAndRefreshesOnCultureChange()
    {
        var controller = Substitute.For<IControllerProtocol>();
        var localization = Substitute.For<UI.Services.ILocalizationService>();
        localization.GetString("Alarm_2", "Soft limit triggered")
            .Returns("소프트 리미트 감지", "Soft limit triggered");

        var status = new StatusViewModel(
            controller,
            Substitute.For<Core.Machine.IMachineState>(),
            new OverrideViewModel(controller),
            Substitute.For<ICommunicationService>(),
            localization: localization);

        controller.AlarmReceived += Raise.Event<EventHandler<int>>(controller, 2);
        status.Message.Should().Be("소프트 리미트 감지");

        localization.CultureChanged += Raise.Event<EventHandler<string>>(localization, "en-US");
        status.Message.Should().Be("Soft limit triggered");
    }

    [Fact]
    public void AlarmStatusReportWithSubstatePopulatesAndClearsMessageWithoutAlarmLine()
    {
        StatusViewModel status = CreateStatus();

        status.OnStatusReportReceived(new ControllerState { State = ControllerStatus.Alarm, Substate = 11 });
        status.Message.Should().Be("Homing required", "재접속 등으로 ALARM 줄을 받지 못해도 상태보고의 하위 코드로 원인을 보여줘야 한다");

        status.OnStatusReportReceived(new ControllerState { State = ControllerStatus.Alarm, Substate = 0 });
        status.Message.Should().Be("Homing required", "하위 코드가 없는 후속 보고가 기존 알람 설명을 지우면 안 된다");

        status.OnStatusReportReceived(new ControllerState { State = ControllerStatus.Idle });
        status.Message.Should().BeEmpty("알람이 풀리면 메시지도 함께 사라진다");
    }

    [Fact]
    public void AlarmStatusReportWithoutSubstateShowsFallbackAndUpgradesWhenCodeArrives()
    {
        StatusViewModel status = CreateStatus();

        status.OnStatusReportReceived(new ControllerState { State = ControllerStatus.Alarm, Substate = 0 });
        status.Message.Should().Be("Machine alarm occurred", "알람 코드가 없어도 Alarm 상태라는 사실 외에 알람 안내가 표시되어야 한다");

        status.OnStatusReportReceived(new ControllerState { State = ControllerStatus.Alarm, Substate = 2 });
        status.Message.Should().Be("Soft limit triggered", "이후 하위 코드가 오면 구체적인 알람 설명으로 갱신되어야 한다");
    }

    /// <summary>
    /// 드라이런 중 컨트롤러는 상태를 <c>Check</c> 로 보고한다. 체크 표시가 그 값을 따르므로, 리셋으로
    /// 드라이런이 풀리면 앱이 뭘 보냈는지와 무관하게 꺼진다.
    /// </summary>
    [Fact]
    public void CheckMode_FollowsTheReportedState()
    {
        StatusViewModel status = CreateStatus();

        status.IsCheckMode.Should().BeFalse("아무것도 연결되지 않았고 상태는 Unknown 이다");

        status.State = ControllerStatus.Check;
        status.IsCheckMode.Should().BeTrue("컨트롤러가 드라이런 중이라고 보고했다");

        status.State = ControllerStatus.Idle;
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

        status.State = ControllerStatus.Check;

        changed.Should().Contain(nameof(StatusViewModel.IsCheckMode),
            "the menu's check mark is bound to it");
    }

    /// <summary>
    /// 슬라이더를 미는 동안에는 컨트롤러에 아무것도 보내지 않는다 — 옆의 숫자(값)만 따라온다. 손을 뗄 때
    /// 한 번 보낸다. 화면의 수백 픽셀마다 한 줄씩 나가면 링크가 지나가는 속도로 가득 찬다. 속도 단어는
    /// 모달이라 스핀들을 돌리지 않고 속도만 정한다 — 방향 버튼이 그 속도로 돌리기 시작한다.
    /// </summary>
    [Fact]
    public async Task SpindleSpeed_GoesOutOnceWhenTheDialIsLetGo()
    {
        IControllerProtocol controller = Substitute.For<IControllerProtocol>();
        StatusViewModel status = new(controller, Substitute.For<Core.Machine.IMachineState>(),
            new OverrideViewModel(controller),
            Substitute.For<ICommunicationService>());

        // 드래그: 지나가는 속도들.
        status.SpindleRpmTarget = 3000;
        status.SpindleRpmTarget = 6000;

        await Task.Delay(50);

        await controller.DidNotReceive().SetSpindleSpeedAsync(Arg.Any<double>(), Arg.Any<CancellationToken>());

        // 드롭: 그때 한 번.
        await status.CommitSpindleSpeedCommand.ExecuteAsync(null);

        await controller.Received(1).SetSpindleSpeedAsync(6000, Arg.Any<CancellationToken>());
    }

    /// <summary>속도 0 은 보낼 것이 없다 — 스핀들 정지는 M5 의 일이다.</summary>
    [Fact]
    public async Task SpindleSpeed_OfZero_IsNotSent()
    {
        IControllerProtocol controller = Substitute.For<IControllerProtocol>();
        StatusViewModel status = new(controller, Substitute.For<Core.Machine.IMachineState>(),
            new OverrideViewModel(controller),
            Substitute.For<ICommunicationService>());

        status.SpindleRpmTarget = 0;

        await status.CommitSpindleSpeedCommand.ExecuteAsync(null);

        await controller.DidNotReceive().SetSpindleSpeedAsync(Arg.Any<double>(), Arg.Any<CancellationToken>());
    }
}
