/*
 * MacroExecuteViewModel.cs - part of ioSender UI library
 *
 * Macro execution ViewModel: list macros, confirm + send, edit placeholder.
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
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Grbl;

using GrblPilot.UI.Shell;

namespace GrblPilot.UI.Features.Macros;

/// <summary>
/// Manages user-defined GCode macros: display in a flyout panel, execute with
/// optional confirmation, and invoke the macro editor (stub).
/// </summary>
public partial class MacroExecuteViewModel : ObservableObject
{
    private readonly IGrblProtocol _grbl;
    private readonly IMessageBoxService _messageBox;
    private readonly IMacroEditorService _macroEditor;

    public MacroExecuteViewModel(IGrblProtocol grbl, IMessageBoxService messageBox, IMacroEditorService macroEditor)
    {
        _grbl = grbl;
        _messageBox = messageBox;
        _macroEditor = macroEditor;

        Macros.CollectionChanged += (_, _) => IsMessageVisible = Macros.Count == 0;
    }

    // ── Observable properties ────────────────────────────

    /// <summary>User-defined macro list.</summary>
    public ObservableCollection<Macro> Macros { get; } = new();

    [ObservableProperty]
    private bool _isMessageVisible = true;

    // ── Callbacks ────────────────────────────────────────

    /// <summary>
    /// Invoked when the user clicks the close button on the flyout.
    /// The parent (e.g. MainViewModel or MainWindow) subscribes to hide the panel.
    /// </summary>
    public Action? OnClose { get; set; }

    // ── Public methods ───────────────────────────────────

    /// <summary>
    /// Replace the current macro collection with a new set.
    /// </summary>
    public void LoadMacros(IEnumerable<Macro> macros)
    {
        Macros.Clear();
        foreach (var macro in macros)
            Macros.Add(macro);
        // IsMessageVisible is updated via CollectionChanged handler.
    }

    // ── Commands ─────────────────────────────────────────

    /// <summary>
    /// Execute a macro, optionally confirming with the user first.
    /// Sends the macro's GCode block(s) to the controller via
    /// <see cref="IGrblProtocol.SendLineAsync"/>.
    /// </summary>
    [RelayCommand]
    private async Task ExecuteMacroAsync(Macro macro, CancellationToken ct)
    {
        if (macro is null || string.IsNullOrEmpty(macro.Code))
            return;

        if (macro.ConfirmOnExecute &&
            !await _messageBox.ConfirmAsync("매크로 실행", $"'{macro.Name}' 매크로를 실행하시겠습니까?"))
        {
            return;
        }

        await _grbl.SendLineAsync(macro.Code, ct);
    }

    /// <summary>
    /// Hide the macro flyout by invoking the <see cref="OnClose"/> callback.
    /// </summary>
    [RelayCommand]
    private void Close()
    {
        OnClose?.Invoke();
    }

    /// <summary>
    /// True when the host provides a macro editor. A host without one leaves this false, so the
    /// edit action is disabled rather than presenting a button that does nothing.
    /// </summary>
    public bool CanEditMacros => _macroEditor.IsAvailable;

    /// <summary>
    /// Opens the macro editor dialog for CRUD operations on the macro list.
    /// After the dialog closes with a true result, the caller is responsible
    /// for persisting changes via <see cref="LoadMacros"/>.
    /// </summary>
    [RelayCommand]
    private void EditMacros()
    {
        if (!CanEditMacros)
            return;

        _macroEditor.ShowEditor(Macros);
    }
}
