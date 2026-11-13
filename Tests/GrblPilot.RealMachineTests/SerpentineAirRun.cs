/*
 * SerpentineAirRun.cs - part of GrblPilot real-hardware tests
 *
 * The long program a real air run needs. The face-and-turn sequence fits in a single planner fill
 * (18 lines), so the stream never waits on the controller; this one sweeps X 792 times and steps Z
 * across eleven passes, which keeps the sender one acknowledgement behind the planner for about half
 * a minute. That is what makes a pause land while a line is still unacknowledged.
 *
 * The motion stays inside the box the project has cleared for air runs (LatheAirRunEnvelope.
 * Standard) and in the lathe frame the console writes (G21 G90 G18 G7), so the same pre-flight
 * (LatheAirRun.Refusals) reads it. X is the diameter word in G7: the machine travels half of every X
 * word the program writes, which is why the measured run is shorter than the word sum suggests.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Globalization;
using GrblPilot.Core.Lathe;

namespace GrblPilot.RealMachineTests;

/// <summary>
/// A serpentine inside the cleared box: sweep X one way, step Z, sweep back. One axis moves per
/// block, so every block is a straight line the planner can blend.
/// </summary>
internal static class SerpentineAirRun
{
    /// <summary>
    /// Feed of the sweeps, in mm/min. Slow enough that the run lasts about a minute and a person can
    /// watch it; this is air, not a cut, so there is nothing to gain from going faster.
    /// </summary>
    public const double FeedRate = 400;

    public const double MinX = 2;
    public const double MaxX = 38;
    public const double StepX = 0.5;

    /// <summary>
    /// The Z span. It stays inside what the first air run already moved (Z 0 to -9), because on this
    /// machine Z is the vertical axis: a long downward sweep is not a lathe pass, it is the spindle
    /// going down.
    /// </summary>
    public const double MinZ = -8;
    public const double MaxZ = 2;
    public const double StepZ = 1;

    /// <summary>Blocks in one sweep along X.</summary>
    public static int SweepBlocks => (int)Math.Round((MaxX - MinX) / StepX);

    /// <summary>Number of sweeps: one per Z step, plus the first.</summary>
    public static int Passes => (int)Math.Round((MaxZ - MinZ) / StepZ) + 1;

    /// <summary>How far the program's X words travel, in millimetres — the diameter figures it writes.</summary>
    public static double ProgramLengthMm => Passes * (MaxX - MinX);

    /// <summary>
    /// How far the machine actually travels along X. In G7 an X word is a diameter, so the axis
    /// moves half of it — the number the feed rate and the clock are measured against.
    /// </summary>
    public static double MachineTravelMm => ProgramLengthMm / 2;

    /// <summary>How long the sweeps take at <see cref="FeedRate"/>, in seconds.</summary>
    public static double PlannedSeconds => MachineTravelMm / FeedRate * 60;

    /// <summary>The program, in the lathe frame, packed as the console's programs are.</summary>
    public static LatheProgram Build()
    {
        var lines = new List<string>
        {
            "G21",
            "G90",
            "G18",
            "G7",
            Block($"G0 X{MinX:0.###} Z{MinZ:0.###}"),
        };

        for (int pass = 0; pass < Passes; pass++)
        {
            if (pass > 0)
                lines.Add(Block($"G0 Z{MinZ + pass * StepZ:0.###}"));

            bool forward = pass % 2 == 0;

            for (int block = 1; block <= SweepBlocks; block++)
            {
                double x = forward
                    ? MinX + block * StepX
                    : MaxX - block * StepX;

                // The feed is modal: one F word carries the rest of the program.
                string feed = pass == 0 && block == 1 ? FormattableString.Invariant($" F{FeedRate:0}") : string.Empty;

                lines.Add(Block($"G1 X{x:0.###}{feed}"));
            }
        }

        return LatheProgram.Valid(lines, Passes, MaxX);
    }

    private static string Block(FormattableString block) => FormattableString.Invariant(block);
}
