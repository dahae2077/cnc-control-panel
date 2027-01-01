using FluentAssertions;
using GrblPilot.Core.Input;
using Xunit;

namespace GrblPilot.UnitTests.Input;

public class HangulComposerTests
{
    [Fact]
    public void ComposesBasicSyllable()
    {
        var c = new HangulComposer();
        c.InputJamo('ㅎ');
        c.InputJamo('ㅏ');
        c.InputJamo('ㄴ');
        c.GetDisplayText().Should().Be("한");
    }

    [Fact]
    public void ComposesCompoundVowelAndLiaison()
    {
        var c = new HangulComposer();
        foreach (char j in "ㄱㅗㅏㅎㅏㄱ")
            c.InputJamo(j);
        c.GetDisplayText().Should().Be("과학");
    }

    [Fact]
    public void ComposesCompoundFinalAndSplitsOnVowel()
    {
        var c = new HangulComposer();
        foreach (char j in "ㄷㅏㄹㄱ")
            c.InputJamo(j);
        c.GetDisplayText().Should().Be("닭");

        c.InputJamo('ㅏ'); // dokkaebibul split: 닭 + ㅏ = 달가
        c.GetDisplayText().Should().Be("달가");
    }

    [Fact]
    public void CommitsSyllableWhenConsonantCannotCombine()
    {
        var c = new HangulComposer();
        foreach (char j in "ㄷㅏㄹㄱㅇ")
            c.InputJamo(j);
        c.GetDisplayText().Should().Be("닭ㅇ");
    }

    [Fact]
    public void BackspacePeelsJamoOneByOne()
    {
        var c = new HangulComposer();
        foreach (char j in "ㄱㅏㅂㅅ")
            c.InputJamo(j);
        c.GetDisplayText().Should().Be("값");

        c.Backspace();
        c.GetDisplayText().Should().Be("갑");

        c.Backspace();
        c.GetDisplayText().Should().Be("가");

        c.Backspace();
        c.GetDisplayText().Should().Be("ㄱ");

        c.Backspace();
        c.GetDisplayText().Should().Be("");
    }

    [Fact]
    public void InputLiteralFlushesComposition()
    {
        var c = new HangulComposer();
        c.InputJamo('ㄱ');
        c.InputJamo('ㅏ');
        c.InputLiteral(' ');
        c.InputJamo('ㄴ');
        c.InputJamo('ㅏ');
        c.GetDisplayText().Should().Be("가 나");
    }
}
