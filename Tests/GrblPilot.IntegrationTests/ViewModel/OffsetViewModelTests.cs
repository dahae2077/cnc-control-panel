using GrblPilot.Core.Communication;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;
using GrblPilot.IntegrationTests.Mocks;
using GrblPilot.UI.Features.Offsets;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Tests for OffsetViewModel: coordinate system selection, offset editing,
/// live work-position mirroring, and the Select/Cancel/SetToCurrent commands.
/// </summary>
/// <remarks>
/// Reading the controller's offsets (<c>$#</c>) and parsing them is the protocol's business now
/// (<c>GrblWorkOffsetParser</c>, pinned in GrblPilot.UnitTests); these tests cover what the panel
/// does with the table it is handed — and that both the press (불러오기) and a link coming up ask
/// for it at all.
/// </remarks>
public class OffsetViewModelTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly OffsetViewModel _vm;

    public OffsetViewModelTests()
    {
        _services = new ServiceCollection()
            .AddSingleton<ICommunicationStream>(new MockCommunicationStream())
            .AddSingleton<IControllerProtocol, GrblProtocol>()
            .AddSingleton<IControllerSettings>(provider => provider.GetRequiredService<IControllerProtocol>())
            .AddSingleton<IMachineState, MachineState>()
            .AddSingleton<WorkOffsetSource>()
            .AddSingleton<OffsetViewModel>()
            .BuildServiceProvider();

        _vm = _services.GetRequiredService<OffsetViewModel>();
    }

    [Fact]
    public void OffsetViewModel_DefaultSelection_IsG54WithDisplayName()
    {
        _vm.SelectedCoordinateSystem.Should().Be("G54");
        _vm.SelectedOffsetName.Should().Be("G54 — 작업 좌표계 1");
    }

    [Fact]
    public void SelectOffsetCommand_ChangesSelectionAndDisplayName()
    {
        _vm.SelectOffsetCommand.Execute("G59");

        _vm.SelectedCoordinateSystem.Should().Be("G59");
        _vm.SelectedOffsetName.Should().Be("G59 — 작업 좌표계 6");
    }

    [Fact]
    public void SelectOffsetCommand_IgnoresUnknownCode()
    {
        _vm.SelectOffsetCommand.Execute("G99");

        _vm.SelectedCoordinateSystem.Should().Be("G54");
    }

    [Fact]
    public void SelectOffsetCommand_AcceptsNullParameter()
    {
        _vm.SelectOffsetCommand.Execute(null);

        _vm.SelectedCoordinateSystem.Should().Be("G54");
    }

    [Fact]
    public void SetToCurrentCommand_CopiesLivePositionIntoOffsetFields()
    {
        _vm.CurrentX = 1.25;
        _vm.CurrentY = -2.5;
        _vm.CurrentZ = 3.75;
        _vm.CurrentA = 4.5;

        _vm.SetToCurrentCommand.Execute(null);

        _vm.OffsetX.Should().Be(1.25);
        _vm.OffsetY.Should().Be(-2.5);
        _vm.OffsetZ.Should().Be(3.75);
        _vm.OffsetA.Should().Be(4.5);
    }

    [Fact]
    public void CancelOffsetCommand_RestoresCachedValues()
    {
        _vm.OffsetX = 99.0;
        _vm.OffsetA = 99.0;

        _vm.CancelOffsetCommand.Execute(null);

        _vm.OffsetX.Should().Be(0.0);
        _vm.OffsetA.Should().Be(0.0);
        _vm.StatusMessage.Should().Contain("G54");
    }

    [Fact]
    public void OnStatusReportReceived_MirrorsWorkPosition()
    {
        _vm.OnStatusReportReceived(new ControllerState
        {
            State = ControllerStatus.Idle,
            WorkPosition = new Point6D { X = 10, Y = 20, Z = 30, A = 40 },
        });

        _vm.CurrentX.Should().Be(10);
        _vm.CurrentY.Should().Be(20);
        _vm.CurrentZ.Should().Be(30);
        _vm.CurrentA.Should().Be(40);
    }

    [Fact]
    public void OnStatusReportReceived_ThenSetToCurrent_ProducesReportedValues()
    {
        _vm.OnStatusReportReceived(new ControllerState
        {
            State = ControllerStatus.Idle,
            WorkPosition = new Point6D { X = 1, Y = 2, Z = 3, A = 4 },
        });

        _vm.SetToCurrentCommand.Execute(null);

        _vm.OffsetX.Should().Be(1);
        _vm.OffsetY.Should().Be(2);
        _vm.OffsetZ.Should().Be(3);
        _vm.OffsetA.Should().Be(4);
    }

    [Fact]
    public void SwitchingCoordinateSystems_ResetsEditedValuesToCache()
    {
        _vm.SelectOffsetCommand.Execute("G55");
        _vm.OffsetX = 42.0;

        _vm.SelectOffsetCommand.Execute("G56");

        _vm.OffsetX.Should().Be(0.0);
    }

    [Fact]
    public void ApplyOffsets_PublishesTheWorkSystemsToTheViewer()
    {
        // The toolpath viewer needs these to place a program in the machine frame.
        _vm.ApplyOffsets(new Dictionary<string, Point6D>
        {
            ["G54"] = new() { X = 10d, Y = 20d, Z = 30d },
            ["G55"] = new() { X = -1.5d, Y = 0d, Z = 2d },
            ["G59"] = new() { X = 0d, Y = 0d, Z = -5d },
            ["G92"] = new() { X = 1d, Y = 1d, Z = 1d },
        });

        WorkOffsetSource source = _services.GetRequiredService<WorkOffsetSource>();

        source.GetOffset(1).Should().Be(new Point3D(10d, 20d, 30d));
        source.GetOffset(2).Should().Be(new Point3D(-1.5d, 0d, 2d));
        source.GetOffset(3).Should().Be(new Point3D(0d, 0d, 0d), "G56 was not reported");
        source.GetOffset(6).Should().Be(new Point3D(0d, 0d, -5d));
    }

    [Fact]
    public void ApplyOffsets_PublishesThePredefinedPositionsAndTheG92Offset()
    {
        // The same table carries the return positions and the temporary offset, and those
        // have to reach the model as well: the NGC parameters #5161/#5181/#5211 read them.
        _vm.ApplyOffsets(new Dictionary<string, Point6D>
        {
            ["G28"] = new() { X = 1d, Y = 2d, Z = 3d },
            ["G30"] = new() { X = -1d, Y = 0d, Z = 0d },
            ["G92"] = new() { X = 0.5d, Y = 0d, Z = -0.25d },
        });

        WorkOffsetSource source = _services.GetRequiredService<WorkOffsetSource>();
        IMachineState state = _services.GetRequiredService<IMachineState>();

        source.GetPredefinedPosition(1).Should().Be(new Point3D(1d, 2d, 3d));
        source.GetPredefinedPosition(2).Should().Be(new Point3D(-1d, 0d, 0d));

        state.GetG92Offset().X.Should().Be(0.5d);
        state.GetG92Offset().Z.Should().Be(-0.25d);
    }

    // ── 컨트롤러에서 읽기 (불러오기) ─────────────────────────
    //
    // 이 패널이 컨트롤러가 들고 있는 표를 읽는 유일한 길이다. 읽지 않으면 화면은 캐시가 시작한
    // 0.000 이고 — 뷰어의 작업 좌표계 frame 과 툴 길이 계산도 0 위에 서고 — 저장을 누르면 그 0 이
    // 기계의 표를 덮는다.

    [Fact]
    public async Task LoadOffsetCommand_FillsTheFieldsWithWhatTheControllerHolds()
    {
        var controller = Substitute.For<IControllerProtocol>();
        controller.LoadWorkOffsetsAsync(Arg.Any<CancellationToken>())
                  .Returns(new Dictionary<string, Point6D>
                  {
                      ["G54"] = new() { X = 10d, Y = 20d, Z = 30d, A = 40d },
                  });

        var vm = new OffsetViewModel(controller, new WorkOffsetSource(), Substitute.For<IMachineState>());

        await vm.LoadOffsetCommand.ExecuteAsync(null);

        vm.OffsetX.Should().Be(10d);
        vm.OffsetY.Should().Be(20d);
        vm.OffsetZ.Should().Be(30d);
        vm.OffsetA.Should().Be(40d);
        vm.IsLoading.Should().BeFalse("읽기가 끝났으면 진행 표시도 끝난다");
        vm.StatusMessage.Should().Contain("1");
    }

    [Fact]
    public async Task LoadOffsetCommand_HandsTheOriginsToTheViewerAndTheMachineModel()
    {
        var controller = Substitute.For<IControllerProtocol>();
        controller.LoadWorkOffsetsAsync(Arg.Any<CancellationToken>())
                  .Returns(new Dictionary<string, Point6D>
                  {
                      ["G55"] = new() { X = -1d, Y = 2d, Z = 3d },
                      ["G92"] = new() { X = 0.5d, Y = 0d, Z = 0d },
                  });

        IMachineState machine = Substitute.For<IMachineState>();
        var offsets = new WorkOffsetSource();
        var vm = new OffsetViewModel(controller, offsets, machine);

        await vm.LoadOffsetCommand.ExecuteAsync(null);

        // #5221 (G55 의 X) 를 읽는 쪽과 뷰어의 작업 좌표계 frame 이 같은 표를 본다.
        offsets.GetOffset(2).Should().Be(new Point3D(-1d, 2d, 3d));
        machine.Received(1).SetG92Offset(Arg.Is<Point6D>(p => p.X == 0.5d));
    }

    [Fact]
    public async Task A_LinkComingUp_ReadsTheOffsetsWithoutAPress()
    {
        // 연결하자마자 화면·뷰어가 기계의 좌표계를 알고 있어야 한다: 운영자가 불러오기를 누르는 것을
        // 잊으면 프로그램이 엉뚱한 원점 위에 그려진다.
        var controller = Substitute.For<IControllerProtocol>();
        controller.LoadWorkOffsetsAsync(Arg.Any<CancellationToken>())
                  .Returns(new Dictionary<string, Point6D> { ["G54"] = new() { X = 5d } });

        var comm = Substitute.For<ICommunicationService>();
        var vm = new OffsetViewModel(controller, new WorkOffsetSource(), Substitute.For<IMachineState>(),
                                     dispatcher: null, commService: comm);

        comm.Connected += Raise.Event<EventHandler>(comm, EventArgs.Empty);

        await WaitForAsync(() => vm.OffsetX == 5d);
    }

    [Fact]
    public void A_LinkComingUp_WhileAProgramRuns_LeavesTheReadToTheOperator()
    {
        // $# 의 답은 "ok" 로 끝난다. 프로그램이 흘러가는 중에 읽으면 그 ok 를 자기 줄의 승인으로
        // 읽어 흐름제어가 어긋난다 — 그 한 경우는 운영자의 불러오기 몫이다.
        var controller = Substitute.For<IControllerProtocol>();
        controller.LoadWorkOffsetsAsync(Arg.Any<CancellationToken>())
                  .Returns(new Dictionary<string, Point6D>());

        var comm = Substitute.For<ICommunicationService>();
        var jobs = Substitute.For<IJobRunner>();
        jobs.State.Returns(JobState.Running);

        var vm = new OffsetViewModel(controller, new WorkOffsetSource(), Substitute.For<IMachineState>(),
                                     dispatcher: null, commService: comm, jobs: jobs);

        comm.Connected += Raise.Event<EventHandler>(comm, EventArgs.Empty);

        controller.DidNotReceive().LoadWorkOffsetsAsync(Arg.Any<CancellationToken>());
        vm.IsControllerConnected.Should().BeTrue("링크는 열렸다 — 읽지만 하지 않는다");
        vm.StatusMessage.Should().NotBeEmpty("읽지 않은 이유를 화면에 남긴다");
    }

    [Fact]
    public void TheControllerCommands_AreGatedOnTheLink()
    {
        var controller = Substitute.For<IControllerProtocol>();
        controller.LoadWorkOffsetsAsync(Arg.Any<CancellationToken>())
                  .Returns(new Dictionary<string, Point6D>());

        var comm = Substitute.For<ICommunicationService>();
        var vm = new OffsetViewModel(controller, new WorkOffsetSource(), Substitute.For<IMachineState>(),
                                     dispatcher: null, commService: comm);

        vm.CanControl.Should().BeFalse("링크가 없으면 컨트롤러 명령은 갈 곳이 없다");
        vm.LoadOffsetCommand.CanExecute(null).Should().BeFalse();
        vm.SaveOffsetCommand.CanExecute(null).Should().BeFalse();

        comm.Connected += Raise.Event<EventHandler>(comm, EventArgs.Empty);

        vm.LoadOffsetCommand.CanExecute(null).Should().BeTrue();
        vm.SaveOffsetCommand.CanExecute(null).Should().BeTrue();

        comm.Disconnected += Raise.Event<EventHandler>(comm, EventArgs.Empty);

        vm.CanControl.Should().BeFalse();
        vm.LoadOffsetCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task LoadOffsetCommand_WhenTheControllerWillNotAnswer_KeepsTheCacheAndSaysSo()
    {
        var controller = Substitute.For<IControllerProtocol>();
        controller.LoadWorkOffsetsAsync(Arg.Any<CancellationToken>())
                  .Returns(Task.FromException<IReadOnlyDictionary<string, Point6D>>(
                      new InvalidOperationException("no answer")));

        var vm = new OffsetViewModel(controller, new WorkOffsetSource(), Substitute.For<IMachineState>());

        await vm.LoadOffsetCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Contain("실패");
        vm.OffsetX.Should().Be(0d, "읽지 못한 표가 캐시를 지우지는 않는다");
        vm.IsLoading.Should().BeFalse();
    }

    /// <summary>
    /// Waits for the read a link event starts: that work is fired off, so the test has to wait for it
    /// to land rather than read a value the event handler is still on its way to writing.
    /// </summary>
    private static async Task WaitForAsync(Func<bool> condition)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(2);

        while (!condition() && DateTime.UtcNow < deadline)
            await Task.Delay(10);

        condition().Should().BeTrue("a read the link started must land within two seconds");
    }

    public void Dispose()
    {
        _services.Dispose();
    }
}
