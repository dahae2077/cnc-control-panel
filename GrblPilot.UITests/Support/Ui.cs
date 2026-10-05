/*
 * Ui.cs - part of GrblPilot UI tests
 *
 * In-process UI harness: query and drive the real WPF window by AutomationId.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GrblPilot.UITests.Support;

/// <summary>
/// Drives the real window through WPF's own UI Automation providers, looked up by
/// <see cref="AutomationProperties.AutomationId"/> — no coordinates, no injected input, no focus.
/// </summary>
/// <remarks>
/// Measured facts this class is built on (docs/wpf-migration-design.md §6.2-§6.3):
/// <list type="bullet">
/// <item>A shown, inactive window (<c>ShowActivated=false</c>) renders real pixels, so
/// <see cref="Capture"/> sees what the user would see.</item>
/// <item><see cref="Pump"/> must flush down to <see cref="DispatcherPriority.Background"/>: peer
/// patterns post their work at <c>Input</c> priority, which a <c>Loaded</c>-level pump leaves
/// queued (measured: <c>invoked=0</c> vs <c>invoked=1</c>).</item>
/// <item>Concrete peer types are never cast: a <c>TabItem</c>'s own peer is a
/// <c>TabItemWrapperAutomationPeer</c> with no <c>SelectionItem</c> pattern. Only provider
/// interfaces are used.</item>
/// <item>Synthesised mouse events are not used at all: the control reads the device's button state,
/// so they neither press nor click — and they activate the window (measured).</item>
/// </list>
/// </remarks>
public sealed class Ui
{
    public Ui(Window window)
    {
        _window = window;
    }

    private readonly Window _window;

    /// <summary>The window under test.</summary>
    public Window Window => _window;

    // ── Lookup ──────────────────────────────────────────────

    /// <summary>Every descendant of the given type, in visual-tree order.</summary>
    public IEnumerable<T> FindAll<T>() where T : DependencyObject => Descendants(_window).OfType<T>();

    /// <summary>The first descendant with the given <c>AutomationId</c>, or <c>null</c>.</summary>
    public DependencyObject? Find(string automationId) => Descendants(_window)
        .FirstOrDefault(element => AutomationProperties.GetAutomationId(element) == automationId);

    /// <summary>
    /// The element with the given <c>AutomationId</c>. Throws when it is not there, because a silent
    /// miss turns into a test that asserts nothing.
    /// </summary>
    public T Require<T>(string automationId) where T : DependencyObject =>
        Find(automationId) as T
        ?? throw new InvalidOperationException(
            $"No {typeof(T).Name} with AutomationId '{automationId}' is in the visual tree. " +
            "The id may be missing (design §6.8), the tab holding it may not be selected, or the " +
            "control may not be realized yet.");

    // ── Interaction ─────────────────────────────────────────

    /// <summary>
    /// Clicks a button, menu item, toggle button or anything else the user can press.
    /// </summary>
    /// <remarks>
    /// WPF exposes a press two ways: <see cref="IInvokeProvider"/> for buttons and menu items, and
    /// <see cref="IToggleProvider"/> for toggle buttons — a <c>ToggleButton</c> has no Invoke pattern at
    /// all (measured), so a harness that only knows Invoke cannot click the quick tabs.
    /// </remarks>
    public void Invoke(string automationId)
    {
        UIElement element = Require<UIElement>(automationId);
        AutomationPeer? peer = PeerOf(element);

        if (peer?.GetPattern(PatternInterface.Invoke) is IInvokeProvider invoke)
        {
            invoke.Invoke();
            Pump();
            return;
        }

        if (peer?.GetPattern(PatternInterface.Toggle) is IToggleProvider toggle)
        {
            toggle.Toggle();

            // UIA's Toggle pattern only flips IsChecked. In this app a toggle button's command hangs
            // off Click, which only a real press raises — ButtonBase.OnClick runs both, so the harness
            // runs both too, or it would test a state change nobody asked for.
            if (element is ButtonBase button && button.Command?.CanExecute(button.CommandParameter) == true)
                button.Command.Execute(button.CommandParameter);

            Pump();
            return;
        }

        throw new InvalidOperationException(
            $"'{automationId}' ({element.GetType().Name}) exposes neither an Invoke nor a Toggle pattern, " +
            "so it cannot be clicked. Either the wiring is missing or a plain event handler stands where a " +
            "command should be (that is exactly the class of defect this harness exists to catch).");
    }

    /// <summary>Types <paramref name="text"/> into an input control through the Value pattern.</summary>
    public void SetValue(string automationId, string text)
    {
        UIElement element = Require<UIElement>(automationId);
        var value = PeerOf(element)?.GetPattern(PatternInterface.Value) as IValueProvider
            ?? throw new InvalidOperationException(
                $"'{automationId}' ({element.GetType().Name}) exposes no Value pattern.");

        value.SetValue(text);
        Pump();
    }

    /// <summary>Selects a check box or toggle button; leaves it alone when it is already there.</summary>
    public void SetChecked(string automationId, bool isChecked)
    {
        UIElement element = Require<UIElement>(automationId);
        var toggle = PeerOf(element)?.GetPattern(PatternInterface.Toggle) as IToggleProvider
            ?? throw new InvalidOperationException(
                $"'{automationId}' ({element.GetType().Name}) exposes no Toggle pattern.");

        if (toggle.ToggleState != (isChecked ? ToggleState.On : ToggleState.Off))
            toggle.Toggle();

        Pump();
    }

    /// <summary>
    /// Selects a tab by its <c>AutomationId</c>. The item peer is taken from the control's own peer
    /// because a <c>TabItem</c>'s own peer carries no <c>SelectionItem</c> pattern (measured); when
    /// that route is unavailable the control's <c>IsSelected</c> is used, which drives the same
    /// binding.
    /// </summary>
    public void SelectTab(string tabAutomationId)
    {
        TabItem tab = Require<TabItem>(tabAutomationId);
        TabControl? tabs = tab.Parent as TabControl ?? FindAncestor<TabControl>(tab);

        var selection = ItemPeer(tabs, tabAutomationId)?.GetPattern(PatternInterface.SelectionItem)
                        as ISelectionItemProvider;

        if (selection is not null)
            selection.Select();
        else
            tab.IsSelected = true;

        Pump();
    }

    /// <summary>Raises a key-down event on the element: no focus, no injected input.</summary>
    public void Key(string automationId, Key key)
    {
        UIElement element = Require<UIElement>(automationId);
        PresentationSource source = PresentationSource.FromVisual(element)
            ?? throw new InvalidOperationException($"'{automationId}' is not attached to a presentation source.");

        element.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key)
        {
            RoutedEvent = Keyboard.KeyDownEvent,
        });
        Pump();
    }

    // ── Observation ─────────────────────────────────────────

    /// <summary>Text the control shows to the user (the peer's name).</summary>
    public string? Text(string automationId)
    {
        DependencyObject element = Require<DependencyObject>(automationId);
        return (element as UIElement) is { } ui
            ? PeerOf(ui)?.GetName() ?? (element as TextBlock)?.Text
            : (element as TextBlock)?.Text;
    }

    /// <summary>
    /// Runs <paramref name="open"/> — which shows a modal dialog — and returns the dialog that
    /// appeared, already closed.
    /// </summary>
    /// <remarks>
    /// A modal <c>ShowDialog()</c> pumps the dispatcher while it waits, so the close is queued
    /// <b>before</b> the command runs: the dialog opens, the queued action closes it, and the command
    /// returns. <paramref name="inspect"/> runs while the dialog is still open, which is the only
    /// window in which its own controls can be driven.
    /// </remarks>
    public Window? RunModal(Action open, Action<Window>? inspect = null)
    {
        ArgumentNullException.ThrowIfNull(open);

        Window? dialog = null;
        _window.Dispatcher.BeginInvoke(new Action(() =>
        {
            dialog = Application.Current?.Windows.OfType<Window>()
                .LastOrDefault(candidate => !ReferenceEquals(candidate, _window));

            if (dialog is null)
                return;

            inspect?.Invoke(dialog);
            dialog.Close();
        }));

        open();
        Pump();
        return dialog;
    }

    /// <summary>Whether the control is laid out with a real size — "not a blank panel".</summary>
    public bool IsVisibleAndSized(string automationId)
    {
        DependencyObject element = Require<DependencyObject>(automationId);
        if (element is not FrameworkElement framework || !framework.IsVisible)
            return false;

        bool onScreen = (element as UIElement) is not { } ui || PeerOf(ui)?.IsOffscreen() != true;
        return onScreen && framework.ActualWidth > 0 && framework.ActualHeight > 0;
    }

    /// <summary>
    /// The view a dialog shows, whichever way it is hosted: a view that is itself a
    /// <see cref="Window"/> (About, the error reference) <b>is</b> the dialog, while a panel view
    /// (connection bar, language, stepper wizard) sits in the dialog's <see cref="Window.Content"/>.
    /// Asserting on the view instead of on <c>Content</c> keeps the scenario about what the user sees.
    /// </summary>
    public static T RequireView<T>(Window dialog) where T : UIElement =>
        dialog as T
        ?? dialog.Content as T
        ?? throw new InvalidOperationException(
            $"Dialog '{dialog.Title}' does not show a {typeof(T).Name} " +
            $"(window={dialog.GetType().Name}, content={dialog.Content?.GetType().Name ?? "null"}).");

    // ── Pumping ─────────────────────────────────────────────

    /// <summary>
    /// Flushes the dispatcher down to <see cref="DispatcherPriority.Background"/> so peer patterns,
    /// bindings and layout all settle. Stopping at <c>Loaded</c> is not enough (see the class
    /// remarks).
    /// </summary>
    public void Pump() => _window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);

    /// <summary>Pumps until <paramref name="condition"/> holds, or returns false on timeout.</summary>
    public bool WaitFor(Func<bool> condition, TimeSpan timeout)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            Pump();
            if (condition())
                return true;

            Thread.Sleep(20);
        }

        Pump();
        return condition();
    }

    /// <summary>Pumps for <paramref name="duration"/> with no condition to wait for.</summary>
    public void PumpFor(TimeSpan duration)
    {
        DateTime deadline = DateTime.UtcNow + duration;
        while (DateTime.UtcNow < deadline)
        {
            Pump();
            Thread.Sleep(20);
        }
    }

    // ── Pixels ──────────────────────────────────────────────

    /// <summary>Saves the window's pixels as a PNG artifact (the <c>screen.png</c> of the bundle).</summary>
    public void Capture(string path)
    {
        Pump();
        Window window = _window;

        int width = (int)Math.Ceiling(window.ActualWidth);
        int height = (int)Math.Ceiling(window.ActualHeight);
        if (width <= 0 || height <= 0)
            throw new InvalidOperationException($"The window has no size ({width}x{height}); it was not shown.");

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using FileStream stream = File.Create(path);
        encoder.Save(stream);
    }

    // ── Helpers ─────────────────────────────────────────────

    /// <summary>Peer object for an element; the entry point of every interaction above.</summary>
    public static AutomationPeer? PeerOf(UIElement element) =>
        UIElementAutomationPeer.CreatePeerForElement(element);

    /// <summary>
    /// Descendants of a container, by type — for the parts a control builds itself (the ScrollViewer
    /// inside a <c>ListBox</c>, for example, which carries no id of its own).
    /// </summary>
    public static IEnumerable<T> DescendantsOf<T>(DependencyObject root) where T : DependencyObject =>
        Descendants(root).OfType<T>();

    private static AutomationPeer? ItemPeer(TabControl? tabs, string automationId)
    {
        if (tabs is null)
            return null;

        return PeerOf(tabs)?.GetChildren()
            ?.FirstOrDefault(child => child.GetAutomationId() == automationId);
    }

    private static T? FindAncestor<T>(DependencyObject element) where T : DependencyObject
    {
        for (DependencyObject? current = element;
             current is not null;
             current = VisualTreeHelper.GetParent(current))
        {
            if (current is T match)
                return match;
        }

        return null;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            yield return child;

            foreach (DependencyObject grandChild in Descendants(child))
                yield return grandChild;
        }
    }
}
