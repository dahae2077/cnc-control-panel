/*
 * TransportAndMdiFuzzTests.cs - part of GrblPilot IntegrationTests
 *
 * Deterministic fuzzing of MDI input helpers, Grbl state/response parsers, and the live
 * TelnetCommunicationStream -> GrblProtocol -> MDIViewModel pipeline over a loopback TCP server.
 */

using System.Net;
using System.Net.Sockets;
using System.Text;
using GrblPilot.Core.GCode.Editing;
using GrblPilot.Core.Grbl;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Features.Mdi;

namespace GrblPilot.IntegrationTests.Scenarios;

public class TransportAndMdiFuzzTests
{
    private const int Seed = 20270101;

    private static readonly string[] Tokens =
    [
        "G0", "G1", "G2", "G3", "G10", "G28", "G38.2", "G53", "G90", "G91", "G999",
        "M3", "M5", "M30", "X", "Y", "Z", "A", "B", "C", "F", "S", "T", "P", "R",
        "10", "-5.25", "+10", "10+10", "1..2", ".5", "0", "999999999999",
        "+", "-", "*", "/", "=", ",", ";", "(", ")", "[", "]", "#", "$", "$H", "$X", "$J=", "$$",
        " ", "\t", "\r", "\n", "\r\n", "한글", "선반", "!", "~", "?", "\x18", "\x00", "\x7F"
    ];

    private static readonly string[] FuzzResponses =
    [
        "ok",
        "error:1",
        "error:2",
        "error:20",
        "error:24",
        "error:33",
        "error:999",
        "error:abc",
        "error:",
        "ALARM:1",
        "ALARM:2",
        "ALARM:99",
    ];

    private static readonly string[] AdvisoryLines =
    [
        "[MSG:Check syntax]",
        "[MSG:Probe connected]",
        "[GC:G0 G54 G17 G21 G90 G94 M5 M9 T0 F0 S0]",
        "[PRB:0.000,0.000,0.000:0]",
        "<Idle|MPos:0.000,0.000,0.000|FS:0,0>",
        "<Alarm|MPos:1.234,-5.678,0.000|FS:0,0>",
    ];

    [Fact]
    public void GCodeFormatter_Fuzz_NeverThrows_KeepsValidCaretAndNonWhitespace()
    {
        var rng = new Random(Seed);

        for (int i = 0; i < 5000; i++)
        {
            string input = BuildRandomInput(rng, maxTokens: 12);
            int caret = rng.Next(-5, input.Length + 5);

            GCodeFormatResult result = GCodeFormatter.FormatWithCaret(input, caret, preserveWhitespace: true);

            result.CaretIndex.Should().BeInRange(0, result.Text.Length,
                $"iteration {i}, input={Escape(input)}");

            StripSpaces(result.Text).ToUpperInvariant().Should().Be(StripSpaces(input).ToUpperInvariant(),
                $"formatter must never drop or mutate non-space characters (iter {i}, input={Escape(input)})");
        }
    }

    [Fact]
    public void GCodeSyntaxHighlighter_Fuzz_IsAlwaysLossless()
    {
        var rng = new Random(Seed + 1);

        for (int i = 0; i < 5000; i++)
        {
            string input = BuildRandomInput(rng, maxTokens: 14);
            IReadOnlyList<GCodeSyntaxSpan> spans = GCodeSyntaxHighlighter.Tokenize(input);

            var rebuilt = new StringBuilder(input.Length);
            int expectedStart = 0;

            foreach (GCodeSyntaxSpan span in spans)
            {
                span.Start.Should().Be(expectedStart, $"spans must be contiguous (iter {i}, input={Escape(input)})");
                span.Length.Should().BeGreaterThan(0, $"spans must not be empty (iter {i}, input={Escape(input)})");
                rebuilt.Append(input, span.Start, span.Length);
                expectedStart += span.Length;
            }

            rebuilt.ToString().Should().Be(input, $"highlighter must reproduce input verbatim (iter {i}, input={Escape(input)})");
        }
    }

