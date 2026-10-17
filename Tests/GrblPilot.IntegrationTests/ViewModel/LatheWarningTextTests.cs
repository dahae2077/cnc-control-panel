/*
 * LatheWarningTextTests.cs - part of ioSender test library
 *
 * What the console says about a sequence before it runs: the warnings, in one line.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Lathe;
using GrblPilot.UI.Features.Lathe;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// A warning is said in the operator's words, with the step and the numbers it is about, and a long
/// list is counted rather than wrapped — nothing is refused, and nothing is left unsaid.
/// </summary>
public class LatheWarningTextTests
{
    private readonly LatheWarningText _text = new();

    /// <summary>A sound sequence says nothing at all.</summary>
    [Fact]
    public void NoWarnings_IsAnEmptyLine()
    {
        _text.Compose([]).Should().BeEmpty();
    }

    /// <summary>A cut that runs into the chuck names the step, where it stops and where the bar ends.</summary>
    [Fact]
    public void AChuckCollision_NamesTheStepAndBothNumbers()
    {
        var warning = new LatheWarning
        {
            Kind = LatheWarningKind.ChuckCollision, StepIndex = 1, Axis = 'Z', Value = -70, Limit = -60,
        };

        _text.Compose([warning]).Should().Be("2단계가 바 뒤로 들어갑니다 — Z -70, 바는 -60까지.");
    }

    /// <summary>An out-of-stroke slide says which axis and by how much.</summary>
    [Fact]
    public void AnOutOfStrokeStep_NamesTheAxisAndTheLimit()
    {
        var warning = new LatheWarning
        {
            Kind = LatheWarningKind.StrokeExceeded, StepIndex = 0, Axis = 'X', Value = 45, Limit = 40,
        };

        _text.Compose([warning]).Should().Be("1단계가 X 스트로크를 넘습니다 — 45, 한계 40.");
    }

    /// <summary>The two settings-level warnings are said without a step, because no step is at fault.</summary>
    [Fact]
    public void TheSettingsWarnings_AreSaidWithoutAStep()
    {
        _text.Compose([new LatheWarning { Kind = LatheWarningKind.NoStock }])
            .Should().Be("소재가 없습니다 — 소재를 먼저 걸어 주세요.");

        _text.Compose([new LatheWarning { Kind = LatheWarningKind.NoSpindleCeiling }])
            .Should().Be("표면속도에 상한이 없습니다 — 상한 회전수를 정하세요.");
    }

    /// <summary>A long list is counted: a line that scrolls sideways is a line nobody reads.</summary>
    [Fact]
    public void ALongList_IsCounted()
    {
        LatheWarning[] warnings = Enumerable.Range(0, 5)
            .Select(index => new LatheWarning { Kind = LatheWarningKind.NoSpindleCeiling, StepIndex = index })
            .ToArray();

        string line = _text.Compose(warnings);

        line.Should().Contain("외 2건");
        line.Split(" · ").Should().HaveCount(3, "three warnings are spelled out and the rest counted");
    }
}
