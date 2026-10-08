using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Protocol;

namespace GrblPilot.UI.Features.Macros;

/// <summary>
/// Manages user-defined GCode macros: display in the macro panel and execute with optional
/// confirmation.
/// </summary>
public partial class MacroExecuteViewModel : ObservableObject
{
    private readonly IControllerProtocol _controller;
    private readonly IMessageBoxService _messageBox;

    public MacroExecuteViewModel(IControllerProtocol controller, IMessageBoxService messageBox)
    {
        _controller = controller;
        _messageBox = messageBox;

        Macros.CollectionChanged += (_, _) => IsMessageVisible = Macros.Count == 0;
    }

    // ── Observable properties ────────────────────────────

    /// <summary>User-defined macro list.</summary>
    public ObservableCollection<Macro> Macros { get; } = new();

    [ObservableProperty]
    private bool _isMessageVisible = true;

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
    /// <see cref="IControllerProtocol.SendLineAsync"/>.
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

        await _controller.SendLineAsync(macro.Code, ct);
    }
}
