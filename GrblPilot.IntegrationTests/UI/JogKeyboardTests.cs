using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using GrblPilot.Avalonia.App.Controls;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// The keyboard half of jogging: which key runs which command, and — more importantly — when
/// the keys must do nothing at all. A stolen arrow key would move a real machine instead of a
/// text cursor, so the guard is pinned here rather than by driving input events.
/// </summary>
public class JogKeyboardTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly JogViewModel _jog;

    public JogKeyboardTests()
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
        JogKeyboard.CommandForKey(_jog, Key.Left).Should().BeSameAs(_jog.JogXMinusCommand);
        JogKeyboard.CommandForKey(_jog, Key.Right).Should().BeSameAs(_jog.JogXPlusCommand);
        JogKeyboard.CommandForKey(_jog, Key.Down).Should().BeSameAs(_jog.JogYMinusCommand);
        JogKeyboard.CommandForKey(_jog, Key.Up).Should().BeSameAs(_jog.JogYPlusCommand);
        JogKeyboard.CommandForKey(_jog, Key.PageDown).Should().BeSameAs(_jog.JogZMinusCommand);
        JogKeyboard.CommandForKey(_jog, Key.PageUp).Should().BeSameAs(_jog.JogZPlusCommand);
    }

    [AvaloniaFact]
    public void CommandForKey_IsNull_ForTheOtherKeys()
    {
        JogKeyboard.CommandForKey(_jog, Key.A).Should().BeNull();
        JogKeyboard.CommandForKey(_jog, Key.Space).Should().BeNull();
        JogKeyboard.CommandForKey(_jog, Key.End).Should().BeNull();
    }

    /// <summary>
    /// Nothing focused (the usual state) is what lets the arrow keys jog: the event reaches
    /// the window itself.
    /// </summary>
    [AvaloniaFact]
    public void FocusedControlOwnsArrowKeys_IsFalse_WhenNothingIsFocused()
    {
        JogKeyboard.FocusedControlOwnsArrowKeys(null).Should().BeFalse();
    }

    [AvaloniaFact]
    public void FocusedControlOwnsArrowKeys_IsFalse_ForAControlThatIgnoresThem()
    {
        var text = new TextBlock();

        JogKeyboard.FocusedControlOwnsArrowKeys(text).Should().BeFalse(
            "a label does not consume the arrow keys, so jogging may have them");
    }

    [AvaloniaTheory]
    [InlineData(typeof(TextBox))]          // typing a program
    [InlineData(typeof(NumericUpDown))]    // editing a dimension
    [InlineData(typeof(ComboBox))]         // picking an entry
    [InlineData(typeof(DataGrid))]         // walking the program listing
    [InlineData(typeof(ListBox))]
    [InlineData(typeof(TreeView))]
    [InlineData(typeof(Slider))]           // moving an override
    [InlineData(typeof(ScrollViewer))]
    public void FocusedControlOwnsArrowKeys_IsTrue_ForControlsThatUseTheKeys(Type controlType)
    {
        var control = (Control)Activator.CreateInstance(controlType)!;

        JogKeyboard.FocusedControlOwnsArrowKeys(control).Should().BeTrue(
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

        JogKeyboard.FocusedControlOwnsArrowKeys(inner).Should().BeTrue(
            "the focus can sit on a child of the control that owns the keys");
    }

    public void Dispose() => _services.Dispose();
}
