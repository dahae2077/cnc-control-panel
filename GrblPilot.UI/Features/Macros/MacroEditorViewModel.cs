/*
 * MacroEditorViewModel.cs - part of ioSender UI library
 *
 * ViewModel for the Macro Editor dialog: CRUD operations on user-defined
 * GCode macros with validation (max 12 macros, non-empty name/code).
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
using GrblPilot.Core.GCode;

namespace GrblPilot.UI.Features.Macros;

/// <summary>
/// Manages editing of a collection of <see cref="Macro"/> items.
/// Supports add, delete, rename, and code editing with a maximum of 12 macros.
/// </summary>
public partial class MacroEditorViewModel : ObservableObject
{
    public const int MaxMacros = 12;

    private Macro? _addMacro; // tracks unsaved addition for rollback on cancel

    // ── Observable properties ────────────────────────────

    /// <summary>The macro collection being edited (in-place).</summary>
    public ObservableCollection<Macro> Macros { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAdd))]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    [NotifyPropertyChangedFor(nameof(CanDelete))]
    private Macro? _selectedMacro;

    [ObservableProperty]
    private string _code = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDelete))]
    private bool _confirmOnExecute = true;

    /// <summary>
    /// Holds the previously selected macro so rename can be applied
    /// when the user types a new name in the editable ComboBox.
    /// </summary>
    public Macro? LastMacro { get; private set; }

    /// <summary>
    /// Result of the dialog: <c>true</c> if the user confirmed,
    /// <c>false</c> if cancelled, <c>null</c> if not yet closed.
    /// </summary>
    public bool? DialogResult { get; private set; }

    // ── Computed properties ──────────────────────────────

    public bool CanAdd => SelectedMacro is null && Macros.Count < MaxMacros;
    public bool CanEdit => SelectedMacro is not null;
    public bool CanDelete => SelectedMacro is not null && Macros.Count > 1;

    // ── Callback for the View ────────────────────────────

    /// <summary>
    /// The View subscribes to this action to close the window when the
    /// ViewModel requests it.
    /// </summary>
    public Action? RequestClose { get; set; }

    // ── Initialisation ───────────────────────────────────

    /// <summary>
    /// Load the given macros into the collection and select the first one.
    /// </summary>
    public void LoadMacros(IEnumerable<Macro> macros)
    {
        Macros.Clear();
        foreach (var m in macros)
            Macros.Add(m);

        if (Macros.Count > 0)
            SelectedMacro = Macros[0];
        else
            SelectedMacro = null;
    }

    partial void OnSelectedMacroChanged(Macro? value)
    {
        if (value is not null)
        {
            LastMacro = value;
            Code = value.Code;
            ConfirmOnExecute = value.ConfirmOnExecute;
        }
        else
        {
            Code = string.Empty;
            ConfirmOnExecute = true;
        }
    }

    partial void OnCodeChanged(string value)
    {
        if (SelectedMacro is not null)
            SelectedMacro.Code = value;
    }

    // ── Commands ─────────────────────────────────────────

    /// <summary>
    /// Add a new macro with a unique Id and select it.
    /// </summary>
    [RelayCommand]
    private void AddMacro()
    {
        if (!CanAdd)
            return;

        int maxId = 0;
        foreach (var m in Macros)
        {
            if (m.Id > maxId)
                maxId = m.Id;
        }

        var macro = new Macro
        {
            Id = maxId + 1,
            Name = string.Empty,
            Code = string.Empty,
            ConfirmOnExecute = true
        };

        _addMacro = macro;
        Macros.Add(macro);
        SelectedMacro = macro;
    }

    /// <summary>
    /// Delete the currently selected macro.
    /// </summary>
    [RelayCommand]
    private void DeleteMacro()
    {
        if (!CanDelete)
            return;

        var toRemove = SelectedMacro;
        var index = Macros.IndexOf(toRemove!);

        Macros.Remove(toRemove!);

        // Select the neighbouring item
        if (Macros.Count > 0)
            SelectedMacro = Macros[Math.Min(index, Macros.Count - 1)];
    }

    /// <summary>
    /// Confirm changes and close the dialog.
    /// If the selected macro has an empty Code, it is removed.
    /// If no macro is selected but a name was typed, it renames LastMacro.
    /// </summary>
    [RelayCommand]
    private void Ok()
    {
        // If a macro is selected and its code is empty, delete it
        if (SelectedMacro is not null && string.IsNullOrEmpty(Code))
        {
            Macros.Remove(SelectedMacro);
        }

        // If no macro is selected and there's a LastMacro, rename it
        // (handled by the View via ComboBox text — the Name binding syncs it)

        _addMacro = null;
        DialogResult = true;
        RequestClose?.Invoke();
    }

    /// <summary>
    /// Cancel editing: roll back any unsaved addition and close.
    /// </summary>
    [RelayCommand]
    private void Cancel()
    {
        if (_addMacro is not null)
        {
            Macros.Remove(_addMacro);
            _addMacro = null;
        }

        DialogResult = false;
        RequestClose?.Invoke();
    }
}
