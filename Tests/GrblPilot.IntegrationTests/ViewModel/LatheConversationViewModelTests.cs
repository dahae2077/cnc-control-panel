/*
 * LatheConversationViewModelTests.cs - part of GrblPilot Integration tests
 *
 * The console's talk: a line in, the step or the correction it names, and an answer a turner can act
 * on — an example for a word that left its sizes out, the grades it has for a material it does not,
 * and the words that take a step back out.
 */

using GrblPilot.Core.Lathe;
using GrblPilot.UI.Features.Lathe;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The conversation against the real parser, narrator and tables. Nothing here needs a sequence: the
/// talk gives back what it read, and the console is what applies it.
/// </summary>
public sealed class LatheConversationViewModelTests : IDisposable
{
    private readonly ServiceProvider _services = SharedComposition.Create().BuildServiceProvider();

    public void Dispose() => _services.Dispose();

    private LatheConversationViewModel Talk => _services.GetRequiredService<LatheConversationViewModel>();

    private static readonly LatheParameters Settings = new()
    {
        StockDiameter = 40, StockLength = 60, StartDiameter = 10, Length = 20, Depth = 1,
        Pitch = 1.5, ThreadPasses = 4, ToolWidth = 3, FeedRate = 200,
    };

    /// <summary>
    /// "도움" is worth more than the bare vocabulary: a turner who has never seen the console reads
    /// "외경 20 16 30" and knows what to type, and finds the words that correct a misheard line.
    /// </summary>
    [Fact]
    public void TheHelp_ShowsAnExampleOfEveryWord_AndHowToCorrect()
    {
        LatheConversationViewModel talk = Talk;

        talk.Submit("도움", Settings);

        string answer = talk.Lines[^1].Text;

        answer.Should().Contain("외경 20 16 30").And.Contain("나사 M16 15").And.Contain("재질 알루미늄");
        answer.Should().Contain("마지막 지워").And.Contain("2번 지워").And.Contain("전부 지워");
        answer.Split('\n').Should().Contain("외경 20 16 30", "each example sits on a line of its own");
        answer.Should().NotContain("단면 0.5 ·", "the examples are a list, not one wrapped paragraph");
    }

    /// <summary>
    /// Every word the parser knows is shown by its own example line — so "도움" does not have to list
    /// the words a second time under "아는 말". The examples are the list: a word lost from them is a
    /// word a turner cannot find.
    /// </summary>
    [Fact]
    public void TheHelp_ShowsEveryKnownWord_AsAnExample_AndDoesNotListThemAgain()
    {
        LatheConversationViewModel talk = Talk;
        ILatheCommandParser parser = _services.GetRequiredService<ILatheCommandParser>();
        parser.Keywords.Should().NotBeEmpty("otherwise this test proves nothing");

        talk.Submit("도움", Settings);

        string answer = talk.Lines[^1].Text;
        string[] lines = answer.Split('\n');

        foreach (string word in parser.Keywords)
            lines.Should().Contain(line => line.Split(' ')[0] == word,
                "the parser knows '{0}', so an example of it starts a line of the answer", word);

        answer.Should().NotContain("아는 말",
            "the examples already say every word — listing them again makes the answer read twice");
    }

    /// <summary>
    /// A grade the table does not have is answered with the ones it does — not with "모르는 말", which
    /// sends the operator looking for a word the console had in fact understood.
    /// </summary>
    [Fact]
    public void AnUnknownMaterial_NamesTheGradesTheTableHas()
    {
        LatheConversationViewModel talk = Talk;

        LatheChatOutcome outcome = talk.Submit("재질 놋쇠", Settings);

        outcome.Material.Should().BeNull();
        talk.Lines[^1].Text.Should().Contain("'놋쇠'").And.Contain("표에 없습니다").And.Contain("알루미늄");
    }

    /// <summary>A material is read with the particle still on its word — "재질은 알루미늄".</summary>
    [Fact]
    public void AMaterial_IsReadWithItsParticle()
    {
        LatheConversationViewModel talk = Talk;

        talk.Submit("재질은 알루미늄", Settings).Material.Should().NotBeNull("the particle rides on the word");
        talk.Submit("재질 황동", Settings).Material!.Name.Should().Be("황동");
    }

