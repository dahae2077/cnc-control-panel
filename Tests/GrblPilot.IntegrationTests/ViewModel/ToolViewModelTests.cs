using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Features.Tools;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Tests for ToolViewModel / ToolEntry: table editing, the fields the tool panel's rows bind to, and
/// the save↔load round trip that keeps the table from one session to the next.
/// </summary>
public class ToolViewModelTests : IDisposable
{
    private readonly IDiagnosticsService _diagnostics = Substitute.For<IDiagnosticsService>();
    private readonly IMessageBoxService _messageBox = Substitute.For<IMessageBoxService>();
    private readonly List<string> _files = new();
    private readonly ToolViewModel _vm;

    public ToolViewModelTests()
    {
        // 표를 담을 파일은 테스트마다 새로 만든다. 기본 경로("tools.json")는 테스트 출력 폴더에 있고,
        // 거기 남은 파일이 있으면 '비어 있다'가 거짓이 되거나 남의 표를 읽게 된다.
        _vm = new ToolViewModel(_diagnostics, _messageBox, ToolsFile());
    }

    public void Dispose()
    {
        foreach (string path in _files)
        {
            Delete(path);
            Delete(path + ".invalid");
        }
    }

    // ── Editing the table ───────────────────────────────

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

    // ── The round trip: save writes the table, load reads it back ──

    [Fact]
    public void SaveTools_ThenANewViewModel_ReadsTheSavedTableBack()
    {
        // 저장 왕복: 저장한 표가 다음 세션(새 ViewModel)에 그대로 살아나야 한다. 이어진 코드가 없던
        // 동안에는 표가 세션마다 사라졌다.
        string path = ToolsFile();

        var saving = NewViewModel(path);
        saving.Tools.Add(new ToolEntry
        {
            ToolNumber = 7,
            Description = "End mill 6mm",
            LengthOffset = -42.5,
            DiameterOffset = 0.02,
            Diameter = 6.0,
            ToolType = "EndMill",
            Comment = "roughing",
        });
        saving.Tools.Add(new ToolEntry { ToolNumber = 9, LengthOffset = 3.25 });
        saving.SaveToolsCommand.Execute(null);

        var loaded = NewViewModel(path);

        loaded.Tools.Should().HaveCount(2);

        ToolEntry first = loaded.Tools[0];
        first.ToolNumber.Should().Be(7);
        first.Description.Should().Be("End mill 6mm");
        first.LengthOffset.Should().Be(-42.5);
        first.DiameterOffset.Should().Be(0.02);
        first.Diameter.Should().Be(6.0);
        first.ToolType.Should().Be("EndMill");
        first.Comment.Should().Be("roughing");

        // 뷰어가 G43 H…를 배치할 때 읽는 표도 함께 살아난다.
        loaded.GetToolLengths()[9].Should().Be(3.25);
    }

    [Fact]
    public void LoadToolsCommand_ReadsBackWhatChangedOnDisk()
    {
        string path = ToolsFile();

        var vm = NewViewModel(path);
        vm.Tools.Add(new ToolEntry { ToolNumber = 1, LengthOffset = 1.0 });
        vm.SaveToolsCommand.Execute(null);

        // 외부에서 고친 파일: 같은 자리에 다른 표를 둔다.
        File.WriteAllText(path, """
            [ { "ToolNumber": 4, "Description": "hand edited", "LengthOffset": -8.5 } ]
            """);

        vm.LoadToolsCommand.Execute(null);

        vm.Tools.Should().HaveCount(1);
        vm.Tools[0].ToolNumber.Should().Be(4);
        vm.Tools[0].Description.Should().Be("hand edited");
        vm.Tools[0].LengthOffset.Should().Be(-8.5);
        vm.SelectedTool.Should().Be(vm.Tools[0]);
        vm.StatusMessage.Should().NotBeEmpty("버튼을 누른 결과는 상태 줄에 남는다");
    }

