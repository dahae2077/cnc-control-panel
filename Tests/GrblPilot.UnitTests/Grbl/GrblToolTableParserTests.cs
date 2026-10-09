/*
 * GrblToolTableParserTests.cs - part of ioSender Core test library
 *
 * The tool table a controller reports on the same $# response as its work offsets. The app could
 * only ever write to that table; reading it back is what this parses.
 *
 * v0.01 / 2026-10-09
 */

using GrblPilot.Core.Grbl;

namespace GrblPilot.UnitTests.Grbl;

public class GrblToolTableParserTests
{
    [Fact]
    public void Parse_ReadsEveryToolTheControllerReported()
    {
        // agent/specs/grblhal-protocol.md §6.6 — [TLB:ToolNumber:OffsetX,OffsetY,OffsetZ:Diameter:Description]
        var tools = GrblToolTableParser.Parse(
            "[G54:10.000,20.000,30.000,0.000]\n" +
            "[TLB:1:0.000,0.000,5.000:6.0:Drill 6mm]\n" +
            "[TLB:2:0.000,0.000,12.500:3.175:End mill 1/8\"]\n" +
            "ok");

        tools.Should().HaveCount(2);
        tools[0].ToolNumber.Should().Be(1);
        tools[0].Offset.Z.Should().Be(5d);
        tools[0].Diameter.Should().Be(6d);
        tools[0].Description.Should().Be("Drill 6mm");
        tools[1].ToolNumber.Should().Be(2);
        tools[1].Offset.Z.Should().Be(12.5d);
        tools[1].Diameter.Should().Be(3.175d);
        tools[1].Description.Should().Be("End mill 1/8\"");
    }

    [Fact]
    public void Parse_ReadsEveryOffsetAxisOfATool()
    {
        var tools = GrblToolTableParser.Parse("[TLB:3:-1.250,0.500,-12.500:0.0:]");

        tools.Should().HaveCount(1);
        tools[0].Offset.X.Should().Be(-1.25d);
        tools[0].Offset.Y.Should().Be(0.5d);
        tools[0].Offset.Z.Should().Be(-12.5d);
        tools[0].Description.Should().BeEmpty("a table entry need not be described");
    }

    [Fact]
    public void Parse_KeepsAColonInTheDescription()
    {
        // The description is free text: splitting the whole line on ':' would cut it in half.
        var tools = GrblToolTableParser.Parse("[TLB:5:0.000,0.000,-1.000:2.0:End mill 1/8\": HSS]");

        tools[0].Description.Should().Be("End mill 1/8\": HSS");
    }

    [Fact]
    public void Parse_WithoutAnyToolTable_IsEmpty()
    {
        GrblToolTableParser.Parse("[G54:0.000,0.000,0.000,0.000]\n[G92:1.000,0.000,0.000,0.000]\nok")
            .Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ok")]
    [InlineData("[TLB:]")]
    [InlineData("[TLB:notanumber:0.000,0.000,5.000:6.0:Drill]")]
    [InlineData("[BROKEN:1:0.000,0.000,5.000:6.0:Drill]")]
    public void Parse_IgnoresWhatItCannotRead(string response)
    {
        Action act = () => GrblToolTableParser.Parse(response);

        act.Should().NotThrow();
        GrblToolTableParser.Parse(response).Should().BeEmpty();
    }

    [Fact]
    public void Parse_WithMalformedNumbers_LeavesThemAtZero()
    {
        var tools = GrblToolTableParser.Parse("[TLB:4:abc,0.000,5.000:6.0:Drill]");

        tools.Should().HaveCount(1, "a tool the controller lists is listed however mangled its numbers");
        tools[0].Offset.X.Should().Be(0d);
        tools[0].Offset.Z.Should().Be(5d);
    }
}
