/*
 * MDIViewModel.cs - part of ioSender UI library
 *
 * Manual Data Input (MDI) command entry and transmission.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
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
using GrblPilot.Core.GCode.Editing;
using GrblPilot.Core.Protocol;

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

    private readonly IControllerProtocol _controller;

    /// <summary>Commands sent from here, oldest first — the raw material for the command line.</summary>
    private readonly List<string> _history = [];

    /// <summary>Where recall stands in <see cref="_history"/>; the count means "not recalling".</summary>
    private int _recallIndex;

    /// <summary>What was in the box before recall started, so ↓ can bring it back.</summary>
    private string _draft = string.Empty;

    public MDIViewModel(IControllerProtocol controller)
    {
        _controller = controller;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Suggestion))]
    [NotifyPropertyChangedFor(nameof(HasSuggestion))]
    private string _mdiText = string.Empty;

    [ObservableProperty]
    private bool _isSending;

    [ObservableProperty]
    private bool _isHistoryOpen;

    /// <summary>Response history from MDI commands.</summary>
    public ObservableCollection<string> ResponseHistory { get; } = new();

    /// <summary>Successfully executed commands, newest first (for the history dropdown).</summary>
    public ObservableCollection<string> CommandHistory { get; } = new();

    /// <summary>True when at least one command has succeeded and can be picked from the dropdown.</summary>
    public bool HasCommandHistory => CommandHistory.Count > 0;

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

    /// <summary>Opens or closes the dropdown of successfully executed commands.</summary>
    [RelayCommand]
    private void ToggleHistory()
    {
        IsHistoryOpen = !IsHistoryOpen;
    }

    /// <summary>Fills the MDI box with a command chosen from the history dropdown.</summary>
    [RelayCommand]
    private void SelectHistoryCommand(string? command)
    {
        if (string.IsNullOrEmpty(command))
            return;

        MdiText = GCodeAutoSpacer.Format(command, command.Length).Text;
        _recallIndex = _history.Count;
        IsHistoryOpen = false;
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

                string response = await _controller.SendAndWaitAsync(trimmed, ct);
                ResponseHistory.Add($"> {trimmed}");

                if (!string.IsNullOrEmpty(response))
                    ResponseHistory.Add(response);

                if (IsSuccessResponse(response))
                    Remember(trimmed);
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
    /// Remembers a successfully executed command for ↑/↓ recall, completion, and the dropdown.
    /// Re-running a command moves it to the most recent slot so the list stays duplicate-free.
    /// </summary>
    private void Remember(string command)
    {
        string formatted = GCodeAutoSpacer.Format(command, command.Length).Text;

        int existingIndex = _history.IndexOf(formatted);
        if (existingIndex >= 0)
            _history.RemoveAt(existingIndex);

        _history.Add(formatted);

        while (_history.Count > MaxHistory)
            _history.RemoveAt(0);

        int existingDropdownIndex = CommandHistory.IndexOf(formatted);
        if (existingDropdownIndex >= 0)
            CommandHistory.RemoveAt(existingDropdownIndex);

        CommandHistory.Insert(0, formatted);

        while (CommandHistory.Count > MaxHistory)
            CommandHistory.RemoveAt(CommandHistory.Count - 1);

        OnPropertyChanged(nameof(HasCommandHistory));
        _recallIndex = _history.Count;
    }

    private static bool IsSuccessResponse(string? response)
    {
        if (string.IsNullOrWhiteSpace(response))
            return false;

        string trimmed = response.Trim();
        return !trimmed.StartsWith("error", StringComparison.OrdinalIgnoreCase)
               && !trimmed.StartsWith("ALARM", StringComparison.OrdinalIgnoreCase);
    }
}
