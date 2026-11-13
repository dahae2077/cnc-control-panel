using FluentAssertions;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.MachineStatus;
using NSubstitute;
using Xunit;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// 오버라이드 다이얼(이송·급이송·주축)과 실시간 이송 속도.
/// </summary>
/// <remarks>
/// 컨트롤러에는 "오버라이드를 150% 로 설정" 하는 명령이 없다 — 받는 것은 100% 리셋과 스텝뿐이고,
/// 그 스텝 크기(거친·미세)는 프로토콜이 안다. 그래서 다이얼이 움직이면 <b>차이</b>만 나가고, 그
/// 차이를 어떻게 실현할지는 <see cref="IControllerProtocol.StepFeedOverrideAsync"/> 가 정한다.
/// 스텝이 도착하기 전의 상태보고(아직 100%)가 값을 되돌리면 안 된다.
/// </remarks>
public sealed class OverrideViewModelTests
{
    private readonly IControllerProtocol _controller = Substitute.For<IControllerProtocol>();
    private readonly OverrideViewModel _vm;

    public OverrideViewModelTests() => _vm = new OverrideViewModel(_controller);

    [Fact]
    public async Task FeedOverride_Dialled_TellsTheControllerTheDifference()
    {
        _vm.FeedOverride = 150;

        await _controller.Received(1).StepFeedOverrideAsync(50, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void FeedOverride_ReportArrivingBeforeTheStepsLand_DoesNotUndoTheSetting()
    {
        _vm.FeedOverride = 150;

        // 스텝이 아직 링크 위에 있을 때 도착한 보고는 100% 다.
        _vm.ApplyReport(new ControllerState { FeedOverride = 100 });

        _vm.FeedOverride.Should().Be(150,
            "the dial must not spring back to 100 while the steps are still on their way");
    }

    [Fact]
    public void FeedOverride_OnceTheControllerAgrees_TheReportsTakeOverAgain()
    {
        _vm.FeedOverride = 150;
        _vm.ApplyReport(new ControllerState { FeedOverride = 150 });

        _vm.FeedOverride.Should().Be(150);

        // 리셋이나 다른 송신기가 값을 바꾸면 여기에 나타나야 한다.
        _vm.ApplyReport(new ControllerState { FeedOverride = 100 });

        _vm.FeedOverride.Should().Be(100, "the machine is the truth once it has stopped disagreeing");
    }

    [Fact]
    public void FeedOverride_WhenTheControllerNeverMoves_TheReportsWinEventually()
    {
        _vm.FeedOverride = 150;

        // M50 로 꺼 둔 오버라이드처럼 컨트롤러가 끝내 따라오지 않는 경우.
        for (int i = 0; i < 4; i++)
            _vm.ApplyReport(new ControllerState { FeedOverride = 100 });

        _vm.FeedOverride.Should().Be(100, "a dial must not keep a value the machine never took");
    }

    [Fact]
    public async Task FeedOverride_DialledDown_TellsTheControllerTheNegativeDifference()
    {
        _vm.FeedOverride = 70;

        await _controller.Received(1).StepFeedOverrideAsync(-30, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FeedOverride_DialledBackToFull_SendsTheResetInsteadOfStepping()
    {
        _vm.FeedOverride = 150;
        _vm.FeedOverride = 100;

        await _controller.Received(1).ResetFeedOverrideAsync(Arg.Any<CancellationToken>());
        await _controller.Received(1).StepFeedOverrideAsync(50, Arg.Any<CancellationToken>());
        await _controller.DidNotReceive().StepFeedOverrideAsync(-50, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FeedOverride_DialledAnywhereElse_StillSteps()
    {
        _vm.FeedOverride = 130;

        await _controller.Received(1).StepFeedOverrideAsync(30, Arg.Any<CancellationToken>());
        await _controller.DidNotReceive().ResetFeedOverrideAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FeedOverride_ADifferenceThatIsNotATen_IsStillOneDifference()
    {
        _vm.FeedOverride = 95;

        await _controller.Received(1).StepFeedOverrideAsync(-5, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(500, 200)]
    [InlineData(-20, 10)]
    public void FeedOverride_IsClampedToTheControllersRange(int dialled, int expected)
    {
        _vm.FeedOverride = dialled;

        _vm.FeedOverride.Should().Be(expected);
    }

    [Fact]
    public async Task FeedOverride_Edit_LeavesTheOtherDialsAlone()
    {
        _vm.FeedOverride = 120;

        await _controller.DidNotReceive().StepSpindleOverrideAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
        await _controller.DidNotReceive().SetRapidOverrideAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());

        _vm.SpindleOverride.Should().Be(100);
        _vm.RapidOverride.Should().Be(100);
    }

    [Theory]
    [InlineData(30, 25)]
    [InlineData(60, 50)]
    public async Task RapidOverride_SnapsToAStop_AndTellsTheController(int dialled, int expected)
    {
        _vm.RapidOverride = dialled;

        _vm.RapidOverride.Should().Be(expected);

        await _controller.Received(1).SetRapidOverrideAsync(expected, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RapidOverride_DialledBackToFull_SendsTheFullStop()
    {
        _vm.RapidOverride = 25;
        _vm.RapidOverride = 90; // 90 snaps to the 100 stop

        _vm.RapidOverride.Should().Be(100);

        await _controller.Received(1).SetRapidOverrideAsync(100, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RapidOverride_DialledWhereItAlreadyStands_SendsNothing()
    {
        _vm.RapidOverride = 90; // already on the 100 stop

        _vm.RapidOverride.Should().Be(100);

        await _controller.DidNotReceive().SetRapidOverrideAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SpindleOverride_Dialled_TellsTheControllerTheDifference()
    {
        _vm.SpindleOverride = 120;

        await _controller.Received(1).StepSpindleOverrideAsync(20, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SpindleOverride_DialledBackToFull_SendsTheResetInsteadOfStepping()
    {
        _vm.SpindleOverride = 120;
        _vm.SpindleOverride = 100;

        await _controller.Received(1).ResetSpindleOverrideAsync(Arg.Any<CancellationToken>());
        await _controller.Received(1).StepSpindleOverrideAsync(20, Arg.Any<CancellationToken>());
        await _controller.DidNotReceive().StepSpindleOverrideAsync(-20, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AReportFromTheController_SendsNothing()
    {
        _vm.ApplyReport(new ControllerState { FeedOverride = 140, RapidOverride = 50, SpindleOverride = 90 });

        _vm.FeedOverride.Should().Be(140);
        _vm.RapidOverride.Should().Be(50);
        _vm.SpindleOverride.Should().Be(90);

        await _controller.DidNotReceive().StepFeedOverrideAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
        await _controller.DidNotReceive().StepSpindleOverrideAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
        await _controller.DidNotReceive().SetRapidOverrideAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void FeedRate_IsMirroredFromTheReport()
    {
        _vm.ApplyReport(new ControllerState { FeedRate = 850 });

        _vm.FeedRate.Should().Be(850);
    }

    [Fact]
    public void AReport_AnnouncesEveryDialTheWidgetBinds()
    {
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _vm.ApplyReport(new ControllerState
        {
            FeedRate = 100,
            FeedOverride = 130,
            RapidOverride = 50,
            SpindleOverride = 90,
        });

        changed
            .Should().Contain(nameof(OverrideViewModel.FeedRate))
            .And.Contain(nameof(OverrideViewModel.FeedOverride))
            .And.Contain(nameof(OverrideViewModel.RapidOverride))
            .And.Contain(nameof(OverrideViewModel.SpindleOverride));
    }
}
