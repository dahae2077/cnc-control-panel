using GrblPilot.Core.Lathe;
using GrblPilot.UI.Features.Lathe;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The two views of one program on their own: the Korean text that mirrors the sequence, reading it
/// back, and the lines the two panes keep in step.
/// </summary>
public sealed class LatheScriptViewModelTests : IDisposable
{
    private readonly ServiceProvider _services = SharedComposition.Create().BuildServiceProvider();

    public void Dispose() => _services.Dispose();

    private LatheScriptViewModel Script => _services.GetRequiredService<LatheScriptViewModel>();

    private LatheSequenceViewModel Sequence => _services.GetRequiredService<LatheSequenceViewModel>();

    private LatheParametersViewModel Numbers => _services.GetRequiredService<LatheParametersViewModel>();

    /// <summary>The text is the sequence said in the operator's own language.</summary>
    [Fact]
    public void TheText_MirrorsTheSequence()
    {
        LatheScriptViewModel script = Script;

        Sequence.Add(LatheStep.Facing(2));
        script.Refresh();

        script.Text.Should().Contain("[단계]").And.Contain("단면 깊이");
    }

    /// <summary>
    /// Reading the text back takes its settings and its steps, and says how many steps it read — the
    /// editor is a file the console can open, so the two cannot mean different things.
    /// </summary>
    [Fact]
    public void ApplyingTheText_TakesItsSettingsAndSteps()
    {
        LatheScriptViewModel script = Script;
        string? status = null;

        script.StatusChanged += (_, text) => status = text;

        script.Text = "소재 = 30\n\n[단계]\n단면 깊이 = 3\n주축정지";
        script.ApplyCommand.Execute(null);

        Sequence.Count.Should().Be(2);
        Sequence.Steps[0].Step.Should().Be(LatheStep.Facing(3));
        Sequence.Steps[1].Step.Should().Be(LatheStep.SpindleOff());
        Numbers.StockDiameter.Should().Be(30, "the script's settings become the console's");
        status.Should().NotBeEmpty();
    }

    /// <summary>A line that cannot be read is reported by number and nothing is taken.</summary>
    [Fact]
    public void ALineThatCannotBeRead_IsReportedAndChangesNothing()
    {
        LatheScriptViewModel script = Script;
        string? status = null;

        script.StatusChanged += (_, text) => status = text;

        Sequence.Add(LatheStep.Facing(1));
        script.Refresh();

        script.Text = "단면 깊이 = 깊게";
        script.ApplyCommand.Execute(null);

        Sequence.Count.Should().Be(1, "a refused script does not touch the sequence");
        status.Should().Contain("Line 1", "the operator is told which line to look at");
    }

    /// <summary>The rebuild press puts the sequence back into the editor, whatever was typed over it.</summary>
    [Fact]
    public void TheRebuildPress_PutsTheSequenceBackIntoTheEditor()
    {
        LatheScriptViewModel script = Script;

        Sequence.Add(LatheStep.Facing(2));
        script.Text = "지워진 텍스트";
        script.RebuildScriptCommand.Execute(null);

        script.Text.Should().Contain("단면 깊이");
    }

    /// <summary>
    /// The machine's line lands in both panes: the program line it reports, and the script line that
    /// asked for it — with the whole block it stands for.
    /// </summary>
    [Fact]
    public void TheMachinesLine_LandsInBothPanes()
    {
        LatheScriptViewModel script = Script;

        script.ShowMachineLine(4).Should().Be(-1, "the machine has not said where it is");

        Sequence.Add(LatheStep.Turning(20, 16, 30));
        script.Refresh();

        int first = Array.FindIndex(script.Text.Split(Environment.NewLine), line => line.StartsWith("외경")) + 1;

        script.Line = first;
        int programLine = script.ProgramLine;
        int span = script.ProgramSpan;

        programLine.Should().BeGreaterThan(0);
        span.Should().BeGreaterThan(1, "a turn is several passes of one script line");

        script.ShowMachineLine(programLine).Should().Be(0,
            "the step the machine is under — not the script line it stands on");
        script.Line.Should().Be(first, "the script line that asked for it");

        // Any line inside the block belongs to the step, and is not dragged back to its first line.
        script.ProgramLine = programLine + span - 1;
        script.ProgramSpan.Should().Be(span);
        script.Line.Should().Be(first);
    }
}
