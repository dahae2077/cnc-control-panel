/*
 * LatheChatOutcome.cs - part of ioSender UI library
 *
 * What one line of the console's talk came to: a step, a material, or nothing understood.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Lathe;

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// The result of reading a line the operator said: the step it named, the material it named, or
/// nothing at all.
/// </summary>
/// <remarks>
/// The conversation reads the line and answers it; the console is what owns the sequence and the
/// settings, so it takes the outcome and applies it. Keeping the two apart is what lets the talk be
/// tested without a sequence, and the sequence be rebuilt without a screen.
/// </remarks>
public sealed record LatheChatOutcome
{
    /// <summary>The step the operator named, or <c>null</c>.</summary>
    public LatheStep? Step { get; init; }

    /// <summary>The material the operator named, or <c>null</c>.</summary>
    public LatheMaterialPreset? Material { get; init; }

    /// <summary>What the line asked to do to the steps already stacked — usually nothing.</summary>
    public LatheChatIntent Intent { get; init; }

    /// <summary>The step a <see cref="LatheChatIntent.Remove"/> names, counted from one.</summary>
    public int StepNumber { get; init; }

    /// <summary>Whether the console understood the line.</summary>
    public bool Understood => Step is not null || Material is not null || Intent != LatheChatIntent.None;

    /// <summary>A line that named a step.</summary>
    public static LatheChatOutcome FromStep(LatheStep step) => new() { Step = step };

    /// <summary>A line that named a material.</summary>
    public static LatheChatOutcome FromMaterial(LatheMaterialPreset material) => new() { Material = material };

    /// <summary>A line that takes the last step back out.</summary>
    public static LatheChatOutcome ForUndo() => new() { Intent = LatheChatIntent.Undo };

    /// <summary>A line that takes one numbered step out.</summary>
    public static LatheChatOutcome ForRemove(int number) =>
        new() { Intent = LatheChatIntent.Remove, StepNumber = number };

    /// <summary>A line that takes every step out.</summary>
    public static LatheChatOutcome ForClear() => new() { Intent = LatheChatIntent.Clear };

    /// <summary>A line that named nothing the console can act on.</summary>
    public static LatheChatOutcome Unread() => new();
}
