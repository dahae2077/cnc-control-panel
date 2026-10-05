using FluentAssertions;
using GrblPilot.Core.Grbl;
using GrblPilot.UI.Features.MachineStatus;
using NSubstitute;
using Xunit;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// 오버라이드 다이얼(이송·급이송·주축)과 실시간 이송 속도.
/// </summary>
/// <remarks>
/// Grbl 에는 "오버라이드를 150% 로 설정" 하는 명령이 없다 — 실시간 채널로 받는 것은 100% 리셋과
/// ±10(거친)·±1(미세) 스텝뿐이다. 그래서 다이얼이 움직이면 그 차이만큼 스텝이 나가야 하고, 스텝이
/// 도착하기 전의 상태보고(아직 100%)가 값을 되돌리면 안 된다. 후자가 "100% 에서 조정하면 다시
/// 100% 로 돌아온다"는 결함이었다.
/// </remarks>
public sealed class OverrideViewModelTests
{
    private readonly IGrblProtocol _grbl = Substitute.For<IGrblProtocol>();
    private readonly OverrideViewModel _vm;

    public OverrideViewModelTests() => _vm = new OverrideViewModel(_grbl);

    [Fact]
    public async Task FeedOverride_Dialled_StepsTheControllerThere()
    {
        _vm.FeedOverride = 150;

        await _grbl.Received(5).FeedOverrideCoarsePlusAsync(Arg.Any<CancellationToken>());
        await _grbl.DidNotReceive().FeedOverrideCoarseMinusAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void FeedOverride_ReportArrivingBeforeTheStepsLand_DoesNotUndoTheSetting()
    {
        _vm.FeedOverride = 150;

        // 스텝이 아직 링크 위에 있을 때 도착한 보고는 100% 다.
        _vm.ApplyReport(new GrblStateReport { FeedOverride = 100 });

        _vm.FeedOverride.Should().Be(150,
            "the dial must not spring back to 100 while the steps are still on their way");
    }

    [Fact]
    public void FeedOverride_OnceTheControllerAgrees_TheReportsTakeOverAgain()
    {
        _vm.FeedOverride = 150;
        _vm.ApplyReport(new GrblStateReport { FeedOverride = 150 });

        _vm.FeedOverride.Should().Be(150);

        // 리셋이나 다른 송신기가 값을 바꾸면 여기에 나타나야 한다.
        _vm.ApplyReport(new GrblStateReport { FeedOverride = 100 });

        _vm.FeedOverride.Should().Be(100, "the machine is the truth once it has stopped disagreeing");
    }

    [Fact]
    public void FeedOverride_WhenTheControllerNeverMoves_TheReportsWinEventually()
    {
        _vm.FeedOverride = 150;

        // M50 로 꺼 둔 오버라이드처럼 컨트롤러가 끝내 따라오지 않는 경우.
        for (int i = 0; i < 4; i++)
            _vm.ApplyReport(new GrblStateReport { FeedOverride = 100 });

        _vm.FeedOverride.Should().Be(100, "a dial must not keep a value the machine never took");
    }

    [Fact]
    public async Task FeedOverride_DialledDown_StepsTheControllerDown()
    {
        _vm.FeedOverride = 70;

        await _grbl.Received(3).FeedOverrideCoarseMinusAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FeedOverride_ADifferenceThatIsNotATen_UsesFineSteps()
    {
        _vm.FeedOverride = 95;

        await _grbl.Received(5).FeedOverrideFineMinusAsync(Arg.Any<CancellationToken>());
        await _grbl.DidNotReceive().FeedOverrideCoarseMinusAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(500, 200)]
    [InlineData(-20, 10)]
    public void FeedOverride_IsClampedToGrblsRange(int dialled, int expected)
    {
        _vm.FeedOverride = dialled;

        _vm.FeedOverride.Should().Be(expected);
    }

    [Fact]
    public async Task FeedOverride_Edit_LeavesTheOtherDialsAlone()
    {
        _vm.FeedOverride = 120;

        await _grbl.DidNotReceive().SpindleOverrideCoarsePlusAsync(Arg.Any<CancellationToken>());
        await _grbl.DidNotReceive().RapidOverrideResetAsync();

        _vm.SpindleOverride.Should().Be(100);
        _vm.RapidOverride.Should().Be(100);
    }

    [Theory]
    [InlineData(30, 25)]
    [InlineData(60, 50)]
    public async Task RapidOverride_SnapsToAStop_AndSendsTheOneByteGrblHas(int dialled, int expected)
    {
        _vm.RapidOverride = dialled;

        _vm.RapidOverride.Should().Be(expected);

        await (expected switch
        {
            25 => _grbl.Received(1).RapidOverride25Async(),
            50 => _grbl.Received(1).RapidOverride50Async(),
            _ => _grbl.Received(1).RapidOverrideResetAsync(),
        });
    }

    [Fact]
    public async Task RapidOverride_DialledBackToFull_SendsTheResetByte()
    {
        _vm.RapidOverride = 25;
        _vm.RapidOverride = 90; // 90 snaps to the 100 stop

        _vm.RapidOverride.Should().Be(100);

        await _grbl.Received(1).RapidOverrideResetAsync();
    }

    [Fact]
    public async Task RapidOverride_DialledWhereItAlreadyStands_SendsNothing()
    {
        _vm.RapidOverride = 90; // already on the 100 stop

        _vm.RapidOverride.Should().Be(100);

        await _grbl.DidNotReceive().RapidOverrideResetAsync();
    }

    [Fact]
    public async Task SpindleOverride_Dialled_StepsTheController()
    {
        _vm.SpindleOverride = 120;

        await _grbl.Received(2).SpindleOverrideCoarsePlusAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AReportFromTheController_SendsNothing()
    {
        _vm.ApplyReport(new GrblStateReport { FeedOverride = 140, RapidOverride = 50, SpindleOverride = 90 });

        _vm.FeedOverride.Should().Be(140);
        _vm.RapidOverride.Should().Be(50);
        _vm.SpindleOverride.Should().Be(90);

        await _grbl.DidNotReceive().FeedOverrideCoarsePlusAsync(Arg.Any<CancellationToken>());
        await _grbl.DidNotReceive().FeedOverrideFinePlusAsync(Arg.Any<CancellationToken>());
        await _grbl.DidNotReceive().RapidOverride50Async();
        await _grbl.DidNotReceive().SpindleOverrideCoarseMinusAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void FeedRate_IsMirroredFromTheReport()
    {
        _vm.ApplyReport(new GrblStateReport { FeedRate = 850 });

        _vm.FeedRate.Should().Be(850);
    }

    [Fact]
    public void AReport_AnnouncesEveryDialTheWidgetBinds()
    {
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _vm.ApplyReport(new GrblStateReport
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