    [Fact]
    public void GrblStateParser_Fuzz_NeverThrows()
    {
        var rng = new Random(Seed + 2);
        string[] seeds =
        [
            "<Idle|", "<Run|MPos:a,b,c|WPos:1,2|FS:x|Pn:XYZ|Ov:10,20>", "<>", "<<>>",
            "error:", "error:99999999999999999999", "error:-1", "error:notanumber",
            "ALARM:", "ALARM:1:2", "ALARM:99999999999999999999", "ALARM:-99",
            "[GC:", "[GC:G0", "[PRB:", "[MSG:", "", "   ", "\r\n", "한글"
        ];

        for (int i = 0; i < 5000; i++)
        {
            string input = i < seeds.Length ? seeds[i] : BuildRandomInput(rng, maxTokens: 10);

            _ = GrblStateParser.ParseStatus(input);
            _ = GrblStateParser.ParseErrorCode(input);
            _ = GrblStateParser.ParseAlarmCode(input);
            _ = GrblStateParser.ParseGCStatus(input);
        }
    }

    [Fact]
    public async Task Telnet_GrblProtocol_MDI_Fuzz_HandlesErrorsAdvisoryLinesAndChunking()
    {
        var rng = new Random(Seed + 3);
        var queue = new Queue<(string[] Advisory, string Terminal, bool Fragmented)>();
        var queueLock = new object();

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using var serverCts = new CancellationTokenSource();
        Task serverTask = Task.Run(async () =>
        {
            using TcpClient client = await listener.AcceptTcpClientAsync(serverCts.Token);
            using NetworkStream ns = client.GetStream();
            var buf = new byte[1024];
            var pending = new StringBuilder();

            while (!serverCts.IsCancellationRequested)
            {
                int read;
                try { read = await ns.ReadAsync(buf, serverCts.Token); }
                catch { break; }
                if (read == 0) break;

                pending.Append(Encoding.ASCII.GetString(buf, 0, read));
                while (true)
                {
                    string current = pending.ToString();
                    int nl = current.IndexOfAny(['\r', '\n']);
                    if (nl < 0) break;
                    int skip = (nl + 1 < current.Length && current[nl] == '\r' && current[nl + 1] == '\n') ? 2 : 1;
                    pending.Remove(0, nl + skip);

                    (string[] advisory, string terminal, bool fragmented) plan;
                    lock (queueLock)
                    {
                        if (queue.Count == 0)
                            plan = ([], "ok", false);
                        else
                            plan = queue.Dequeue();
                    }

                    foreach (string line in plan.advisory)
                        await WriteLineAsync(ns, line, plan.fragmented, serverCts.Token);

                    await WriteLineAsync(ns, plan.terminal, plan.fragmented, serverCts.Token);
                }
            }
        });

        using var stream = new TelnetCommunicationStream("127.0.0.1", port);
        await stream.ConnectAsync();
        stream.IsOpen.Should().BeTrue();

        using var protocol = new GrblProtocol(stream);
        var mdi = new MDIViewModel(protocol);

        int errorRounds = 0;
        int okRounds = 0;

        for (int i = 0; i < 150; i++)
        {
            string cmd = i == 0
                ? "G0 X10+10"
                : BuildSafeSingleLine(rng);

            int advCount = rng.Next(0, 4);
            var advisory = Enumerable.Range(0, advCount)
                .Select(_ => AdvisoryLines[rng.Next(AdvisoryLines.Length)])
                .ToArray();

            string terminal = i == 0
                ? "error:2"
                : FuzzResponses[rng.Next(FuzzResponses.Length)];

            bool fragmented = rng.Next(0, 3) == 0;

            lock (queueLock)
                queue.Enqueue((advisory, terminal, fragmented));

            mdi.MdiText = cmd;
            await mdi.SendMDICommand.ExecuteAsync(null);

            mdi.IsSending.Should().BeFalse($"IsSending must always reset (iter {i}, cmd={Escape(cmd)}, terminal={terminal})");

            if (terminal == "ok")
            {
                okRounds++;
                mdi.HasError.Should().BeFalse($"ok must not flag error (iter {i}, cmd={Escape(cmd)})");
                mdi.MdiText.Should().BeEmpty($"ok clears MDI input (iter {i})");
            }
            else
            {
                errorRounds++;
                mdi.HasError.Should().BeTrue($"rejection must flag error (iter {i}, cmd={Escape(cmd)}, terminal={terminal})");
                mdi.LastErrorMessage.Should().Contain(terminal);
                mdi.MdiText.Should().Be(cmd.Trim(), $"rejection must preserve input (iter {i})");
            }
        }

        // Verify synchronization is completely intact after 150 fuzz rounds.
        lock (queueLock)
            queue.Enqueue((["[MSG:post-fuzz]"], "ok", false));

        mdi.MdiText = "G0 X0";
        await mdi.SendMDICommand.ExecuteAsync(null);
        mdi.HasError.Should().BeFalse("protocol must remain synchronized after fuzzing");
        mdi.IsSending.Should().BeFalse();

        errorRounds.Should().BeGreaterThan(0);
        okRounds.Should().BeGreaterThan(0);

        serverCts.Cancel();
        stream.Close();
        await Task.WhenAny(serverTask, Task.Delay(500));
    }

