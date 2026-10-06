/*
 * LatheOperation.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// The operations the lathe wizard generates a program for.
/// </summary>
/// <remarks>
/// <para>
/// The set is the handful a small lathe is actually driven with by hand — what a turner does with the
/// handwheels in the order they do it: face the end, turn the outside down to size, leave a shoulder,
/// cut a groove or part the work off, open a bore, and cut a thread. Anything that needs a real CAM —
/// a contoured profile with cutter-radius compensation, rest machining, multi-start or tapered
/// threads, a bar puller — is deliberately not here.
/// </para>
/// <para>
/// X is a diameter in every one of them (<c>G7</c>), because a turner measures a part with a caliper
/// and the wizard's numbers are the numbers on the drawing.
/// </para>
/// </remarks>
public enum LatheOperation
{
    /// <summary>Face the end flat: cross-feed at successive Z until the end is at the finished face.</summary>
    Facing,

    /// <summary>
    /// Turn the outside down to size over a length: feed along Z at successively smaller diameters.
    /// The finished size may taper — the diameter at the end of the cut differs from the one at the
    /// start — which is the same motion with an X word in the feed.
    /// </summary>
    Turning,

    /// <summary>
    /// Turn a diameter for a length and face the shoulder that is left standing: the stepped shaft a
    /// bearing or a collet sits against.
    /// </summary>
    Profiling,

    /// <summary>
    /// Plunge a groove tool into the work at a distance from the end — a relief groove or a parting
    /// cut, which is the same cut taken all the way to the centre.
    /// </summary>
    Grooving,

    /// <summary>Open a bore: feed along Z inside an existing hole at successively larger diameters.</summary>
    Boring,

    /// <summary>Cut an external thread, with the spindle synchronised to the feed.</summary>
    Threading,
}
