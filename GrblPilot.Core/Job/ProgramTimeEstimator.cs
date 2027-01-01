/*
 * ProgramTimeEstimator.cs - part of ioSender Core library
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Program;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.Core.Job;

/// <summary>
/// Default <see cref="IProgramTimeEstimator"/>: parse the program, emulate it with the same emulator the
/// viewer draws with, and time every move it resolves.
/// </summary>
/// <remarks>
/// <para>
/// How long a move takes is <see cref="MoveTiming"/>'s to say — the same answer the viewer's simulation
/// clock is built on. Work offsets and G92 are deliberately not applied — they translate the program, and
/// how long a move takes does not depend on where it happens.
/// </para>
/// <para>
/// Deliberately not modelled: acceleration and cornering, dwells (G4), spindle spin-up, and a manual tool
/// change the machine waits on. Those are costs the run itself measures — see <see cref="JobEta"/>, which
/// scales this estimate by what the machine actually does.
/// </para>
/// <para>
/// The parser and the emulator are taken from the factories for every estimate: both carry the modal
/// state of the program they last read, and estimating runs on a background thread while the rest of the
/// app keeps using its own instances.
/// </para>
/// </remarks>
public sealed class ProgramTimeEstimator : IProgramTimeEstimator
{
    /// <summary>
    /// Rapid rate assumed when the program does not say one, in millimetres per minute.
    /// </summary>
    /// <remarks>
    /// Grbl's own rapid rate is the axis maximum rate (<c>$110</c>–<c>$112</c>), which is not what this
    /// layer knows. It does not have to be right: the live prediction measures what the machine really
    /// does and corrects for it (see <see cref="JobEta"/>), and only the estimate shown before the run
    /// depends on this number.
    /// </remarks>
    public const double DefaultRapidRate = MoveTiming.DefaultRapidRate;

    private readonly IGCodeProgramCompiler _compiler;
    private readonly Func<IGCodeEmulator> _emulatorFactory;
    private readonly double _rapidRate;

    public ProgramTimeEstimator(IGCodeProgramCompiler compiler, Func<IGCodeEmulator> emulatorFactory,
                                double rapidRate = DefaultRapidRate)
    {
        _compiler = compiler ?? throw new ArgumentNullException(nameof(compiler));
        _emulatorFactory = emulatorFactory ?? throw new ArgumentNullException(nameof(emulatorFactory));
        _rapidRate = rapidRate > 0d ? rapidRate : DefaultRapidRate;
    }

    /// <inheritdoc/>
    public JobTimeEstimate Estimate(IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        if (lines.Count == 0)
            return JobTimeEstimate.Empty;

        // Compiled, not read line by line: a subroutine's moves happen where it is called and a loop's
        // as often as it runs, which is what the machine will spend its time on.
        GCodeProgram program = _compiler.Compile(lines);

        var feedSeconds = new double[lines.Count];
        var rapidSeconds = new double[lines.Count];
        IGCodeEmulator emulator = _emulatorFactory();
        int lineOfLastMove = 0;

        foreach (RunAction action in emulator.Execute(program.Tokens))
        {
            // A move the emulator produced itself (a canned cycle's rapid and feed moves) carries the
            // line number of the block that asked for it, so the lookup still lands on the right line.
            // Should it ever not, the previous line is the closest thing to the truth.
            if (program.TryGetSourceLine(action.LineNumber, out int line))
                lineOfLastMove = line;

            double duration = MoveTiming.Seconds(action, _rapidRate);
            if (action.Token.Command == Commands.G0)
                rapidSeconds[lineOfLastMove] += duration;
            else
                feedSeconds[lineOfLastMove] += duration;
        }

        return new JobTimeEstimate(feedSeconds, rapidSeconds);
    }
}
