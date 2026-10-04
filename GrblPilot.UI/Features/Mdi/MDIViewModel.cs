/*
 * MDIViewModel.cs - part of ioSender UI library
 *
 * Manual Data Input (MDI) command entry and transmission.
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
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

namespace GrblPilot.UI.Features.Mdi;

/// <summary>
/// MDI (Manual Data Input) — allows users to type and send individual GCode/M-code
/// commands to the controller and see responses.
/// <para>
/// The box behaves like a command line: the commands sent from here are remembered, ↑/↓ walk
/// back and forward through them, and what is typed is completed from them (Tab takes the hint).
/// </para>
/// </summary>
public partial class MDIViewModel : ObservableObject
{
    /// <summary>How many sent commands are kept for recall and completion.</summary>
    private const int MaxHistory = 50;

    private readonly IGrblProtocol _grbl;

    /// <summary>Commands sent from here, oldest first — the raw material for the command line.</summary>
    private readonly List<string> _history = [];

    /// <summary>Where recall stands in <see cref="_history"/>; the count means "not recalling".</summary>
    private int _recallIndex;

    /// <summary>What was in the box before recall started, so ↓ can bring it back.</summary>
    private string _draft = string.Empty;

    public MDIViewModel(IGrblProtocol grbl)
    {
        _grbl = grbl;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Suggestion))]
    [NotifyPropertyChangedFor(nameof(HasSuggestion))]
    private string _mdiText = string.Empty;

    [ObservableProperty]
    private bool _isSending;

    /// <summary>Response history from MDI commands.</summary>
    public ObservableCollection<string> ResponseHistory { get; } = new();

    // ── Command line ────────────────────────────────────

    /// <summary>
    /// The newest command that starts with what is typed — the completion Tab would insert.
    /// Empty while nothing is typed, when nothing matches, and when the text is already a whole
    /// command; a hint that repeats what is in the box would be noise.
    /// </summary>
    public string Suggestion =>
        MdiText.Length == 0
            ? string.Empty
            : _history.FindLast(command => command.Length > MdiText.Length
                && command.StartsWith(MdiText, StringComparison.OrdinalIgnoreCase)) ?? string.Empty;

    /// <summary>True while there is a completion to offer.</summary>
    public bool HasSuggestion => Suggestion.Length > 0;

    /// <summary>↑ — walk back through the commands sent from here.</summary>
    [RelayCommand]
    private void RecallPrevious()
    {
        if (_history.Count == 0)
            return;

        if (_recallIndex == _history.Count)
            _draft = MdiText;   // the first ↑ remembers what was being typed

        _recallIndex = Math.Max(0, _recallIndex - 1);
        MdiText = _history[_recallIndex];
    }

    /// <summary>↓ — walk forward again, and back to the draft past the newest command.</summary>
    [RelayCommand]
    private void RecallNext()
    {
        if (_recallIndex >= _history.Count)
            return;

        _recallIndex++;
        MdiText = _recallIndex == _history.Count ? _draft : _history[_recallIndex];
    }

    /// <summary>Tab — take the completion hint into the box.</summary>
    [RelayCommand]
    private void AcceptSuggestion()
    {
        if (HasSuggestion)
            MdiText = Suggestion;
    }

    /// <summary>
    /// Send the current MDI text to the controller.
    /// Supports single commands (G0, G1, M3, etc.) and multi-line input.
    /// </summary>
    [RelayCommand]
    private async Task SendMDIAsync(CancellationToken ct)
    {
        string text = MdiText.Trim();
        if (string.IsNullOrEmpty(text))
            return;

        IsSending = true;

        try
        {
            // Split multi-line input
            string[] lines = text.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries);

            foreach (string line in lines)
            {
                string trimmed = line.Trim();
                if (trimmed.Length == 0)
                    continue;

                string response = await _grbl.SendAndWaitAsync(trimmed, ct);
                Remember(trimmed);
                ResponseHistory.Add($"> {trimmed}");

                if (!string.IsNullOrEmpty(response))
                    ResponseHistory.Add(response);
            }
        }
        catch (OperationCanceledException)
        {
            ResponseHistory.Add("MDI cancelled.");
        }
        catch (Exception ex)
        {
            ResponseHistory.Add($"Error: {ex.Message}");
        }
        finally
        {
            IsSending = false;
            MdiText = string.Empty;
        }
    }

    /// <summary>
    /// Clear the response history.
    /// </summary>
    [RelayCommand]
    private void ClearHistory()
    {
        ResponseHistory.Clear();
    }

    // ── Internal ────────────────────────────────────────

    /// <summary>
    /// Remembers a command for recall and completion. Sending the same command twice in a row —
    /// jogging by MDI, say — must not turn the history into a wall of duplicates.
    /// </summary>
    private void Remember(string command)
    {
        if (_history.Count == 0 || _history[^1] != command)
        {
            _history.Add(command);

            while (_history.Count > MaxHistory)
                _history.RemoveAt(0);
        }

        _recallIndex = _history.Count;
    }

    /// <summary>
    /// Cycle start — resume after feed hold.
    /// </summary>
    [RelayCommand]
    private async Task CycleStartAsync(CancellationToken ct)
    {
        await _grbl.CycleStartAsync(ct);
    }

    /// <summary>
    /// Feed hold — pause motion immediately.
    /// </summary>
    [RelayCommand]
    private async Task FeedHoldAsync(CancellationToken ct)
    {
        await _grbl.FeedHoldAsync(ct);
    }
}
