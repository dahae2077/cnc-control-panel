/*
 * ProbeCommand.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

using System.Globalization;

namespace GrblPilot.Core.Probing;

/// <summary>
/// The GCode a <see cref="ProbeRequest"/> becomes.
/// </summary>
/// <remarks>
/// <para>
/// A probe is sent <b>relative</b> (<c>G91</c>): the operator asks to travel 10 mm into the work, and
/// where that lands depends on where the machine is standing — which is the point of probing. The
/// distance mode is a modal setting on the controller, though, and a machine left in <c>G91</c> would
/// run the next program in relative coordinates, so the sender puts it back with
/// <see cref="AbsoluteDistanceMode"/> as soon as the probe line is away.
/// </para>
/// <para>
/// <c>G38.2</c> and <c>G38.4</c> both alarm when the probe never does what it was asked to; that is what
/// an unattended probe should do. The quiet variants (<c>G38.3</c>/<c>G38.5</c>) are not offered: a
/// silent failure is exactly what an operator touching off by hand must not get.
/// </para>
/// </remarks>
public static class ProbeCommand
{
    /// <summary>The distance mode a probe is sent in, and the one it is put back into.</summary>
    private const string RelativeDistanceMode = "G91";

    /// <summary>What the controller is set back to once the probe line is away.</summary>
    public const string AbsoluteDistanceMode = "G90";

    /// <summary>The probing word: touch (<c>G38.2</c>) or release (<c>G38.4</c>).</summary>
    public static string KindWord(ProbeKind kind) => kind == ProbeKind.Away ? "G38.4" : "G38.2";

    /// <summary>
    /// The line to send — for example <c>G91 G38.2 Z-10 F50</c> for a 10 mm touch-off downwards at
    /// 50 mm/min.
    /// </summary>
    public static string Build(ProbeRequest request) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{RelativeDistanceMode} {KindWord(request.Kind)} " +
            $"{request.Direction.AxisWord(request.Distance)} F{request.FeedRate:0.###}");
}
