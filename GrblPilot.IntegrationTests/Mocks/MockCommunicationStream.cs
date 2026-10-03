using GrblPilot.Core.Communication;

namespace GrblPilot.IntegrationTests.Mocks;

/// <summary>
/// Mock communication stream that simulates Grbl responses.
/// Write commands are captured; read responses are queued.
/// </summary>
public class MockCommunicationStream : ICommunicationStream
{
    private readonly Queue<string> _responseQueue = new();
    private readonly List<string> _sentCommands = new();

    public bool IsOpen { get; set; } = true;
    public int OutCount => _sentCommands.Count;
    public StreamType Type { get; set; } = StreamType.Serial;
    public CommandState State { get; set; }
    public string? LastError { get; set; }

    /// <summary>
    /// When true, a written line is answered with "ok" straight away, the way a controller that is
    /// ready answers. Without it every <c>SendAndWaitAsync</c> sits on its five second timeout, and
    /// a multi-line send — one "ok" per line — cannot be exercised at all.
    /// </summary>
    public bool AutoRespond { get; set; }

    public event EventHandler<string>? DataReceived;

    /// <summary>Queue a Grbl response to be delivered on next read.</summary>
    public void EnqueueResponse(string response)
    {
        _responseQueue.Enqueue(response);
    }

    /// <summary>All commands sent via WriteCommand.</summary>
    public IReadOnlyList<string> SentCommands => _sentCommands;

    /// <summary>Simulate an unsolicited Grbl status report.</summary>
    public void SimulateStatusReport(string report)
    {
        DataReceived?.Invoke(this, report);
    }

    /// <summary>Deliver a controller line (for example "ok") as if it came from Grbl.</summary>
    public void SimulateResponse(string response)
    {
        DataReceived?.Invoke(this, response);
    }

    // ── ICommunicationStream implementation ──────────────

    public void Open()
    {
        IsOpen = true;
        SimulateStatusReport("<Idle|WPos:0.000,0.000,0.000|Bf:15,128|FS:0,0>");
    }

    public void Close()
    {
        IsOpen = false;
    }

    public int ReadByte()
    {
        return _responseQueue.Count > 0 ? _responseQueue.Dequeue()[0] : -1;
    }

    public void WriteByte(byte data)
    {
        _sentCommands.Add($"0x{data:X2}");
    }

    public void WriteBytes(byte[] bytes, int length)
    {
        for (int i = 0; i < length; i++)
            _sentCommands.Add($"0x{bytes[i]:X2}");
    }

    public void WriteCommand(string command)
    {
        _sentCommands.Add(command);

        if (AutoRespond)
            SimulateResponse("ok");
    }

    public void PurgeQueue()
    {
        _responseQueue.Clear();
    }

    public void Dispose()
    {
        Close();
    }
}
