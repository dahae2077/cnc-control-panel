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

namespace GrblPilot.UI.ViewModels;

/// <summary>
/// MDI (Manual Data Input) — allows users to type and send individual GCode/M-code
/// commands to the controller and see responses.
/// </summary>
public partial class MDIViewModel : ObservableObject
{
    private readonly IGrblProtocol _grbl;

    public MDIViewModel(IGrblProtocol grbl)
    {
        _grbl = grbl;
    }

    [ObservableProperty]
    private string _mdiText = string.Empty;

    [ObservableProperty]
    private bool _isSending;

    /// <summary>Response history from MDI commands.</summary>
    public ObservableCollection<string> ResponseHistory { get; } = new();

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
