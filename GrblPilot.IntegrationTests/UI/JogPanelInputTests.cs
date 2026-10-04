using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GrblPilot.Avalonia.App.Features.Jog;
using GrblPilot.Avalonia.App.Controls;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.UI.Features.Jog;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// The keyboard half of jogging: which key runs which command, and when the keys must do
/// nothing at all. The panel owns the keyboard — a stolen arrow key would move a real machine
/// instead of a text cursor — so the rules are pinned here rather than by driving input events.
/// </summary>
public class JogPanelInputTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly JogViewModel _jog;

    public JogPanelInputTests()
    {
        _services = new ServiceCollection()
            .AddSingleton<ICommunicationStream, Mocks.MockCommunicationStream>()
            .AddSingleton<IGrblProtocol, GrblProtocol>()
            .AddSingleton<IMachineState, MachineState>()
            .AddSingleton<JogViewModel>()
            .BuildServiceProvider();

        _jog = _services.GetRequiredService<JogViewModel>();
    }

    [AvaloniaFact]
    public void CommandForKey_MapsArrowsToXAndY_PageKeysToZ()
    {
        JogPanelInput.CommandForKey(_jog, Key.Left).Should().BeSameAs(_jog.JogXMinusCommand);
        JogPanelInput.CommandForKey(_jog, Key.Right).Should().BeSameAs(_jog.JogXPlusCommand);
        JogPanelInput.CommandForKey(_jog, Key.Down).Should().BeSameAs(_jog.JogYMinusCommand);
        JogPanelInput.CommandForKey(_jog, Key.Up).Should().BeSameAs(_jog.JogYPlusCommand);
        JogPanelInput.CommandForKey(_jog, Key.PageDown).Should().BeSameAs(_jog.JogZMinusCommand);
        JogPanelInput.CommandForKey(_jog, Key.PageUp).Should().BeSameAs(_jog.JogZPlusCommand);
    }

    [AvaloniaFact]
    public void CommandForKey_IsNull_ForTheOtherKeys()
    {
        JogPanelInput.CommandForKey(_jog, Key.A).Should().BeNull();
        JogPanelInput.CommandForKey(_jog, Key.Space).Should().BeNull();
        JogPanelInput.CommandForKey(_jog, Key.End).Should().BeNull();
    }

    [AvaloniaFact]
    public void FocusedControlOwnsArrowKeys_IsFalse_WhenNothingIsFocused()
    {
        JogPanelInput.FocusedControlOwnsArrowKeys(null).Should().BeFalse();
    }

    [AvaloniaFact]
    public void FocusedControlOwnsArrowKeys_IsFalse_ForAControlThatIgnoresThem()
    {
        var text = new TextBlock();

        JogPanelInput.FocusedControlOwnsArrowKeys(text).Should().BeFalse(
            "a label does not consume the arrow keys, so the jog panel may have them");
    }

    [AvaloniaTheory]
    [InlineData(typeof(TextBox))]          // the feed rate box inside the panel
    [InlineData(typeof(NumericUpDown))]    // editing a dimension
    [InlineData(typeof(ComboBox))]         // the step selector inside the panel
    [InlineData(typeof(DataGrid))]         // walking the program listing
    [InlineData(typeof(ListBox))]
    [InlineData(typeof(TreeView))]
    [InlineData(typeof(Slider))]           // moving an override
    [InlineData(typeof(ScrollViewer))]
    public void FocusedControlOwnsArrowKeys_IsTrue_ForControlsThatUseTheKeys(Type controlType)
    {
        var control = (Control)Activator.CreateInstance(controlType)!;

        JogPanelInput.FocusedControlOwnsArrowKeys(control).Should().BeTrue(
            $"{controlType.Name} uses the arrow keys itself, so jogging must not take them");
    }

    /// <summary>
    /// Focus often sits on a child of the control that owns the keys (a NumericUpDown's editor
    /// is a text box), so the walk has to look upwards, not only at the focused element.
    /// </summary>
    [AvaloniaFact]
    public void FocusedControlOwnsArrowKeys_WalksUp_FromTheFocusedChild()
    {
        var inner = new TextBlock();
        var scroller = new ScrollViewer { Content = inner };
        var host = new Window { Content = scroller };
        host.Show();

        JogPanelInput.FocusedControlOwnsArrowKeys(inner).Should().BeTrue(
            "the focus can sit on a child of the control that owns the keys");
    }

    /// <summary>
    /// Presses decide where the keyboard goes: the controls that need it keep it, everything
    /// else in the panel hands it over so the arrow keys jog again.
    /// </summary>
    [AvaloniaFact]
    public void KeepsItsOwnKeyboard_HoldsForTheControlsThatNeedTheKeys()
    {
        JogPanelInput.KeepsItsOwnKeyboard(new TextBox()).Should().BeTrue("the feed rate box");
        JogPanelInput.KeepsItsOwnKeyboard(new ComboBox()).Should().BeTrue("the step selector");
        JogPanelInput.KeepsItsOwnKeyboard(new NumericUpDown()).Should().BeTrue();
    }

    /// <summary>
    /// The walk upwards matters as much as the type test: a press lands on whatever visual is
    /// under the pointer, which inside a button is a template child of it.
    /// </summary>
    [AvaloniaFact]
    public void KeepsItsOwnKeyboard_IsFalse_ForAClickOnAJogButton()
    {
        var view = new JogView { DataContext = _jog };
        var window = new Window { Content = view, Width = 400, Height = 400 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var button = view.GetLogicalDescendants().OfType<JogButton>().Distinct().First();
        var inside = button.GetVisualDescendants().OfType<TextBlock>().First();

        JogPanelInput.KeepsItsOwnKeyboard(button).Should().BeFalse(
            "clicking a jog button must arm keyboard jogging too");
        JogPanelInput.KeepsItsOwnKeyboard(inside).Should().BeFalse(
            "the press lands on a template child, so the walk has to reach the button");
        JogPanelInput.KeepsItsOwnKeyboard(null).Should().BeFalse();
    }

    /// <summary>
    /// The whole point of the focus model: with the panel focused the arrow keys jog, and no
    /// ancestor above it may block that — the panel lives in a ScrollViewer, which would
    /// otherwise look like a control that owns the arrow keys.
    /// </summary>
    [AvaloniaFact]
    public void PanelOwnsTheKeyboard_WhileItIsFocused_EvenInsideAScrollViewer()
    {
        var view = new JogView { DataContext = _jog };
        var window = new Window { Content = new ScrollViewer { Content = view } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        JogPanelInput.PanelOwnsTheKeyboard(view).Should().BeFalse("the panel is not focused yet");

        view.Focus();
        Dispatcher.UIThread.RunJobs();

        view.IsFocused.Should().BeTrue();
        JogPanelInput.PanelOwnsTheKeyboard(view).Should().BeTrue(
            "the arrows must jog while the panel has the keyboard");
    }

    /// <summary>A control inside the panel that needs the keys keeps them (the step selector).</summary>
    [AvaloniaFact]
    public void PanelOwnsTheKeyboard_IsFalse_WhileItsOwnComboBoxHasFocus()
    {
        var view = new JogView { DataContext = _jog };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var combo = view.GetLogicalDescendants().OfType<ComboBox>().Single();
        combo.Focus();
        Dispatcher.UIThread.RunJobs();

        JogPanelInput.PanelOwnsTheKeyboard(view).Should().BeFalse(
            "the step selector must keep the arrow keys while it is being used");
    }

    public void Dispose() => _services.Dispose();
}
