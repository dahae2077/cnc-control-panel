/*
 * ProgramTimeEstimator.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.Core.Job;

/// <summary>
/// Default <see cref="IProgramTimeEstimator"/>: parse the program, emulate it with the same emulator the
/// viewer draws with, and time every move it resolves.
/// </summary>
/// <remarks>
/// <para>
/// A move costs <c>distance ÷ rate</c>: the programmed feed for a cutting move (millimetres per minute,
/// which is what <see cref="RunAction.Feed"/> carries) and <paramref name="rapidRate"/> for a rapid. Work
/// offsets and G92 are deliberately not applied — they translate the program, and how long a move takes
/// does not depend on where it happens.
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
    public const double DefaultRapidRate = 3000d;

    private readonly Func<IGCodeParser> _parserFactory;
    private readonly Func<IGCodeEmulator> _emulatorFactory;
    private readonly double _rapidRate;

    public ProgramTimeEstimator(Func<IGCodeParser> parserFactory, Func<IGCodeEmulator> emulatorFactory,
                                double rapidRate = DefaultRapidRate)
    {
        _parserFactory = parserFactory ?? throw new ArgumentNullException(nameof(parserFactory));
        _emulatorFactory = emulatorFactory ?? throw new ArgumentNullException(nameof(emulatorFactory));
        _rapidRate = rapidRate > 0d ? rapidRate : DefaultRapidRate;
    }

    /// <inheritdoc/>
    public JobTimeEstimate Estimate(IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        if (lines.Count == 0)
            return JobTimeEstimate.Empty;

        IGCodeParser parser = _parserFactory();
        var tokens = new List<GCodeToken>();
        var lineOfBlock = new Dictionary<uint, int>();

        for (int line = 0; line < lines.Count; line++)
        {
            foreach (GCodeToken token in parser.ParseBlock(lines[line]).Tokens)
            {
                tokens.Add(token);

                // The parser numbers the blocks it builds tokens for, and a block's tokens all carry
                // that number — so this maps a move back onto the line it was written on. Comment-only
                // blocks are numbered zero and never move the tool.
                if (token.LineNumber != 0)
                    lineOfBlock[token.LineNumber] = line;
            }
        }

        var seconds = new double[lines.Count];
        IGCodeEmulator emulator = _emulatorFactory();
        int lineOfLastMove = 0;

        foreach (RunAction action in emulator.Execute(tokens))
        {
            // A move the emulator produced itself (a canned cycle's rapid and feed moves) carries the
            // line number of the block that asked for it, so the lookup still lands on the right line.
            // Should it ever not, the previous line is the closest thing to the truth.
            if (lineOfBlock.TryGetValue(action.LineNumber, out int line))
                lineOfLastMove = line;

            seconds[lineOfLastMove] += MoveSeconds(action);
        }

        return new JobTimeEstimate(seconds);
    }

    /// <summary>How long one resolved move takes, in seconds.</summary>
    private double MoveSeconds(in RunAction action)
    {
        // Positions are in the units the program was written in; the factor is what puts the distance
        // in millimetres, like every other length in the app.
        double unit = action.UnitFactor > 0d ? action.UnitFactor : 1d;
        double dx = (action.End.X - action.Start.X) * unit;
        double dy = (action.End.Y - action.Start.Y) * unit;
        double dz = (action.End.Z - action.Start.Z) * unit;
        double distance = Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));

        if (distance <= 0d)
            return 0d;

        // G0 is the rapid, and the feed word does not apply to it — grbl moves it at the axis maximum
        // rate. The emulator's canned-cycle moves ask for G0 and G1 explicitly, so this holds for them
        // as well.
        double rate = action.Token.Command == Commands.G0 ? _rapidRate : action.Feed;

        // A cutting move with no feed programmed cannot run on a real controller; time it as a
        // positioning move rather than as an instant, so a broken program does not report zero.
        if (rate <= 0d)
            rate = _rapidRate;

        return distance / rate * 60d;
    }
}
