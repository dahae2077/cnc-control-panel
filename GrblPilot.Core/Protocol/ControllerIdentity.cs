/*
 * ControllerIdentity.cs - part of ioSender Core library
 *
 * The portable facts a controller tells about itself. A protocol parses its own handshake into
 * this; nothing in it names a firmware.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Protocol;

/// <summary>
/// What a controller says it is: firmware name and version, the axes it drives, and the buffer
/// sizes the sender has to respect. A protocol-specific implementation may carry more (Grbl's
/// <c>GrblFirmwareInfo</c> does), but this is what the rest of the app reads.
/// </summary>
public class ControllerIdentity
{
    /// <summary>Firmware name ("Grbl", "grblHAL", or whatever the controller calls itself).</summary>
    public string Firmware { get; set; } = string.Empty;

    /// <summary>Version string, as the controller reported it.</summary>
    public string Version { get; set; } = string.Empty;

    /// <summary>Build number parsed out of <see cref="Version"/>, when it carries one.</summary>
    public int Build { get; set; }

    /// <summary>The controller's own identity text, when the handshake carries one.</summary>
    public string Identity { get; set; } = string.Empty;

    /// <summary>True once a handshake actually answered and filled this in.</summary>
    public bool IsLoaded { get; set; }

    /// <summary>Buffer sizes the sender has to respect (blocks and bytes).</summary>
    public int PlanBufferSize { get; set; } = 16;

    /// <summary>Receive buffer size, in bytes.</summary>
    public int SerialBufferSize { get; set; } = 128;

    /// <summary>True when the controller supports <c>N&lt;line&gt;</c> / <c>Ln:</c> line-number reporting.</summary>
    public bool SupportsLineNumbers { get; set; }

    /// <summary>Variable spindle speed supported.</summary>
    public bool HasVariableSpindle { get; set; }

    /// <summary>Spindle can be driven in reverse.</summary>
    public bool HasReversableSpindle { get; set; } = true;

    /// <summary>Letters of the axes the controller drives, in order ("XYZABCUVW").</summary>
    public string AxisLetters { get; set; } = "XYZABCUVW";

    /// <summary>
    /// How many axes the controller drives. Zero means "not answered yet". A protocol whose axis
    /// set needs more bookkeeping (Grbl builds its position format from it) overrides this.
    /// </summary>
    public virtual int NumAxes { get; set; }

    /// <summary>Every other line the handshake answered with, kept verbatim.</summary>
    public List<string> SystemInfo { get; } = new();
}
