using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Features.Tools;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Tests for ToolViewModel / ToolEntry: table editing and the fields the
/// Avalonia ToolView row template binds to.
/// </summary>
public class ToolViewModelTests
{
    private readonly ToolViewModel _vm;

    public ToolViewModelTests()
    {
        _vm = new ToolViewModel(Substitute.For<IDiagnosticsService>(), Substitute.For<IMessageBoxService>());
    }

    [Fact]
    public void ToolViewModel_StartsEmpty()
    {
        _vm.Tools.Should().BeEmpty();
        _vm.CanRemove.Should().BeFalse();
    }

    [Fact]
    public void AddToolCommand_AssignsSequentialNumbers_AndSelectsNewEntry()
    {
        _vm.AddToolCommand.Execute(null);
        _vm.AddToolCommand.Execute(null);

        _vm.Tools.Should().HaveCount(2);
        _vm.Tools[0].ToolNumber.Should().Be(1);
        _vm.Tools[1].ToolNumber.Should().Be(2);
        _vm.SelectedTool.Should().Be(_vm.Tools[1]);
        _vm.CanRemove.Should().BeTrue();
    }

    [Fact]
    public void RemoveToolCommand_RemovesSelectedEntry()
    {
        _vm.AddToolCommand.Execute(null);
        _vm.AddToolCommand.Execute(null);
        _vm.SelectedTool = _vm.Tools[0];

        _vm.RemoveToolCommand.Execute(null);

        _vm.Tools.Should().HaveCount(1);
        _vm.Tools[0].ToolNumber.Should().Be(2);
    }

    [Fact]
    public void RemoveToolCommand_WithoutSelection_IsNoOp()
    {
        _vm.AddToolCommand.Execute(null);
        _vm.SelectedTool = null;

        _vm.RemoveToolCommand.Execute(null);

        _vm.Tools.Should().HaveCount(1);
    }

    [Fact]
    public void ToolEntry_ExposesFieldsBoundByToolView()
    {
        var entry = new ToolEntry
        {
            ToolNumber = 3,
            Description = "End mill 6mm",
            LengthOffset = -12.5,
            DiameterOffset = 0.02,
            Diameter = 6.0,
            ToolType = "EndMill",
            Comment = "roughing",
        };

        entry.ToolNumber.Should().Be(3);
        entry.Description.Should().Be("End mill 6mm");
        entry.LengthOffset.Should().Be(-12.5);
        entry.DiameterOffset.Should().Be(0.02);
        entry.Diameter.Should().Be(6.0);
        entry.ToolType.Should().Be("EndMill");
        entry.Comment.Should().Be("roughing");
    }

    [Fact]
    public void ToolEntry_Defaults_AreZeroAndEmpty()
    {
        var entry = new ToolEntry();

        entry.LengthOffset.Should().Be(0.0);
        entry.DiameterOffset.Should().Be(0.0);
        entry.ToolType.Should().BeEmpty();
        entry.Comment.Should().BeEmpty();
    }

    [Fact]
    public void TheToolTable_IsWhatAProgramsG43Reads()
    {
        // The viewer places a program's G43 H… from this table: the controller reports its work
        // offsets, not the lengths of the tools, so the tools panel is the only source for them.
        _vm.Tools.Add(new ToolEntry { ToolNumber = 1, LengthOffset = -42.5 });
        _vm.Tools.Add(new ToolEntry { ToolNumber = 7, LengthOffset = 3.25 });

        IReadOnlyDictionary<int, double> lengths = _vm.GetToolLengths();

        lengths.Should().HaveCount(2);
        lengths[1].Should().Be(-42.5);
        lengths[7].Should().Be(3.25);
    }
}