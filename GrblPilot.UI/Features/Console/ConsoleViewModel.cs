/*
 * ConsoleViewModel.cs - part of ioSender UI library
 *
 * Console output log: captures ALL controller request/response traffic,
 * supports verbosity filtering and Clear.
 *
 * The console is the authoritative protocol trace — every line
 * exchanged between the app and the controller is recorded here.
 *
 * v0.03 / 2026-10-09 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Protocol;

namespace GrblPilot.UI.Features.Console;

/// <summary>
/// Console log: records the commands sent to and the answers received from the controller.
/// <para>
/// The status poll runs several times a second, so logging every report would bury everything
/// else under a column of identical lines. A report is therefore logged when the machine state
/// changes — the state itself is shown by the status lamp — and the poll requests themselves are
/// left out entirely. <see cref="ShowAllRealTime"/> brings the raw polling trace back,
/// <see cref="FilterRealTime"/> hides the reports altogether.
/// </para>
/// </summary>
public partial class ConsoleViewModel : ObservableObject
{
    private readonly IControllerProtocol _controller;
    private readonly SynchronizationContext? _syncContext;
    private const int MaxLines = 200;

    /// <summary>
    /// Last state seen in a status report, so a repeated report (the polling echo) can be told
    /// from a report that actually says something new.
    /// </summary>
    private ControllerStatus? _lastState;

    /// <summary>Number the next appended line gets; it runs on across the capped log.</summary>
    private int _nextLineNumber = 1;

    public ConsoleViewModel(IControllerProtocol controller)
    {
        _controller = controller;
        _syncContext = SynchronizationContext.Current;

        // Subscribe to ALL traffic — both sent commands and received responses
        _controller.CommandSent += OnCommandSent;
        _controller.ResponseReceived += OnResponseReceived;
    }

    // ── Observable properties ─────────────────────────

    /// <summary>When true, chatter other than status reports is logged (ok, welcome, [MSG:...]).</summary>
    [ObservableProperty]
    private bool _isVerbose = true;

    /// <summary>Suppress real-time &lt;...&gt; status reports.</summary>
    [ObservableProperty]
    private bool _filterRealTime;

    /// <summary>Show every status report and poll request, including the unchanged ones.</summary>
    [ObservableProperty]
    private bool _showAllRealTime;

    // ── The main output log ────────────────────────────

    /// <summary>
    /// The console output log — commands, chatter and machine state changes.
    /// Capped at <see cref="MaxLines"/> entries (oldest removed).
    /// </summary>
    public ObservableCollection<ConsoleLine> OutputLog { get; } = new();

    // ── Commands ───────────────────────────────────────

    /// <summary>Clear the output log; the next line starts a new count.</summary>
    [RelayCommand]
    private void Clear()
    {
        OutputLog.Clear();
        _lastState = null;
        _nextLineNumber = 1;
    }

    // ── Event handlers ─────────────────────────────────

    /// <summary>
    /// Handle outgoing commands: prefix with "&gt; " for line commands,
    /// "[RT:0xNN]" for real-time byte commands.
    /// </summary>
    private void OnCommandSent(object? sender, string data)
    {
        // The status poll is a heartbeat, not an operator action: four requests a second would
        // be most of the log. ShowAllRealTime asks for the raw trace anyway.
        if (!ShowAllRealTime && _controller.ClassifySent(data) == SentKind.StatusRequest)
            return;

        if (IsVerbose)
            AppendLine(data);
    }

    private void OnResponseReceived(object? sender, string data)
    {
        string trimmed = data.Trim();

        // Always show alarms and errors — they are why a console is open.
        if (_controller.ClassifyResponse(trimmed) == ResponseKind.Rejection)
        {
            AppendLine(trimmed);
            return;
        }

        // Status report
        if (_controller.TryParseStatusLine(trimmed, out ControllerState state))
        {
            LogStatusReport(trimmed, state);
            return;
        }

        // Verbose mode: show everything else (welcome, ok, [MSG:...], [GC:...], etc.)
        if (IsVerbose)
            AppendLine(trimmed);
    }

    // ── Helpers ────────────────────────────────────────

    /// <summary>
    /// Logs a status report only when it says something new. The machine state it carries is
    /// what the operator watches, and that is read from the status lamp rather than from a log.
    /// </summary>
    private void LogStatusReport(string report, ControllerState state)
    {
        bool stateChanged = _lastState != state.State;
        _lastState = state.State;

        if (FilterRealTime)
            return;

        if (ShowAllRealTime || stateChanged)
            AppendLine(report);
    }

    /// <summary>
    /// Append a line to the output log, maintaining the cap.
    /// Thread-safe: dispatches to UI thread if needed.
    /// </summary>
    private void AppendLine(string line)
    {
        if (string.IsNullOrEmpty(line))
            return;

        if (_syncContext != null && SynchronizationContext.Current != _syncContext)
        {
            _syncContext.Post(_ => AppendLineCore(line), null);
        }
        else
        {
            AppendLineCore(line);
        }
    }

    private void AppendLineCore(string line)
    {
        while (OutputLog.Count >= MaxLines)
            OutputLog.RemoveAt(0);

        OutputLog.Add(new ConsoleLine(_nextLineNumber++, line));
    }
}
