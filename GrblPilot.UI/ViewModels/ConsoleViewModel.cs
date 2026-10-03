/*
 * ConsoleViewModel.cs - part of ioSender UI library
 *
 * Console output log: captures ALL Grbl request/response traffic,
 * supports verbosity filtering and Clear.
 *
 * The console is the authoritative protocol trace — every line
 * exchanged between GrblPilot and the controller is recorded here.
 *
 * v0.02 / 2025-06-20 / Io Engineering (Terje Io)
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
using GrblPilot.Core.Grbl;

namespace GrblPilot.UI.ViewModels;

/// <summary>
/// Authoritative console log: records every command sent to and every
/// response received from the Grbl controller. Supports verbosity
/// filtering and Clear.
/// </summary>
public partial class ConsoleViewModel : ObservableObject
{
    private readonly IGrblProtocol _grbl;
    private readonly SynchronizationContext? _syncContext;
    private const int MaxLines = 200;

    /// <summary>
    /// Tracks the last status report state to suppress unchanged RT reports
    /// when <see cref="IsVerbose"/> is false and <see cref="ShowAllRealTime"/> is false.
    /// </summary>
    private GrblStates? _lastState;

    public ConsoleViewModel(IGrblProtocol grbl)
    {
        _grbl = grbl;
        _syncContext = SynchronizationContext.Current;

        // Subscribe to ALL Grbl traffic — both sent commands and received responses
        _grbl.CommandSent += OnCommandSent;
        _grbl.ResponseReceived += OnResponseReceived;
    }

    // ── Observable properties ─────────────────────────

    /// <summary>When true, all responses are logged (subject to filters).</summary>
    [ObservableProperty]
    private bool _isVerbose = true;

    /// <summary>Suppress real-time &lt;...&gt; status reports.</summary>
    [ObservableProperty]
    private bool _filterRealTime;

    /// <summary>Show real-time statuses even when state hasn't changed
    /// (only relevant when Verbose is off).</summary>
    [ObservableProperty]
    private bool _showAllRealTime;

    // ── The main output log ────────────────────────────

    /// <summary>
    /// The console output log — complete protocol trace.
    /// Capped at <see cref="MaxLines"/> entries (oldest removed).
    /// </summary>
    public ObservableCollection<string> OutputLog { get; } = new();

    // ── Commands ───────────────────────────────────────

    /// <summary>Clear the output log.</summary>
    [RelayCommand]
    private void Clear()
    {
        OutputLog.Clear();
        _lastState = null;
    }

    // ── Event handlers ─────────────────────────────────

    /// <summary>
    /// Handle outgoing commands: prefix with "&gt; " for line commands,
    /// "[RT:0xNN]" for real-time byte commands.
    /// </summary>
    private void OnCommandSent(object? sender, string data)
    {
        // data is either a line command ("> G0 X10") or a real-time marker ("[RT:0x87]")
        // Always show sent commands when verbose
        if (IsVerbose)
            AppendLine(data);
    }

    private void OnResponseReceived(object? sender, string data)
    {
        string trimmed = data.Trim();

        // Always show alarms and errors
        if (trimmed.StartsWith("ALARM:", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("error:", StringComparison.OrdinalIgnoreCase))
        {
            AppendLine(trimmed);
            return;
        }

        // Status report: <...>
        if (trimmed.StartsWith('<') && trimmed.EndsWith('>'))
        {
            if (IsVerbose && !FilterRealTime)
            {
                AppendLine(trimmed);
            }
            else if (!IsVerbose)
            {
                // Parse to check state change
                var report = GrblStateParser.ParseStatus(trimmed);
                bool stateChanged = _lastState != report.State;
                _lastState = report.State;
                if (ShowAllRealTime || stateChanged)
                    AppendLine(trimmed);
            }
            return;
        }

        // Verbose mode: show everything else (welcome, ok, [MSG:...], [GC:...], etc.)
        if (IsVerbose)
            AppendLine(trimmed);
    }

    // ── Helpers ────────────────────────────────────────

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

        OutputLog.Add(line);
    }
}
