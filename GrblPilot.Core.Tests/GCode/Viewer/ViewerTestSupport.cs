using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Machine;

namespace GrblPilot.Core.Tests.GCode.Viewer;

/// <summary>
/// Shared plumbing for the viewer tests: parse blocks the way the app does, then run them
/// through the geometry builder.
/// </summary>
internal static class ViewerTestSupport
{
    /// <summary>Parse GCode blocks with a fresh parser, in order (modal state carries over).</summary>
    public static List<GCodeToken> Parse(params string[] blocks)
    {
        var parser = new GCodeParser(new NGCExpr(Substitute.For<IMachine>()));
        var tokens = new List<GCodeToken>();

        foreach (string block in blocks)
            tokens.AddRange(parser.ParseBlock(block).Tokens);

        return tokens;
    }

    /// <summary>Build geometry from blocks using default viewer options.</summary>
    public static ToolpathGeometry Build(params string[] blocks) =>
        Build(new GCodeViewerConfig(), blocks);

    /// <summary>Build geometry from blocks using the given viewer options.</summary>
    public static ToolpathGeometry Build(GCodeViewerConfig config, params string[] blocks) =>
        CreateBuilder().Build(Parse(blocks), config);

    /// <summary>A builder wired to a fresh emulator per build, like the DI registration.</summary>
    /// <param name="workOffsets">Work coordinate system offsets; zeroes by default.</param>
    /// <param name="machine">Machine state the G92 offset comes from; a fresh one by default.</param>
    /// <param name="toolLengths">The operator's tool table; empty by default.</param>
    public static IGCodeGeometryBuilder CreateBuilder(IWorkOffsetSource? workOffsets = null,
                                                     IMachineState? machine = null,
                                                     IToolLengthSource? toolLengths = null) =>
        new GCodeGeometryBuilder(() => new GCodeEmulator(), workOffsets ?? new WorkOffsetSource(),
                                 machine ?? new MachineState(), toolLengths ?? new NullToolLengthSource());
}
