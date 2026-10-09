using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Features.Tools;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Reading the table the controller keeps back into the tools panel (<c>$#</c> → <c>[TLB:…]</c>).
/// The panel could only ever write: a length could be sent to the machine and stored there, and what
/// the machine then held could never be read back into the app.
/// </summary>
/// <remarks>
/// An answer that lists nothing must not wipe the rows the operator built — the controller keeping
/// no table is not the same fact as "the table is wrong" — so the empty answer is pinned here too.
/// </remarks>
public class ToolTableReadTests : IDisposable
{
    private readonly IDiagnosticsService _diagnostics = Substitute.For<IDiagnosticsService>();
    private readonly IMessageBoxService _messageBox = Substitute.For<IMessageBoxService>();
    private readonly IControllerProtocol _controller = Substitute.For<IControllerProtocol>();
    private readonly ICommunicationService _commService = Substitute.For<ICommunicationService>();
    private readonly string _path;

    public ToolTableReadTests()
    {
        _path = Path.Combine(Path.GetTempPath(), $"tools-read-{Guid.NewGuid():N}.json");

        var stream = Substitute.For<GrblPilot.Core.Communication.ICommunicationStream>();
        stream.IsOpen.Returns(true);
        _commService.ActiveStream.Returns(stream);
    }

    public void Dispose()
    {
        if (File.Exists(_path))
            File.Delete(_path);
    }

    private ToolViewModel CreateViewModel() =>
        new(_diagnostics, _messageBox, _controller, _commService, filePath: _path);

    private void AnswerWith(params ControllerToolEntry[] tools) =>
        _controller.LoadToolTableAsync(Arg.Any<CancellationToken>()).Returns(tools);

    [Fact]
    public void ReadFromController_WithoutALink_CannotBePressed()
    {
        // 연결 없이 누르면 아무 일도 없이 "읽었다"는 말만 남는다 — 그 무음 실패를 막는 게 이 게이트다.
        var offline = new ToolViewModel(_diagnostics, _messageBox, _controller, filePath: _path);

        offline.ReadFromControllerCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task ReadFromController_FillsTheTableWithWhatTheMachineHolds()
    {
        ToolViewModel vm = CreateViewModel();

        AnswerWith(new ControllerToolEntry
        {
            ToolNumber = 7,
            Offset = new Point3D(0d, 0d, -12.5d),
            Diameter = 6d,
            Description = "Drill 6mm"
        });

        await vm.ReadFromControllerCommand.ExecuteAsync(null);

        vm.Tools.Should().HaveCount(1);
        vm.Tools[0].ToolNumber.Should().Be(7);
        vm.Tools[0].LengthOffset.Should().Be(-12.5d, "TLB's Z is the length a G43 applies");
        vm.Tools[0].Diameter.Should().Be(6d);
        vm.Tools[0].Description.Should().Be("Drill 6mm");
        vm.StatusMessage.Should().Contain("1", "what the press did has to be said on the panel");
    }

    [Fact]
    public async Task ReadFromController_ReplacesTheRowsThePanelHeld()
    {
        ToolViewModel vm = CreateViewModel();
        vm.Tools.Add(new ToolEntry { ToolNumber = 1, LengthOffset = -1d });

        AnswerWith(new ControllerToolEntry { ToolNumber = 7, Offset = new Point3D(0d, 0d, -12.5d) });

        await vm.ReadFromControllerCommand.ExecuteAsync(null);

        vm.Tools.Should().HaveCount(1);
        vm.Tools[0].ToolNumber.Should().Be(7, "what the panel shows is what the machine holds");
    }

    [Fact]
    public async Task ReadFromController_WhenTheMachineHoldsNoTable_KeepsTheRowsInHand()
    {
        ToolViewModel vm = CreateViewModel();
        vm.Tools.Add(new ToolEntry { ToolNumber = 1, LengthOffset = -1d });

        AnswerWith();

        await vm.ReadFromControllerCommand.ExecuteAsync(null);

        vm.Tools.Should().HaveCount(1, "an empty answer is not the operator's rows being wrong");
        vm.StatusMessage.Should().Contain("no tool table");
    }

    [Fact]
    public async Task ReadFromController_WhenTheReadFails_SaysSoAndKeepsTheRowsInHand()
    {
        ToolViewModel vm = CreateViewModel();
        vm.Tools.Add(new ToolEntry { ToolNumber = 1, LengthOffset = -1d });

        _controller.LoadToolTableAsync(Arg.Any<CancellationToken>())
                   .Returns(Task.FromException<IReadOnlyList<ControllerToolEntry>>(
                       new InvalidOperationException("link down")));

        await vm.ReadFromControllerCommand.ExecuteAsync(null);

        vm.Tools.Should().HaveCount(1);
        vm.StatusMessage.Should().Contain("link down");
    }
}
