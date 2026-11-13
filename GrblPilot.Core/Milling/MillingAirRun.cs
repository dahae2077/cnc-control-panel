/*
 * MillingAirRun.cs - part of ioSender Core library
 *
 * The program that traces a job above the stock, so the tool's road is seen before it is cut.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Globalization;

namespace GrblPilot.Core.Milling;

/// <summary>
/// Builds the air-run program for a job: the same paths, lifted clear of the stock, with the spindle
/// left alone.
/// </summary>
/// <remarks>
/// <para>
/// The air run is the operator's one look at where the tool is going without the work being touched, so
/// it has to be the job's own program and not an approximation of it: the paths, the order and the
/// tool-change stops are the generated program's, and only the height changes. Lifting every Z word by
/// the job's depth plus the air-run height puts the deepest pass <see cref="DefaultHeight"/> above the
/// stock's top, which keeps the shape of the cut readable ("it goes down this far") while nothing can
/// reach the work.
/// </para>
/// <para>
/// The spindle is forced to manual for the traced program: an air run with the cutter turning is a cut
/// waiting to happen, and the operator starts the spindle by hand anyway
/// (<see cref="MillingSpindleControl.Manual"/> is the shipped policy). A program that carries no
/// <c>M3</c>/<c>M5</c> cannot turn it on or off behind the operator's back.
/// </para>
/// </remarks>
public static class MillingAirRun
{
    /// <summary>Height the traced path runs above the stock's top, in millimetres.</summary>
    public const double DefaultHeight = 10;

    /// <summary>Digits kept when a lifted value is written out.</summary>
    private const string NumberFormat = "0.###";

    /// <summary>
    /// Builds the job's air-run program: every operation in cutting order, every Z lifted so the deepest
    /// cut runs <paramref name="height"/> above the stock's top, and no spindle command.
    /// </summary>
    /// <param name="job">The job whose paths are traced.</param>
    /// <param name="generator">The CAM the job's own program comes from.</param>
    /// <param name="height">Clearance above the stock's top, in millimetres.</param>
    /// <returns>The lifted program, or the generator's refusal when the job cannot be cut at all.</returns>
    public static MillingProgram Program(MillingJob job, IMillingProgramGenerator generator,
                                         double height = DefaultHeight)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(generator);

        if (height < 0)
            throw new ArgumentOutOfRangeException(nameof(height), height, "The air run cannot be below the stock.");

        MillingProgram program = generator.Generate(job with { SpindleControl = MillingSpindleControl.Manual });

        return program.IsValid ? Lift(program, height) : program;
    }

    /// <summary>
    /// Lifts a program's Z words by its own depth plus <paramref name="height"/>, so its deepest pass runs
    /// that far above Z0 (the stock's top).
    /// </summary>
    /// <param name="program">The program to trace.</param>
    /// <param name="height">Clearance above the stock's top, in millimetres.</param>
    public static MillingProgram Lift(MillingProgram program, double height)
    {
        ArgumentNullException.ThrowIfNull(program);

        if (!program.IsValid)
            return program;

        // The deepest move is at -Depth; lifting by Depth + height puts it at +height, and every shallower
        // move above that by the difference the program itself had.
        double shift = program.Depth + height;

        var lifted = new List<string>(program.Lines.Count);

        foreach (string line in program.Lines)
            lifted.Add(Lift(line, shift));

        return MillingProgram.Valid(lifted, program.Passes, program.Depth,
            program.Operations, program.ToolChanges);
    }

    /// <summary>
    /// One line with its Z word lifted. A comment keeps its text; every other word is left alone, so an
    /// arc's <c>I</c>/<c>J</c> and the feeds are the program's own.
    /// </summary>
    private static string Lift(string line, double shift)
    {
        if (line.Length == 0 || line[0] is '(' or ';')
            return line;

        string[] words = line.Split(' ');

        for (int i = 0; i < words.Length; i++)
        {
            if (words[i].Length > 1
                && (words[i][0] is 'Z' or 'z')
                && double.TryParse(words[i][1..], NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
            {
                words[i] = "Z" + Value(z + shift);
            }
        }

        return string.Join(' ', words);
    }

    /// <summary>A lifted value as the program writes numbers: invariant, and never "-0".</summary>
    private static string Value(double value) =>
        (value == 0 ? 0 : value).ToString(NumberFormat, CultureInfo.InvariantCulture);
}
