/*
 * LatheStepViewModel.cs - part of ioSender UI library
 *
 * One line of the console's sequence, as the operator reads it: its number, and what the step does.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.Lathe;

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// One step of the console's sequence as the list shows it: what it does, said in the operator's own
/// language, and where it stands in the order.
/// </summary>
/// <remarks>
/// The caption is built by the sequence (it is the one that knows the operator's language) and put
/// here as text, so this holds a step and its wording and nothing else. The number is the operator's —
/// counted from one — and is what the list shows and what an automation id is built from: every row's
/// buttons are identified by the row's number, so a scenario reaches the third step's remove button
/// without depending on the wording or the order the controls happen to be created in.
/// </remarks>
public sealed partial class LatheStepViewModel : ObservableObject
{
    /// <summary>Wraps one step; the caption is filled in when the sequence lists it.</summary>
    public LatheStepViewModel(LatheStep step) => Step = step ?? throw new ArgumentNullException(nameof(step));

    /// <summary>The step itself — what the transpiler turns into GCode.</summary>
    public LatheStep Step { get; }

    /// <summary>The number the operator counts it by, from one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AutomationId))]
    [NotifyPropertyChangedFor(nameof(UpId))]
    [NotifyPropertyChangedFor(nameof(DownId))]
    [NotifyPropertyChangedFor(nameof(EditId))]
    [NotifyPropertyChangedFor(nameof(RemoveId))]
    private int _number;

    /// <summary>What the step does, in one line, in the operator's own language.</summary>
    [ObservableProperty]
    private string _caption = string.Empty;

    /// <summary>The id a scenario reaches this line by, so it does not depend on the wording.</summary>
    public string AutomationId => $"lathe.step.{Number}";

    /// <summary>The id of the button that moves this line one place earlier.</summary>
    public string UpId => $"lathe.step.{Number}.up";

    /// <summary>The id of the button that moves this line one place later.</summary>
    public string DownId => $"lathe.step.{Number}.down";

    /// <summary>The id of the button that loads this line back into the console to change it.</summary>
    public string EditId => $"lathe.step.{Number}.edit";

    /// <summary>The id of the button that takes this line out.</summary>
    public string RemoveId => $"lathe.step.{Number}.remove";
}