    /// <summary>A material line with no grade is asked again, with the grades to choose from.</summary>
    [Fact]
    public void AMaterialWithoutAName_AsksWhichOne()
    {
        LatheConversationViewModel talk = Talk;

        talk.Submit("재질", Settings).Material.Should().BeNull();
        talk.Lines[^1].Text.Should().Contain("어떤 재질").And.Contain("알루미늄");
    }

    /// <summary>Sizes said before the word are answered with what to do first — they are not a step.</summary>
    [Fact]
    public void SizesSaidWithoutAWord_AreAnsweredWithWhatToDoFirst()
    {
        LatheConversationViewModel talk = Talk;

        LatheChatOutcome outcome = talk.Submit("16 30", Settings);

        outcome.Understood.Should().BeFalse();
        talk.Lines[^1].Text.Should().Contain("먼저 말해").And.NotContain("외경");
    }

    /// <summary>
    /// The hint under the box is always on screen — with a sample and the word that lists them all —
    /// so an answer never says them again: it names only what went wrong. When the answers carry the
    /// samples too, the same two words are said three times and the screen reads as noise.
    /// </summary>
    [Fact]
    public void AnAnswer_DoesNotRepeatTheHintUnderTheBox()
    {
        LatheConversationViewModel talk = Talk;
        string hint = talk.Help;

        hint.Should().Contain("외경 16 30").And.Contain("도움", "otherwise this test proves nothing");

        foreach (string said in new[] { string.Empty, "16 30", "우웩" })
        {
            talk.Submit(said, Settings);
            talk.Lines[^1].Text.Should().NotContain("외경 16 30").And.NotContain("도움",
                "the hint is the one place the samples and 도움 are said for '{0}'", said);
        }
    }

    /// <summary>A word whose sizes are missing is answered with its own example, not a generic one.</summary>
    [Fact]
    public void AWordWithoutItsSizes_IsAnsweredWithItsOwnExample()
    {
        LatheConversationViewModel talk = Talk;

        talk.Submit("외경", Settings);

        talk.Lines[^1].Text.Should().Contain("'외경'").And.Contain("모자랍니다").And.Contain("외경 20 16 30");
    }

    /// <summary>
    /// The words that take a step back out are read as an intent: the console owns the list, so it is
    /// the one that answers them.
    /// </summary>
    [Fact]
    public void ACorrection_ComesBackAsAnIntent()
    {
        LatheConversationViewModel talk = Talk;

        talk.Submit("지워", Settings).Intent.Should().Be(LatheChatIntent.Undo);
        talk.Submit("지워줘", Settings).Intent.Should().Be(LatheChatIntent.Undo);
        talk.Submit("마지막 지워", Settings).Intent.Should().Be(LatheChatIntent.Undo);
        talk.Submit("취소", Settings).Intent.Should().Be(LatheChatIntent.Undo);

        talk.Submit("2번 지워", Settings).Should().Match<LatheChatOutcome>(
            outcome => outcome.Intent == LatheChatIntent.Remove && outcome.StepNumber == 2);

        talk.Submit("전부 지워", Settings).Intent.Should().Be(LatheChatIntent.Clear);
        talk.Submit("다 지워", Settings).Intent.Should().Be(LatheChatIntent.Clear);
    }

    /// <summary>The conversation leaves the answer to a correction to the console — it knows the steps.</summary>
    [Fact]
    public void ACorrection_IsNotAnsweredByTheTalkItself()
    {
        LatheConversationViewModel talk = Talk;
        int before = talk.Lines.Count;

        talk.Submit("지워", Settings).Intent.Should().Be(LatheChatIntent.Undo);

        talk.Lines.Should().HaveCount(before + 1, "only the operator's own line was recorded");
    }

    /// <summary>A note that says "지워" is still a note: the note's word is the note.</summary>
    [Fact]
    public void ANoteThatSaysRemove_IsStillANote()
    {
        LatheChatOutcome outcome = Talk.Submit("메모 지워", Settings);

        outcome.Intent.Should().Be(LatheChatIntent.None);
        outcome.Step!.Type.Should().Be(LatheStepType.Comment);
        outcome.Step.Text.Should().Be("지워");
    }

    /// <summary>The line with its particle on the word is still the word — "외경은 16 30".</summary>
    [Fact]
    public void AWordWithItsParticleOn_IsStillTheWord()
    {
        LatheChatOutcome outcome = Talk.Submit("외경은 16 30", Settings);

        outcome.Step.Should().NotBeNull("'외경은' is '외경' with its particle still on");
        outcome.Step!.Type.Should().Be(LatheStepType.Turning);
    }
}
