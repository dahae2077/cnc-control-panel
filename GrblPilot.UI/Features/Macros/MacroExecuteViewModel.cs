/*
 * MacroExecuteViewModel.cs - part of ioSender UI library
 *
 * The macro panel: the operator's macros as buttons, and the editor that defines them.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Job;
using GrblPilot.Core.Macros;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Macros;

/// <summary>
/// The macro panel: the operator's macros, each one a button that runs it, and the way into the
/// editor that defines them.
/// </summary>
/// <remarks>
/// <para>
/// The macros themselves are the store's (see <see cref="IMacroStore"/>) — the panel shows what is
/// saved and reads it back after the editor closes, so a macro added in the dialog is on a button
/// here without the two ViewModels knowing each other's lists.
/// </para>
/// <para>
/// A press runs the macro now, through <see cref="IMacroRunner"/>: it is a command the operator
/// reaches for, not a program, so it does not take over the loaded program's progress, listing or
/// viewer. While a program is streaming the macro's lines would go out <i>between</i> the program's
/// lines, which is rarely what pressing a setup macro mid-cut means — so that press is confirmed
/// first, whatever the macro's own confirmation setting says.
/// </para>
/// </remarks>
public partial class MacroExecuteViewModel : ObservableObject
{
    private readonly IMacroStore _store;
    private readonly IMacroRunner _runner;
    private readonly IMessageBoxService _messageBox;
    private readonly IWindowService? _windows;
    private readonly MacroEditorViewModel? _editor;
    private readonly IJobRunner? _job;
    private readonly IDiagnosticsService? _diagnostics;
    private readonly ILocalizationService? _localization;

    /// <param name="store">Where the macros are kept between runs.</param>
    /// <param name="runner">How a macro's lines reach the controller.</param>
    /// <param name="messageBox">How a macro's own confirmation and a failure are put to the operator.</param>
    /// <param name="windows">How the editor is shown; optional, so the panel can be built headless.</param>
    /// <param name="editor">The editor the panel opens; optional with <paramref name="windows"/>.</param>
    /// <param name="job">Whether a program is streaming, which is what a macro press has to ask about.</param>
    /// <param name="diagnostics">Where a run's outcome is recorded.</param>
    /// <param name="localization">Where the panel's own sentences come from.</param>
    public MacroExecuteViewModel(
        IMacroStore store,
        IMacroRunner runner,
        IMessageBoxService messageBox,
        IWindowService? windows = null,
        MacroEditorViewModel? editor = null,
        IJobRunner? job = null,
        IDiagnosticsService? diagnostics = null,
        ILocalizationService? localization = null)
    {
        _store = store;
        _runner = runner;
        _messageBox = messageBox;
        _windows = windows;
        _editor = editor;
        _job = job;
        _diagnostics = diagnostics;
        _localization = localization;

        Macros.CollectionChanged += (_, _) => IsMessageVisible = Macros.Count == 0;

        // The macros the operator defined last session are on the panel at startup: waiting for a
        // press would show an empty panel to someone who has macros.
        Reload();
    }

    // ── Observable properties ────────────────────────────

    /// <summary>The operator's macros, in the order they are defined.</summary>
    public ObservableCollection<Macro> Macros { get; } = new();

    /// <summary>True while there is nothing to list, which is when the panel says how to add one.</summary>
    [ObservableProperty]
    private bool _isMessageVisible = true;

    /// <summary>
    /// True while a macro is being sent: the buttons go dead rather than starting a second run on top
    /// of the first (and a press that is ignored looks exactly like a panel that stopped answering).
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExecuteMacroCommand))]
    private bool _isRunning;

    /// <summary>Whether a macro can be started now.</summary>
    private bool CanRun => !IsRunning;

    // ── Public members ───────────────────────────────────

    /// <summary>
    /// Take the saved macros as the panel's list. Called at startup and after the editor closes —
    /// whatever the editor saved is what the buttons show.
    /// </summary>
    /// <remarks>
    /// Each macro's <see cref="Macro.Id"/> is its position in the list, because that is what the
    /// buttons' <c>AutomationId</c>s are built from: a hand-written macro file need not number them,
    /// and two buttons with one id would hide each other from every scenario that looks one up.
    /// </remarks>
    public void Reload()
    {
        Macros.Clear();

        int number = 0;

        foreach (Macro macro in _store.Load())
        {
            macro.Id = ++number;
            Macros.Add(macro);
        }

        // Clearing the list on an empty store raises no CollectionChanged for a removal, so the
        // message's visibility is settled here as well as by the handler.
        IsMessageVisible = Macros.Count == 0;
    }

    // ── Commands ─────────────────────────────────────────

    /// <summary>
    /// Run a macro: the operator's confirmation first, then its lines down the link.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task ExecuteMacroAsync(Macro? macro, CancellationToken ct)
    {
        if (macro is null || string.IsNullOrWhiteSpace(macro.Code) || IsRunning)
            return;

        if (!await ConfirmAsync(macro))
            return;

        IsRunning = true;

        try
        {
            MacroRunOutcome outcome = await _runner.RunAsync(macro.Code, ct);

            if (outcome == MacroRunOutcome.Completed)
            {
                _diagnostics?.LogTrace($"Macro '{macro.Name}' ran.");
                return;
            }

            _diagnostics?.LogWarning($"Macro '{macro.Name}' did not run to the end: {outcome}.");
            _messageBox.ShowError(
                Text("Macro_Run_Failed", "매크로 실행 실패"),
                $"'{macro.Name}': " + (outcome == MacroRunOutcome.Rejected
                    ? Text("Macro_Run_Rejected", "컨트롤러가 줄을 거부했습니다(에러 또는 알람).")
                    : Text("Macro_Run_TimedOut", "컨트롤러가 제때 응답하지 않았습니다.")));
        }
        catch (OperationCanceledException)
        {
            // The operator stopped it (or the app is closing): nothing to report.
        }
        finally
        {
            IsRunning = false;
        }
    }

    /// <summary>
    /// Open the macro editor, and take up whatever it saved when it closes.
    /// </summary>
    /// <remarks>
    /// A headless composition has no window service, and then this does nothing — the editor is
    /// still there for a test to drive directly.
    /// </remarks>
    [RelayCommand]
    private async Task OpenEditorAsync()
    {
        if (_windows is null || _editor is null)
            return;

        _editor.Open();
        await _windows.ShowDialogAsync(_editor);
        Reload();
    }

    // ── Internal ─────────────────────────────────────────

    /// <summary>
    /// The question a press has to answer first, or true when it has none to ask.
    /// </summary>
    /// <remarks>
    /// A macro being streamed in the middle of a program is a different proposition from the same
    /// macro pressed while the machine is idle, so it gets its own words — and it is asked even when
    /// the macro itself is set to run without a confirmation.
    /// </remarks>
    private Task<bool> ConfirmAsync(Macro macro)
    {
        if (IsProgramRunning)
        {
            return _messageBox.ConfirmAsync(
                Text("Macro_Run_Title", "매크로 실행"),
                string.Format(CultureInfo.CurrentCulture,
                    Text("Macro_Run_ConfirmWhileRunning",
                        "작업이 실행 중입니다. '{0}' 매크로를 지금 보내면 실행 중인 프로그램 사이에 끼어듭니다. 계속할까요?"),
                    macro.Name));
        }

        if (!macro.ConfirmOnExecute)
            return Task.FromResult(true);

        return _messageBox.ConfirmAsync(
            Text("Macro_Run_Title", "매크로 실행"),
            string.Format(CultureInfo.CurrentCulture,
                Text("Macro_Run_Confirm", "'{0}' 매크로를 실행하시겠습니까?"),
                macro.Name));
    }

    /// <summary>Whether a program is streaming, parked or feed-held — the states a press interrupts.</summary>
    private bool IsProgramRunning =>
        _job?.State is JobState.Running or JobState.Paused or JobState.AwaitingToolChange;

    /// <summary>A sentence in the operator's language; the fallback keeps the panel usable without DI.</summary>
    private string Text(string key, string fallback) =>
        _localization?.GetString(key, fallback) ?? fallback;
}
