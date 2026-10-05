/*
 * MacroEditorService.cs - part of ioSender App (WPF)
 *
 * No-op stub for IMacroEditorService (macro editor not yet ported).
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Collections.ObjectModel;
using GrblPilot.Core.GCode;
using GrblPilot.UI.Features.Macros;

namespace GrblPilot.Wpf.App.Services;

/// <summary>
/// No-op stub — macro editor not yet ported to WPF.
/// </summary>
public class MacroEditorService : IMacroEditorService
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public bool? ShowEditor(ObservableCollection<Macro> macros)
    {
        // TODO: 매크로 편집기 창을 WPF로 포팅하면 IsAvailable = true 로 바꾼다.
        return null;
    }
}
