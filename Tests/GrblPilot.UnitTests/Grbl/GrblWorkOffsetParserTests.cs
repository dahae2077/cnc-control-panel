/*
 * GrblWorkOffsetParserTests.cs - part of ioSender Core test library
 *
 * The $# response, read into the work-offset table the offsets panel and the viewer use. The
 * bracket format is Grbl's own, so the parsing lives behind the neutral LoadWorkOffsetsAsync.
 *
 * v0.01 / 2026-10-09
 */

using GrblPilot.Core.Grbl;

namespace GrblPilot.UnitTests.Grbl;

public class GrblWorkOffsetParserTests
{
    [Fact]
    public void Parse_ReadsEverySystemTheControllerReported()
    {
        var offsets = GrblWorkOffsetParser.Parse(
            "[G54:10.000,20.000,30.000,0.000]\n" +
            "[G56:-1.500,0.000,2.000,0.000]\n" +
            "[G92:1.000,1.000,1.000,0.000]");

        offsets.Should().HaveCount(3);
        offsets["G54"].X.Should().Be(10d);
        offsets["G54"].Y.Should().Be(20d);
        offsets["G54"].Z.Should().Be(30d);
        offsets["G56"].X.Should().Be(-1.5d);
        offsets["G92"].Z.Should().Be(1d);
    }

    [Fact]
    public void Parse_KeepsThePredefinedPositions()
    {
        var offsets = GrblWorkOffsetParser.Parse("[G28:1.000,2.000,3.000,0.000]\n[G30:-1.000,0.000,0.000,0.000]");

        offsets["G28"].Y.Should().Be(2d);
        offsets["G30"].X.Should().Be(-1d);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ok")]
    [InlineData("[G54]")]                    // no colon: not a value line
    [InlineData("[BROKEN:not,numbers]")]
    public void Parse_IgnoresWhatItCannotRead(string response)
    {
        Action act = () => GrblWorkOffsetParser.Parse(response);

        act.Should().NotThrow();
    }

    [Fact]
    public void Parse_WithMalformedNumbers_LeavesThemAtZero()
    {
        var offsets = GrblWorkOffsetParser.Parse("[G54:abc,20.000]");

        offsets["G54"].X.Should().Be(0d, "a field the controller mangled must not abort the read");
        offsets["G54"].Y.Should().Be(20d);
    }

    [Fact]
    public void Parse_DoesNotReadAToolTableLineAsACoordinateSystem()
    {
        // $# carries the tool table on the same response; a TLB line names a tool, not a system, and
        // a "TLB" entry in the offset table is a key nothing consumes.
        var offsets = GrblWorkOffsetParser.Parse(
            "[G54:10.000,0.000,0.000,0.000]\n[TLB:1:0.000,0.000,5.000:6.0:Drill]");

        offsets.Should().HaveCount(1);
        offsets.Should().NotContainKey("TLB");
    }
}
