using GrblPilot.Core.GCode.Editing;

namespace GrblPilot.UnitTests.GCode.Editing;

public sealed class GCodeSyntaxHighlighterTests
{
    [Fact]
    public void Tokenize_EmptyOrNull_ReturnsEmpty()
    {
        GCodeSyntaxHighlighter.Tokenize(null).Should().BeEmpty();
        GCodeSyntaxHighlighter.Tokenize(string.Empty).Should().BeEmpty();
    }

    [Fact]
    public void Tokenize_StandardMove_ClassifiesWordsLosslessly()
    {
        const string line = "G0 X10.5 Y-2.25 Z0 F500";
        IReadOnlyList<GCodeSyntaxSpan> spans = GCodeSyntaxHighlighter.Tokenize(line);

        Reconstruct(line, spans).Should().Be(line);

        spans.Where(s => s.Kind != GCodeSyntaxKind.Plain)
            .Select(s => (line.Substring(s.Start, s.Length), s.Kind))
            .Should().Equal(
                ("G0", GCodeSyntaxKind.GCode),
                ("X", GCodeSyntaxKind.AxisX),
                ("10.5", GCodeSyntaxKind.Number),
                ("Y", GCodeSyntaxKind.AxisY),
                ("-2.25", GCodeSyntaxKind.Number),
                ("Z", GCodeSyntaxKind.AxisZ),
                ("0", GCodeSyntaxKind.Number),
                ("F", GCodeSyntaxKind.Parameter),
                ("500", GCodeSyntaxKind.Number));
    }

    [Fact]
    public void Tokenize_FractionalGCodeAndMCode_KeepsCodeTogether()
    {
        const string line = "G38.2 Z-10 M3 S12000";
        IReadOnlyList<GCodeSyntaxSpan> spans = GCodeSyntaxHighlighter.Tokenize(line);

        Reconstruct(line, spans).Should().Be(line);
        spans.Should().Contain(s => s.Kind == GCodeSyntaxKind.GCode && line.Substring(s.Start, s.Length) == "G38.2");
        spans.Should().Contain(s => s.Kind == GCodeSyntaxKind.MCode && line.Substring(s.Start, s.Length) == "M3");
        spans.Should().Contain(s => s.Kind == GCodeSyntaxKind.Parameter && line.Substring(s.Start, s.Length) == "S");
    }

    [Fact]
    public void Tokenize_GrblSystemCommands_HighlightsPrefix()
    {
        const string jog = "$J=G91 X10 F500";
        IReadOnlyList<GCodeSyntaxSpan> jogSpans = GCodeSyntaxHighlighter.Tokenize(jog);
        Reconstruct(jog, jogSpans).Should().Be(jog);
        jogSpans[0].Should().Be(new GCodeSyntaxSpan(0, 2, GCodeSyntaxKind.SystemCommand));
        jogSpans[1].Should().Be(new GCodeSyntaxSpan(2, 1, GCodeSyntaxKind.Operator));
        jogSpans[2].Should().Be(new GCodeSyntaxSpan(3, 3, GCodeSyntaxKind.GCode));

        const string setting = "$100=250.0";
        IReadOnlyList<GCodeSyntaxSpan> settingSpans = GCodeSyntaxHighlighter.Tokenize(setting);
        Reconstruct(setting, settingSpans).Should().Be(setting);
        settingSpans[0].Should().Be(new GCodeSyntaxSpan(0, 4, GCodeSyntaxKind.SystemCommand));
    }

    [Fact]
    public void Tokenize_CommentsAndVariables_ClassifiesCorrectly()
    {
        const string line = "G0 X[#100+5] (rapid move) ; end";
        IReadOnlyList<GCodeSyntaxSpan> spans = GCodeSyntaxHighlighter.Tokenize(line);

        Reconstruct(line, spans).Should().Be(line);
        spans.Should().Contain(s => s.Kind == GCodeSyntaxKind.Variable && line.Substring(s.Start, s.Length) == "#100");
        spans.Should().Contain(s => s.Kind == GCodeSyntaxKind.Comment && line.Substring(s.Start, s.Length) == "(rapid move)");
        spans.Should().Contain(s => s.Kind == GCodeSyntaxKind.Comment && line.Substring(s.Start, s.Length) == "; end");
    }

    [Fact]
    public void Tokenize_BlockDelete_MarksLeadingSlashAsComment()
    {
        const string line = "/G0 X10";
        IReadOnlyList<GCodeSyntaxSpan> spans = GCodeSyntaxHighlighter.Tokenize(line);

        Reconstruct(line, spans).Should().Be(line);
        spans[0].Should().Be(new GCodeSyntaxSpan(0, 1, GCodeSyntaxKind.Comment));
        spans[1].Should().Be(new GCodeSyntaxSpan(1, 2, GCodeSyntaxKind.GCode));
    }

    [Fact]
    public void Tokenize_AllAxisLetters_MapToDistinctAxisKinds()
    {
        const string line = "A1 B2 C3 U4";
        IReadOnlyList<GCodeSyntaxSpan> spans = GCodeSyntaxHighlighter.Tokenize(line);

        Reconstruct(line, spans).Should().Be(line);
        spans.Where(s => s.Kind is GCodeSyntaxKind.AxisA or GCodeSyntaxKind.AxisB or GCodeSyntaxKind.AxisC or GCodeSyntaxKind.AxisOther)
            .Select(s => s.Kind)
            .Should().Equal(
                GCodeSyntaxKind.AxisA,
                GCodeSyntaxKind.AxisB,
                GCodeSyntaxKind.AxisC,
                GCodeSyntaxKind.AxisOther);
    }

    private static string Reconstruct(string input, IReadOnlyList<GCodeSyntaxSpan> spans) =>
        string.Concat(spans.Select(s => input.Substring(s.Start, s.Length)));
}
