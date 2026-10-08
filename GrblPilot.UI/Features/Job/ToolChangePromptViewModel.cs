/*
 * ToolChangePromptViewModel.cs - part of ioSender UI library
 *
 * The dialog a parked job raises: the controller is holding the program until the operator changes
 * the tool, and this is what asks for it.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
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
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Job;

/// <summary>
/// Asks the operator to change the tool a parked program is waiting for.
/// </summary>
/// <remarks>
/// <para>
/// A manual tool change parks the program in the controller's <c>Tool</c> state and holds the `M6`
/// line's acknowledgement (agent/specs/grblhal-protocol.md §8). The status line alone left the machine
/// standing still with nothing that had to be answered, which is easy to miss; the dialog is modal,
/// so the run cannot be continued by accident and the operator is looking at it.
/// </para>
/// <para>
/// The dialog does not touch the controller itself: the job that raises it assigns
/// <see cref="ContinueRequested"/> and <see cref="AbortRequested"/>, so the acknowledgement goes
/// through the same cycle-start path as the button (<see cref="JobViewModel"/>).
/// </para>
/// </remarks>
public partial class ToolChangePromptViewModel : ObservableObject, IClosableDialog
{
    private readonly ILocalizationService? _localization;

    public ToolChangePromptViewModel(ILocalizationService? localization = null)
    {
        _localization = localization;
    }

    /// <summary>Tool the program's `M6` asks for; 0 when the block names none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTool))]
    [NotifyPropertyChangedFor(nameof(ToolText))]
    private int _toolNumber;

    /// <summary>True when the block named a tool, so the dialog can show which one.</summary>
    public bool HasTool => ToolNumber > 0;

    /// <summary>The tool to load, as the dialog shows it.</summary>
    public string ToolText => string.Format(
        _localization?.GetString("ToolChange_ToolFormat", "Tool T{0}") ?? "Tool T{0}", ToolNumber);

    /// <summary>What the operator has to do.</summary>
    public string Message => _localization?.GetString("ToolChange_Message",
        "Change the tool, then press Continue. The program carries on from where it stopped.") ??
        "Change the tool, then press Continue. The program carries on from where it stopped.";

    /// <summary>Assigned by the job that raises the dialog: continue the program.</summary>
    public Action? ContinueRequested { get; set; }

    /// <summary>Assigned by the job that raises the dialog: end the program instead.</summary>
    public Action? AbortRequested { get; set; }

    /// <inheritdoc />
    public Action? OnClose { get; set; }

    /// <summary>The operator changed the tool: continue the program.</summary>
    [RelayCommand]
    private void Continue()
    {
        ContinueRequested?.Invoke();
        OnClose?.Invoke();
    }

    /// <summary>The operator does not want to carry on: end the job.</summary>
    [RelayCommand]
    private void Abort()
    {
        AbortRequested?.Invoke();
        OnClose?.Invoke();
    }
}
