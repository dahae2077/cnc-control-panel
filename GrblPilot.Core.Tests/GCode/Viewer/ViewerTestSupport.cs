using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Program;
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

    /// <summary>A compiler wired like the DI registration: a fresh parser for every compile.</summary>
    /// <param name="limits">Where the expansion stops; the generous defaults by default.</param>
    public static IGCodeProgramCompiler CreateCompiler(GCodeFlowLimits? limits = null) =>
        new GCodeProgramCompiler(() => new GCodeParser(new NGCExpr(Substitute.For<IMachine>())), limits);

    /// <summary>Compile a program the way the app does: flow expanded, in execution order.</summary>
    public static GCodeProgram Compile(params string[] lines) => CreateCompiler().Compile(lines);

    /// <summary>The moves a compiled program will make, in the order the machine will make them.</summary>
    public static List<RunAction> Moves(params string[] lines) =>
        new GCodeEmulator().Execute(Compile(lines).Tokens).ToList();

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
