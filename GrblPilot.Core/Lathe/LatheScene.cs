/*
 * LatheScene.cs - part of ioSender Core library
 *
 * Everything the lathe console's machine view draws, in one object: the bar, what has been taken off
 * it, where the tool stands, and how far the machine's own slides go.
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// The picture of the machine doing the job: the bar in the chuck, the material left after the steps
/// taken so far, what the chosen action would leave, the dimensions it is judged by and where the tool
/// actually stands.
/// </summary>
/// <remarks>
/// <para>
/// Built by <see cref="ILatheSceneBuilder"/> from the same numbers the program is built from, so what
/// is on screen is what will run. The difference from the wizard's own <see cref="LathePreview"/> is
/// what it is a picture <em>of</em>: the preview shows one operation's passes on a fresh bar, this
/// shows the operator's bar as it actually is — with the machine around it and the tool on it.
/// </para>
/// <para>
/// The tool is where the controller last reported it, so a jog moves it and the picture agrees with
/// the DRO. It is absent (null) until the machine has said where it is.
/// </para>
/// </remarks>
public sealed record LatheScene
{
    /// <summary>What is left of the bar, and the bar it was cut from.</summary>
    public LatheMaterial Material { get; init; } = LatheMaterial.None;

    /// <summary>
    /// The outside the chosen action would leave, upper half, ascending Z — drawn dashed over the
    /// material, so the operator sees what the next press does before pressing it.
    /// </summary>
    public IReadOnlyList<LatheProfilePoint> Target { get; init; } = [];

    /// <summary>The chosen action's measurements, drawn as dimension lines with a box on each.</summary>
    public IReadOnlyList<LatheDimension> Dimensions { get; init; } = [];

    /// <summary>Where the tool stands, as the controller reported it, or null while it has not.</summary>
    public LatheTool? Tool { get; init; }

    /// <summary>How far the machine's cross slide and bed reach, from the controller's settings.</summary>
    public LatheTravel Travel { get; init; }

    /// <summary>Nothing is set up yet — the picture is an empty machine.</summary>
    public static LatheScene Empty => new();

    /// <summary>Whether there is a bar in the chuck to draw and to cut.</summary>
    public bool HasMaterial => Material.IsUsable;

    /// <summary>Whether the chosen action draws a line to aim at.</summary>
    public bool HasTarget => Target.Count >= 2;

    /// <summary>Whether the controller has said where the tool is.</summary>
    public bool HasTool => Tool is not null;

    /// <summary>Whether the machine has told us how far its slides go.</summary>
    public bool HasStroke => Travel.IsKnown;
}
