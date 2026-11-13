/*
 * MotionSafetyGuard.cs - part of ioSender Core library
 *
 * Default guard for a real machine: a ±5 mm box around the position the session started from.
 * It fails closed — an unknown position, a non-XYZ axis or a raw motion line is a refusal.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Text.RegularExpressions;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Protocol;

namespace GrblPilot.Core.Safety;

/// <inheritdoc cref="IMotionSafetyGuard"/>
public sealed class MotionSafetyGuard : IMotionSafetyGuard
{
    /// <summary>Per-axis travel a real-hardware test may use, in either direction, in mm.</summary>
    public const double EnvelopeMm = 5.0;

    /// <summary>
    /// Slack for floating-point noise and controller rounding. It is not a licence to travel
    /// beyond <see cref="EnvelopeMm"/>: 5.000001 mm is still five millimetres.
    /// </summary>
    private const double EpsilonMm = 1e-6;

    /// <summary>GCode words that command or redefine motion, refused while the guard is armed.</summary>
    private static readonly string[] MotionWords =
        ["G0", "G1", "G2", "G3", "G10", "G28", "G29", "G30", "G38", "G53", "G90", "G91", "$J=", "$H"];

    /// <summary>
    /// A work-zero block: <c>G10 L20 Pn</c> with nothing but zero words on X/Y/Z. It redefines where
    /// the work origin is — it does not move an axis — so a test may take the machine's current
    /// position as zero without the guard refusing the setup.
    /// </summary>
    private static readonly Regex WorkZeroBlock = new(
        @"^G10\s+L20\s+P\d+(?:\s+[XYZ]0+(?:\.0*)?)+$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public double MaxTravelMm => EnvelopeMm;

    public bool IsArmed { get; private set; }

    public Point6D? Origin { get; private set; }

    public Point6D? LastPosition { get; private set; }

    /// <summary>True once the current position has been taken as the work zero.</summary>
    public bool IsWorkZeroSet { get; private set; }

    /// <summary>The work position the run took as zero, or null before it was taken.</summary>
    public Point6D? WorkZero { get; private set; }

    /// <inheritdoc />
    public void Arm(Point6D origin)
    {
        if (!IsFinite(origin))
            throw new MotionSafetyException("The origin position is not a finite point; refusing to arm.");

        Origin = origin;
        LastPosition = origin;
        IsArmed = true;

        // A new run has to take its own zero; an earlier run's zero must not carry over.
        IsWorkZeroSet = false;
        WorkZero = null;
    }

    /// <inheritdoc />
    public void MarkWorkZero(Point6D work)
    {
        if (!IsArmed)
            throw new MotionSafetyException("The guard is not armed; a work zero means nothing without an armed envelope.");

        if (!IsFinite(work))
            throw new MotionSafetyException("The work zero is not a finite point.");

        WorkZero = work;
        IsWorkZeroSet = true;
    }

    /// <inheritdoc />
    public void Disarm()
    {
        IsArmed = false;
        Origin = null;
        LastPosition = null;
        IsWorkZeroSet = false;
        WorkZero = null;
    }

    /// <inheritdoc />
    public void RecordPosition(Point6D position)
    {
        if (!IsArmed)
            return;

        if (!IsFinite(position))
            throw new MotionSafetyException("The controller reported a non-finite position.");

        if (!InsideEnvelope(position))
            throw new MotionSafetyException(
                "The machine is outside the " + EnvelopeMm.ToString("F1", CultureInfo.InvariantCulture) +
                " mm envelope around the test origin: " + Describe(position) + ". Stop the test.");

        LastPosition = position;
    }

    /// <inheritdoc />
    public void EnsureAllowed(JogCommand command)
    {
        if (!IsArmed || Origin is not { } origin || LastPosition is not { } last)
            throw new MotionSafetyException("The motion guard is not armed; refusing to move.");

        // The one thing no test may skip: where the work zero is. Without it a program's first
        // G0 is measured from whatever offset the last job left behind, which is how a machine
        // gets driven into its own table.
        if (!IsWorkZeroSet)
            throw new MotionSafetyException(
                "The work zero has not been taken; refusing to move. " +
                "A motion test must send its G-code zero (G54 + G10 L20 P0 X0 Y0 Z0) first.");

        char axis = char.ToUpperInvariant(command.Axis);

        if (axis is not ('X' or 'Y' or 'Z'))
            throw new MotionSafetyException($"Only X/Y/Z may be moved during a real-hardware test (got '{command.Axis}').");

        if (!double.IsFinite(command.Distance))
            throw new MotionSafetyException("The jog distance is not a finite number.");

        if (Math.Abs(command.Distance) > EnvelopeMm + EpsilonMm)
            throw new MotionSafetyException(
                $"A single jog may not exceed {EnvelopeMm:F1} mm (got {command.Distance:F3} mm).");

        int index = axis - 'X';
        double projected = last[index] + command.Distance;

        if (Math.Abs(projected - origin[index]) > EnvelopeMm + EpsilonMm)
            throw new MotionSafetyException(
                $"Axis {axis} would reach {projected:F3} mm, outside ±{EnvelopeMm:F1} mm from the origin " +
                $"{origin[index]:F3} mm. Refusing to move.");
    }

    /// <inheritdoc />
    public void EnsureSentLineAllowed(string line)
    {
        if (!IsArmed || string.IsNullOrWhiteSpace(line))
            return;

        string trimmed = line.Trim().ToUpperInvariant();

        // Taking the current position as the work zero moves nothing: the block only redefines the
        // offset. It is the one G10 a test may send while armed.
        if (WorkZeroBlock.IsMatch(trimmed))
            return;

        foreach (string word in MotionWords)
        {
            if (trimmed.StartsWith(word, StringComparison.Ordinal))
                throw new MotionSafetyException(
                    "Refusing to send motion line '" + line.Trim() + "' while the motion guard is armed. " +
                    "Use the guarded jog API so the ±5 mm envelope is checked.");
        }
    }

    /// <summary>True when every axis X/Y/Z of <paramref name="position"/> is inside the envelope.</summary>
    private bool InsideEnvelope(Point6D position)
    {
        if (Origin is not { } origin)
            return false;

        return Math.Abs(position.X - origin.X) <= EnvelopeMm + EpsilonMm
            && Math.Abs(position.Y - origin.Y) <= EnvelopeMm + EpsilonMm
            && Math.Abs(position.Z - origin.Z) <= EnvelopeMm + EpsilonMm;
    }

    private static bool IsFinite(Point6D point) =>
        double.IsFinite(point.X) && double.IsFinite(point.Y) && double.IsFinite(point.Z);

    private static string Describe(Point6D point) =>
        string.Create(CultureInfo.InvariantCulture,
            $"X{point.X:F3} Y{point.Y:F3} Z{point.Z:F3}");
}