    [Fact]
    public void LoadTools_FromAHandWrittenFile_ReadsKeysWhateverTheirCase()
    {
        string path = ToolsFile("""[ { "toolNumber": 11, "lengthOffset": -3.5 } ]""");

        var vm = NewViewModel(path);

        vm.Tools.Should().HaveCount(1);
        vm.Tools[0].ToolNumber.Should().Be(11);
        vm.Tools[0].LengthOffset.Should().Be(-3.5);
    }

    // ── What a load has to survive ──────────────────────

    [Fact]
    public void Constructing_WithNoFile_StartsEmptyAndSaysNothingToTheOperator()
    {
        // 처음 설치한 앱에는 저장된 표가 없다: 실패가 아니라 평소의 모습이다.
        var vm = NewViewModel(ToolsFile());

        vm.Tools.Should().BeEmpty();
        _messageBox.DidNotReceive().ShowError(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public void LoadToolsCommand_WithNoFile_KeepsTheTableAndReportsNoFailure()
    {
        var vm = NewViewModel(ToolsFile());
        vm.Tools.Add(new ToolEntry { ToolNumber = 3, LengthOffset = -1.5 });

        vm.LoadToolsCommand.Execute(null);

        vm.Tools.Should().HaveCount(1, "읽을 파일이 없다고 메모리에 있던 표를 지우지는 않는다");
        _messageBox.DidNotReceive().ShowError(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public void Constructing_WithABrokenFile_KeepsTheFileAsideAndStartsEmpty()
    {
        string path = ToolsFile("{ this is not a tool table");

        var vm = NewViewModel(path);

        vm.Tools.Should().BeEmpty();
        File.Exists(path + ".invalid").Should().BeTrue("깨진 파일은 버리지 않고 살려 둔다");
        _diagnostics.Received().LogWarning(Arg.Any<string>());
        // 앱이 뜨는 순간에는 대화상자를 세우지 않는다 — 기록만 남긴다.
        _messageBox.DidNotReceive().ShowError(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public void LoadToolsCommand_WithABrokenFile_TellsTheOperatorAndKeepsTheTableInHand()
    {
        string path = ToolsFile();

        var vm = NewViewModel(path);
        vm.Tools.Add(new ToolEntry { ToolNumber = 5, LengthOffset = -2.0 });
        vm.SaveToolsCommand.Execute(null);

        File.WriteAllText(path, "{ broken");

        vm.LoadToolsCommand.Execute(null);

        vm.Tools.Should().HaveCount(1, "읽지 못한 파일이 메모리에 있던 표를 지우지는 않는다");
        File.Exists(path + ".invalid").Should().BeTrue();
        _messageBox.Received().ShowError(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public void LoadTools_WithARepeatedToolNumber_KeepsBothRowsAndLogsIt()
    {
        string path = ToolsFile("""
            [ { "ToolNumber": 2, "LengthOffset": -1.0 },
              { "ToolNumber": 2, "LengthOffset": -4.0 } ]
            """);

        var vm = NewViewModel(path);

        vm.Tools.Should().HaveCount(2, "그리드는 항목마다 한 줄을 보여 준다");
        vm.GetToolLengths()[2].Should().Be(-4.0, "G43 H…가 읽는 길이는 마지막 줄의 것이다");
        _diagnostics.Received().LogWarning(Arg.Any<string>());
    }

    // ── Helpers ─────────────────────────────────────────

    /// <summary>A tools file of its own for one test, so no two tests ever share a table.</summary>
    private string ToolsFile(string? contents = null)
    {
        string path = Path.Combine(Path.GetTempPath(), $"grblpilot-tools-{Guid.NewGuid():N}.json");
        _files.Add(path);

        if (contents is not null)
            File.WriteAllText(path, contents);

        return path;
    }

    /// <summary>A view model over <paramref name="path"/> — what the app does at startup.</summary>
    private ToolViewModel NewViewModel(string path) => new(_diagnostics, _messageBox, path);

    private static void Delete(string path)
    {
        if (File.Exists(path))
            File.Delete(path);
    }
}