    [Fact]
    public async Task Telnet_GrblProtocol_Concurrency_Fuzz_NeverDeadlocks()
    {
        var rng = new Random(Seed + 4);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using var serverCts = new CancellationTokenSource();
        Task serverTask = Task.Run(async () =>
        {
            using TcpClient client = await listener.AcceptTcpClientAsync(serverCts.Token);
            using NetworkStream ns = client.GetStream();
            var buf = new byte[1024];
            var pending = new StringBuilder();
            var serverRng = new Random(Seed + 5);

            while (!serverCts.IsCancellationRequested)
            {
                int read;
                try { read = await ns.ReadAsync(buf, serverCts.Token); }
                catch { break; }
                if (read == 0) break;

                pending.Append(Encoding.ASCII.GetString(buf, 0, read));
                while (true)
                {
                    string current = pending.ToString();
                    int nl = current.IndexOfAny(['\r', '\n']);
                    if (nl < 0) break;
                    int skip = (nl + 1 < current.Length && current[nl] == '\r' && current[nl + 1] == '\n') ? 2 : 1;
                    pending.Remove(0, nl + skip);

                    if (serverRng.Next(0, 2) == 0)
                        await WriteLineAsync(ns, AdvisoryLines[serverRng.Next(AdvisoryLines.Length)], false, serverCts.Token);

                    string reply = serverRng.Next(0, 3) == 0 ? "error:2" : "ok";
                    await WriteLineAsync(ns, reply, false, serverCts.Token);
                }
            }
        });

        using var stream = new TelnetCommunicationStream("127.0.0.1", port);
        await stream.ConnectAsync();
        using var protocol = new GrblProtocol(stream);

        using var testCts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        Task[] workers = Enumerable.Range(0, 6).Select(workerId => Task.Run(async () =>
        {
            for (int i = 0; i < 20; i++)
            {
                if (i % 5 == 0)
                    await protocol.StatusReportAsync(testCts.Token);
                else if (i % 4 == 0)
                    await protocol.SendAndCollectAsync("$I+", includeBracketed: true, testCts.Token);
                else
                    _ = await protocol.SendAndWaitAsync($"G0 X{workerId}+{i}", testCts.Token);
            }
        }, testCts.Token)).ToArray();

        await Task.WhenAll(workers);

        // Final check: link still responds cleanly.
        string final = await protocol.SendAndWaitAsync("G0 X0", testCts.Token);
        final.Should().BeOneOf("ok", "error:2");

        serverCts.Cancel();
        stream.Close();
        await Task.WhenAny(serverTask, Task.Delay(500));
    }

    private static async Task WriteLineAsync(NetworkStream ns, string line, bool fragmented, CancellationToken ct)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(line + "\r\n");
        if (!fragmented)
        {
            await ns.WriteAsync(bytes, ct);
            return;
        }

        // Split into small chunks including separating \r and \n.
        for (int i = 0; i < bytes.Length; i += 2)
        {
            int count = Math.Min(2, bytes.Length - i);
            await ns.WriteAsync(bytes.AsMemory(i, count), ct);
            await Task.Yield();
        }
    }

    private static string BuildRandomInput(Random rng, int maxTokens)
    {
        int count = rng.Next(0, maxTokens + 1);
        var sb = new StringBuilder();
        for (int i = 0; i < count; i++)
            sb.Append(Tokens[rng.Next(Tokens.Length)]);
        return sb.ToString();
    }

    private static string BuildSafeSingleLine(Random rng)
    {
        int count = rng.Next(1, 6);
        var sb = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            string tok = Tokens[rng.Next(Tokens.Length)];
            if (tok.Contains('\r') || tok.Contains('\n') || tok == "\x00" || tok == "\x18"
                || tok is "?" or "~" or "!" || tok == "한글" || tok == "선반")
                tok = "G0 X10+10";
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(tok);
        }
        string line = sb.ToString().Trim();
        return line.Length == 0 ? "G0 X10+10" : line;
    }

    private static string StripSpaces(string s) => s.Replace(" ", string.Empty).Replace("\t", string.Empty);

    private static string Escape(string s) =>
        s.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t").Replace("\x00", "\\0");
}
