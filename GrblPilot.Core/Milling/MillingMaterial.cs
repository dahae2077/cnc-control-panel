/*
 * MillingMaterial.cs - part of ioSender Core library
 *
 * The materials the milling wizard's speed table is written for.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// The materials the wizard offers, in the words a job shop uses for them.
/// </summary>
/// <remarks>
/// The set is deliberately short: these are the five an operator can tell apart by eye and by the
/// chips, and each one has a row in <see cref="MillingLibrary"/>. A material not in this list is not
/// refused — it is left to the operator's own numbers — but the console has no recommendation to offer.
/// </remarks>
public enum MillingMaterial
{
    /// <summary>Aluminium, the usual short-run job-shop metal.</summary>
    Aluminium,

    /// <summary>Solid wood.</summary>
    Wood,

    /// <summary>MDF and similar glued boards.</summary>
    Mdf,

    /// <summary>Cast acrylic.</summary>
    Acrylic,

    /// <summary>Brass.</summary>
    Brass,
}
