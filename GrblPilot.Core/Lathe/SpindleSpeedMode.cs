/*
 * SpindleSpeedMode.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// How the lathe wizard asks for spindle speed.
/// </summary>
/// <remarks>
/// The two are the two states of a lathe spindle control: one fixed speed for the whole cut, or a
/// speed that follows the surface so the cutting speed stays the same as the diameter changes.
/// Constant surface speed needs the spindle to report its speed (an index or encoder) and only some
/// grblHAL builds have it, which is why the fixed speed is what the wizard starts on.
/// </remarks>
public enum SpindleSpeedMode
{
    /// <summary>One speed (rpm) for the whole program — <c>G97</c>, and the only choice for threading.</summary>
    FixedSpeed,

    /// <summary>
    /// The speed follows the surface speed (metres per minute) as the work's diameter changes —
    /// <c>G96</c>, with a ceiling in rpm so a small diameter cannot spin the chuck past its limit.
    /// </summary>
    ConstantSurface,
}
