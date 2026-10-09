/*
 * MacroEditorViewModel.cs - part of ioSender UI library
 *
 * The macro editor dialog: name, GCode body and confirmation for each of the operator's macros.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Macros;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Macros;

/// <summary>
/// Defines the macros the panel offers: add one, name it, write its GCode, say whether pressing it
/// asks first, and save the set.
/// </summary>
/// <remarks>
/// <para>
/// The editor works on copies and only reaches the store on <b>저장</b>: a name typed and thought
/// better of is not something the file should have seen. Everything the operator can see — the list,
/// the fields, the checkbox — is one of those copies, which is why the fields bind to the selected
/// macro rather than to properties of their own.
/// </para>
/// <para>
/// The set is saved as a whole (there is no per-macro file), so a save that fails leaves what was
/// stored untouched and says so on the dialog's own line — the operator is looking at the dialog, and
/// a silent save is how a macro is typed again next session.
/// </para>
/// </remarks>
public partial class MacroEditorViewModel : ObservableObject, IClosableDialog
{
    private readonly IMacroStore _store;
    private readonly IDiagnosticsService? _diagnostics;
    private readonly ILocalizationService? _localization;

    /// <param name="store">Where the set is read from and written to.</param>
    /// <param name="diagnostics">Where a failed save is recorded.</param>
    /// <param name="localization">Where the dialog's own sentences come from.</param>
    public MacroEditorViewModel(IMacroStore store, IDiagnosticsService? diagnostics = null,
                                ILocalizationService? localization = null)
    {
        _store = store;
        _diagnostics = diagnostics;
        _localization = localization;
    }

    /// <inheritdoc />
    public Action? OnClose { get; set; }

    // ── Observable properties ────────────────────────────

    /// <summary>The macros being edited, in the order the panel shows them.</summary>
    public ObservableCollection<Macro> Macros { get; } = new();

    /// <summary>The macro the fields below the list are editing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyCanExecuteChangedFor(nameof(RemoveMacroCommand))]
    private Macro? _selectedMacro;

    /// <summary>
    /// Whether a macro is selected — what the fields and the checkbox are enabled on. With nothing
    /// selected there is nothing to edit, and a field bound to a macro that is not there is a field
    /// the operator can type into to no effect.
    /// </summary>
    public bool HasSelection => SelectedMacro is not null;

    /// <summary>What the last press did — a save that failed has to say so where the operator is looking.</summary>
    [ObservableProperty]
    private string _statusMessage = string.Empty;

    // ── Public members ───────────────────────────────────

    /// <summary>
    /// Start editing: take a copy of what is stored, and select the first macro.
    /// </summary>
    /// <remarks>
    /// Called each time the dialog opens. Working on copies is what keeps a cancel (closing without
    /// saving) from having already changed the panel's macros.
    /// </remarks>
    public void Open()
    {
        Macros.Clear();

        foreach (Macro stored in _store.Load())
            Macros.Add(Copy(stored));

        SelectedMacro = Macros.FirstOrDefault();
        StatusMessage = string.Empty;
    }

    // ── Commands ─────────────────────────────────────────

    /// <summary>Add a macro to the bottom of the list and select it, ready to be named.</summary>
    [RelayCommand]
    private void AddMacro()
    {
        var macro = new Macro { Name = Text("Macro_Editor_NewName", "새 매크로") };

        Macros.Add(macro);
        SelectedMacro = macro;
    }

    /// <summary>Take the selected macro out of the list.</summary>
    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void RemoveMacro()
    {
        if (SelectedMacro is not { } macro)
            return;

        int index = Macros.IndexOf(macro);
        Macros.Remove(macro);

        // What the operator is left editing: the one that took its place, or the last one.
        SelectedMacro = Macros.Count > 0 ? Macros[Math.Min(index, Macros.Count - 1)] : null;
    }

    /// <summary>
    /// Write the whole set to the store, which is what makes it the panel's and what makes it outlive
    /// the session.
    /// </summary>
    [RelayCommand]
    private void SaveMacros()
    {
        try
        {
            int number = 0;

            foreach (Macro macro in Macros)
                macro.Id = ++number;

            _store.Save(Macros);

            _diagnostics?.LogTrace($"MacroEditor: saved {Macros.Count} macro(s).");
            StatusMessage = string.Format(CultureInfo.CurrentCulture,
                Text("Macro_Editor_Saved", "{0}개 매크로를 저장했습니다."), Macros.Count);
        }
        catch (Exception ex)
        {
            // The set that was stored is untouched (the write failed), and the operator is told here
            // rather than by a dialog on top of the dialog they are working in.
            _diagnostics?.LogWarning($"MacroEditor: could not save the macros: {ex.Message}");
            StatusMessage = Text("Macro_Editor_SaveFailed", "저장하지 못했습니다") + $": {ex.Message}";
        }
    }

    /// <summary>Close the dialog.</summary>
    [RelayCommand]
    private void Close() => OnClose?.Invoke();

    // ── Internal ─────────────────────────────────────────

    /// <summary>Whether there is a macro selected for the remove button to act on.</summary>
    private bool CanRemove => SelectedMacro is not null;

    /// <summary>
    /// A macro the editor can edit without touching what is stored: name, body, confirmation and the
    /// session flag are the whole of it.
    /// </summary>
    private static Macro Copy(Macro macro) => new()
    {
        Id = macro.Id,
        Name = macro.Name,
        Code = macro.Code,
        ConfirmOnExecute = macro.ConfirmOnExecute,
        IsSession = macro.IsSession
    };

    /// <summary>A sentence in the operator's language; the fallback keeps the dialog usable without DI.</summary>
    private string Text(string key, string fallback) =>
        _localization?.GetString(key, fallback) ?? fallback;
}
