/*
 * LatheMaterialPreset.cs - part of ioSender Core library
 *
 * One grade of material and the speeds a turner starts from for it.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// A material the operator can name, and the cutting speeds that are a sound starting point for it.
/// </summary>
/// <remarks>
/// <para>
/// These are starting points, not rules: the table is what an experienced turner would pencil at the
/// top of a job card for the grade, and the operator changes them for the tool, the rigidity and the
/// finish they want. Nothing here chooses for the machine — the console only fills in the settings a
/// line left alone.
/// </para>
/// <para>
/// A preset asks for constant surface speed, because that is what a surface speed <em>is</em>: the
/// ceiling stays whatever the operator has set, and the console warns when there is none
/// (<see cref="LatheWarningKind.NoSpindleCeiling"/>).
/// </para>
/// </remarks>
public sealed record LatheMaterialPreset
{
    /// <summary>The material as the console lists it — 알루미늄, 연강, …</summary>
    public required string Name { get; init; }

    /// <summary>Other ways an operator may name it — <c>AL</c>, <c>SS400</c>, <c>SUS</c>.</summary>
    public IReadOnlyList<string> Aliases { get; init; } = [];

    /// <summary>Cutting speed for constant surface speed, in metres per minute.</summary>
    public required double SurfaceSpeed { get; init; }

    /// <summary>Cutting feed, in millimetres per minute.</summary>
    public required double FeedRate { get; init; }

    /// <summary>Feed used while entering the material, in millimetres per minute.</summary>
    public required double PlungeFeedRate { get; init; }

    /// <summary>Radial depth of cut per pass, in millimetres.</summary>
    public required double StepDown { get; init; }

    /// <summary>The settings this material would start a job with, over the ones already set.</summary>
    /// <param name="settings">What the console holds now — everything not a speed is kept.</param>
    public LatheParameters ApplyTo(LatheParameters settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return settings with
        {
            SpindleMode = SpindleSpeedMode.ConstantSurface,
            SurfaceSpeed = SurfaceSpeed,
            FeedRate = FeedRate,
            PlungeFeedRate = PlungeFeedRate,
            StepDown = StepDown,
        };
    }
}
