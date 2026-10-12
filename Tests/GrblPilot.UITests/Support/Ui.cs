/*
 * Ui.cs - part of GrblPilot UI tests
 *
 * In-process UI harness: query and drive the real WPF window by AutomationId.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows;
using System.Windows.Automation;using System.Windows.Automation.Peers;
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
/// Measured facts this class is built on:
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

    /// <summary>
    /// Every descendant of the given type in every open tree — the window plus any popup (an open
    /// submenu, a drop-down). Used by the surface audit, which has to see what the operator can reach,
    /// not only what is in the window's own tree.
    /// </summary>
    public IEnumerable<T> FindAllAnywhere<T>() where T : DependencyObject =>
        Roots().SelectMany(Descendants).OfType<T>();

    /// <summary>
    /// The roots of every open popup (an open submenu, a drop-down) — everything the window is not.
    /// The surface audit walks these separately, because a popup is not part of the window's tree.
    /// </summary>
    public IEnumerable<DependencyObject> PopupRoots => Roots().Skip(1);

    /// <summary>
    /// The first element with the given <c>AutomationId</c>, or <c>null</c>.
    /// </summary>
    /// <remarks>
    /// The search covers the window <b>and every other presentation source</b>, because an open
    /// submenu, a combo box drop-down and a tooltip live in their own popup visual tree. Without that,
    /// a scenario could not reach a menu item the operator just opened (measured: the File menu's items
    /// are nowhere in the window's tree).
    /// </remarks>
    public DependencyObject? Find(string automationId)
    {
        foreach (DependencyObject root in Roots())
        {
            DependencyObject? found = Descendants(root)
                .FirstOrDefault(element => AutomationProperties.GetAutomationId(element) == automationId);

            if (found is not null)
                return found;
        }

        return null;
    }

    /// <summary>
    /// The element with the given <c>AutomationId</c>. Throws when it is not there, because a silent
    /// miss turns into a test that asserts nothing.
    /// </summary>
    public T Require<T>(string automationId) where T : DependencyObject =>
        Find(automationId) as T
        ?? throw new InvalidOperationException(
            $"No {typeof(T).Name} with AutomationId '{automationId}' is in the visual tree. " +
            "The id may be missing, the tab holding it may not be selected, or the " +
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

        // A menu item that owns a submenu is a disclosure, not a command: UIA gives it the
        // ExpandCollapse pattern and no Invoke at all (measured). Pressing it toggles the submenu, which
        // is why this toggles too — leaving every menu open would litter the screen with popups and
        // highlight the last item (which then shows up in the captured frame).
        if (peer?.GetPattern(PatternInterface.ExpandCollapse) is IExpandCollapseProvider expand)
        {
            if (expand.ExpandCollapseState == ExpandCollapseState.Expanded)
                expand.Collapse();
            else
                expand.Expand();
            Pump();
            return;
        }

        // A radio button is a *selection*: UIA offers SelectionItem and neither Invoke nor Toggle
        // (measured). A real click selects it and raises Click, so this selects and runs the command —
        // the same reasoning as the toggle case above.
        if (peer?.GetPattern(PatternInterface.SelectionItem) is ISelectionItemProvider selection
            && element is ButtonBase radio)
        {
            selection.Select();

            if (radio.Command?.CanExecute(radio.CommandParameter) == true)
                radio.Command.Execute(radio.CommandParameter);

            Pump();
            return;
        }

        throw new InvalidOperationException(
            $"'{automationId}' ({element.GetType().Name}) exposes no Invoke, Toggle, ExpandCollapse or " +
            "SelectionItem pattern, so it cannot be clicked. Either the wiring is missing or a plain event " +
            "handler stands where a command should be (that is exactly the class of defect this harness " +
            "to catch).");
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

    /// <summary>
    /// Selects a tab the caller already holds. Used by the surface audit, which walks the strip's items
    /// rather than naming them: it has to click every tab there is, including ones added later.
    /// </summary>
    public void SelectTab(TabItem tab)
    {
        ArgumentNullException.ThrowIfNull(tab);

        var selection = PeerOf(tab)?.GetPattern(PatternInterface.SelectionItem)
                        as ISelectionItemProvider;

        if (selection is not null)
            selection.Select();
        else
            tab.IsSelected = true;

        Pump();
    }

    /// <summary>
    /// Raises a key press on the element: no focus, no injected input.
    /// </summary>
    /// <remarks>
    /// Both the tunnelling preview and the bubbling key event are raised, in that order, the way a real
    /// keyboard press reaches a control. Raising only <c>KeyDown</c> silently skipped handlers attached
    /// to <c>PreviewKeyDown</c> — measured with the MDI box's Up/Tab handling
    /// (<see cref="GrblPilot.App.Controls.MdiInput"/>), which does nothing until the preview event
    /// arrives.
    /// </remarks>
    public void Key(string automationId, Key key)
    {
        UIElement element = Require<UIElement>(automationId);
        PresentationSource source = PresentationSource.FromVisual(element)
            ?? throw new InvalidOperationException($"'{automationId}' is not attached to a presentation source.");

        var preview = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
        };

        element.RaiseEvent(preview);

        if (!preview.Handled)
        {
            element.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key)
            {
                RoutedEvent = Keyboard.KeyDownEvent,
            });
        }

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
    /// returns. <paramref name="inspect"/> runs while the dialog is still open, which is the only window
    /// in which its own controls can be driven.
    /// <para>
    /// The waiter re-posts itself until a dialog appears, because some paths open one only after more
    /// work: a menu item has to be opened first, and that pumps the dispatcher — a one-shot close would
    /// fire before there was anything to close and leave the modal dialog waiting forever.
    /// </para>
    /// </remarks>
    public Window? RunModal(Action open, Action<Window>? inspect = null)
    {
        ArgumentNullException.ThrowIfNull(open);

        Window? dialog = null;
        DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);

        Action waiter = null!;
        waiter = () =>
        {
            dialog = Application.Current?.Windows.OfType<Window>()
                .LastOrDefault(candidate => !ReferenceEquals(candidate, _window));

            if (dialog is null)
            {
                if (DateTime.UtcNow < deadline)
                    _window.Dispatcher.BeginInvoke(DispatcherPriority.Background, waiter);

                return;
            }

            inspect?.Invoke(dialog);
            dialog.Close();
        };

        _window.Dispatcher.BeginInvoke(DispatcherPriority.Background, waiter);
        open();
        Pump();
        return dialog;
    }

    /// <summary>
    /// Answers a modal dialog the <b>application</b> raises by itself (a manual tool change, say) while
    /// running <paramref name="trigger"/>.
    /// </summary>
    /// <remarks>
    /// A pumping wait cannot be used around this: the app pushes the dialog's frame from inside a queued
    /// operation, so any frame the test has already pushed — <see cref="Pump"/>, and even
    /// <see cref="Invoke"/>'s trailing pump — ends up <b>outside</b> the dialog's frame and never
    /// finishes while the dialog is open (measured: the scenario thread sat in <c>Dispatcher.Invoke</c>
    /// for ever). So the trigger runs <em>inside</em> this bare frame and the answer is queued like
    /// <see cref="RunModal"/>'s waiter: the dialog's own loop dispatches it, and it is what ends the wait.
    /// </remarks>
    /// <param name="trigger">
    /// Starts the work that leads to the dialog. It must not pump — pass a command
    /// (<c>viewModel.SomeCommand.Execute(null)</c>): the button's own wiring is fixed by the surface audit.
    /// </param>
    /// <param name="answer">
    /// Runs on the UI thread while the dialog is open, which is the only window in which it can be looked
    /// at and answered. Inside it a pumping helper is safe — its frame nests <b>inside</b> the dialog's
    /// loop (<see cref="Capture"/> pumps, and works).
    /// </param>
    /// <param name="within">How long to wait for the dialog to appear.</param>
    /// <returns>The dialog that was answered, or null when none appeared in time.</returns>
    public Window? RunRaisedModal(Action trigger, Action<Window> answer, TimeSpan? within = null)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        ArgumentNullException.ThrowIfNull(answer);

        DateTime deadline = DateTime.UtcNow + (within ?? TimeSpan.FromSeconds(10));
        var frame = new DispatcherFrame();
        Window? dialog = null;

        Action waiter = null!;
        waiter = () =>
        {
            dialog = Application.Current?.Windows.OfType<Window>()
                .LastOrDefault(candidate => !ReferenceEquals(candidate, _window));

            if (dialog is null)
            {
                if (DateTime.UtcNow < deadline)
                    _window.Dispatcher.BeginInvoke(DispatcherPriority.Background, waiter);
                else
                    frame.Continue = false;

                return;
            }

            answer(dialog);
            frame.Continue = false;
        };

        _window.Dispatcher.BeginInvoke(DispatcherPriority.Background, waiter);
        _window.Dispatcher.BeginInvoke(DispatcherPriority.Normal, trigger);
        Dispatcher.PushFrame(frame);

        return dialog;
    }

    /// <summary>Whether the control is laid out with a real size — "not a blank panel".</summary>
    /// <remarks>
    /// Visibility and a real size are the whole test. The peer's <c>IsOffscreen</c> flag is deliberately
    /// <b>not</b> consulted: it reports true for a perfectly laid-out control inside an open popup (a
    /// submenu, a combo drop-down) because that popup lives in its own <c>HwndSource</c> — measured, an
    /// opened menu item with <c>W=101, H=33, IsVisible=True</c> still reports offscreen. The window is
    /// shown for real but never activated, which is what keeps the operator's focus untouched; the
    /// layout facts are the witness, not a UIA hint that only holds for the foreground window.
    /// </remarks>
    public bool IsVisibleAndSized(string automationId)
    {
        DependencyObject element = Require<DependencyObject>(automationId);
        if (element is not FrameworkElement framework || !framework.IsVisible)
            return false;

        return framework.ActualWidth > 0 && framework.ActualHeight > 0;
    }

    /// <summary>
    /// The measured facts behind <see cref="IsVisibleAndSized"/>, for a failure message. Assertions
    /// should say <b>which</b> of visibility, size or the peer's off-screen flag failed — guessing
    /// between them costs a test run each time.
    /// </summary>
    public string Describe(string automationId)
    {
        DependencyObject? element = Find(automationId);
        if (element is null)
            return $"'{automationId}': not in the tree";

        if (element is not FrameworkElement framework)
            return $"'{automationId}' ({element.GetType().Name}): not a FrameworkElement";

        string? offscreen = (element as UIElement) is { } ui
            ? PeerOf(ui)?.IsOffscreen().ToString() ?? "no peer"
            : "not a UIElement";

        return $"'{automationId}' ({element.GetType().Name}): IsVisible={framework.IsVisible}, " +
               $"W={framework.ActualWidth:F0}, H={framework.ActualHeight:F0}, " +
               $"IsEnabled={framework.IsEnabled}, offscreen={offscreen}";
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
    /// <remarks>
    /// It also asks WPF to re-query every command (<c>CommandManager.InvalidateRequerySuggested</c>).
    /// WPF does that on user input, and the harness drives the tree without any — so a button whose
    /// command became executable stays disabled until something else moves the mouse (measured: the
    /// cycle-start button after a controller reset, where the gate's value and the command's
    /// <c>CanExecute</c> were both true while the button still measured disabled).
    /// </remarks>
    public void Pump()
    {
        _window.Dispatcher.Invoke(CommandManager.InvalidateRequerySuggested, DispatcherPriority.Background);
        _window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
    }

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
    /// <remarks>
    /// The bitmap is sized to the <b>content</b> but the <b>window</b> is what gets rendered:
    /// <c>Window.ActualHeight</c> includes the frame and title bar, which <c>RenderTargetBitmap</c> does
    /// not draw, so the frame's height came out as an untouched band along the bottom (measured: 38
    /// transparent rows, which a viewer shows as white and reads as an empty strip). Rendering the
    /// content instead is no better — the root panel has no background of its own, so the menu strip
    /// vanished. Popups (an open submenu, a drop-down) cannot appear in any
    /// <c>RenderTargetBitmap</c> of the window: they live in their own <c>HwndSource</c>.
    /// </remarks>
    public void Capture(string path)
    {
        Pump();
        FrameworkElement content = _window.Content as FrameworkElement ?? _window;

        int width = (int)Math.Ceiling(content.ActualWidth);
        int height = (int)Math.Ceiling(content.ActualHeight);
        if (width <= 0 || height <= 0)
            throw new InvalidOperationException($"The window has no size ({width}x{height}); it was not shown.");

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(_window);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using FileStream stream = File.Create(path);
        encoder.Save(stream);
    }

    /// <summary>
    /// Saves one control's pixels. Used when a claim is about a *part* of the window — the colours of
    /// the program listing, say — so the picture that is looked at is the control itself instead of a
    /// crop of the whole frame (which means guessing where the control sits).
    /// </summary>
    /// <remarks>
    /// A control with a transparent background comes out transparent, and a viewer shows that as white
    /// (measured on the program listing). Read the colours, not the background, in such a PNG.
    /// <para>
    /// The element is copied out through a <see cref="VisualBrush"/>, <b>not</b> rendered directly:
    /// both <c>RenderTargetBitmap.Render(visual)</c> and the brush work in the visual's <b>parent</b>
    /// coordinates, so an element that sits away from its parent's origin is shifted by that offset and
    /// a bitmap of its own size comes back empty. Measured on the THC panel of the shell (311x133,
    /// <c>iss-0031</c>): the direct render left a 290-byte single-colour PNG that a person could not
    /// judge, which is worse than no picture at all — it reads as "the panel is blank". Putting the
    /// brush's viewbox on the element's rectangle <b>including</b> its offset, and filling the bitmap
    /// with it, takes the offset out. Measured side by side on a 200x130 control at (200,180) — opaque
    /// pixels out of 31200: direct render 0 · viewbox at the origin 0 · viewbox at the offset 31196 ·
    /// cropping a render of the whole window 31200.
    /// </para>
    /// </remarks>
    public void CaptureElement(string automationId, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(automationId);
        Pump();

        var element = Require<FrameworkElement>(automationId);
        int width = (int)Math.Ceiling(element.ActualWidth);
        int height = (int)Math.Ceiling(element.ActualHeight);

        if (width <= 0 || height <= 0)
            throw new InvalidOperationException(
                $"'{automationId}' has no size ({width}x{height}); it is not laid out, or not visible " +
                "(a collapsed control is 0x0 — show it before capturing it)");

        // Where the element sits in its parent; the render has to be moved back by exactly this much.
        Vector offset = VisualTreeHelper.GetOffset(element);

        var drawing = new DrawingVisual();
        using (DrawingContext dc = drawing.RenderOpen())
        {
            dc.DrawRectangle(new VisualBrush(element)
            {
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(offset.X, offset.Y, width, height),
                Stretch = Stretch.Fill,
                AlignmentX = AlignmentX.Left,
                AlignmentY = AlignmentY.Top,
            }, null, new Rect(0, 0, width, height));
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using FileStream stream = File.Create(path);
        encoder.Save(stream);
    }

    // ── Helpers ─────────────────────────────────────────────

    /// <summary>
    /// The window first, then every other presentation source (open popups: submenus, combo box
    /// drop-downs, tooltips).
    /// </summary>
    private IEnumerable<DependencyObject> Roots()
    {
        yield return _window;

        foreach (PresentationSource source in PresentationSource.CurrentSources)
        {
            if (source.RootVisual is DependencyObject root && !ReferenceEquals(root, _window))
                yield return root;
        }
    }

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
