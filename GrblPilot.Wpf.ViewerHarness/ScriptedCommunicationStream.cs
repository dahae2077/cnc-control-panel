/*
 * ScriptedCommunicationStream.cs - part of the GrblPilot viewer harness
 *
 * The link the harness talks to itself over: nothing is sent, and the harness raises the status
 * reports a controller would. The real GrblProtocol parses them, so the real GCodeViewerViewModel
 * follows a machine position exactly as it does over a socket — which is what the harness has to
 * show now that the viewer's progress and marker follow the machine's coordinates rather than the
 * lines a sender got acknowledged.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Globalization;
using GrblPilot.Core.Communication;
using GrblPilot.Core.GCode.Tokens;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Wpf.ViewerHarness;

/// <summary>
/// A controller that exists only as a status report. <see cref="Report"/> raises one the way a
/// controller answering <c>?</c> does.
/// </summary>
public sealed class ScriptedCommunicationStream : ICommunicationStream
{
    /// <summary>True so the protocol treats the link as usable.</summary>
    public bool IsOpen => true;

    public int OutCount => 0;

    public StreamType Type => StreamType.Telnet;

    public CommandState State { get; set; }

    /// <inheritdoc />
    public event EventHandler<string>? DataReceived;

    /// <summary>
    /// Report the machine standing at <paramref name="position"/>, in the state a controller runs
    /// in. The line is the shape grblHAL sends for <c>?</c>.
    /// </summary>
    public void Report(Point3D position, string state = "Run")
    {
        string report = string.Format(CultureInfo.InvariantCulture,
            "<{0}|MPos:{1:F3},{2:F3},{3:F3}|Bf:15,128|FS:0.0,0|WCO:0.000,0.000,0.000|Ov:100,100,100|A:>",
            state, position.X, position.Y, position.Z);

        DataReceived?.Invoke(this, report);
    }

    public int ReadByte() => -1;

    /// <summary>A real-time byte the harness has no use for: the scripted machine does not move.</summary>
    public void WriteByte(byte data) { }

    public void WriteBytes(byte[] bytes, int length) { }

    public void WriteCommand(string command) { }

    public void PurgeQueue() { }

    public void Dispose() { }
}
