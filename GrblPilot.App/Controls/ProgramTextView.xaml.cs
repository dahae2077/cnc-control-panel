/*
 * ProgramTextView.xaml.cs - part of ioSender App (WPF)
 *
 * A view of a program's lines: the line the machine is on is highlighted and, while following, brought
 * into view; the line the operator picks comes back out. View-only concerns (auto-scroll and caret
 * tracking), so they live in the control's own code-behind — the views that use it stay free of them.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GrblPilot.UI.Controls;

namespace GrblPilot.App.Controls;

/// <summary>
/// A program's lines as text: it shows the line the machine is on and follows it while the job runs,
/// and it says which line the operator picked.
/// </summary>
/// <remarks>
/// The line is one value in both directions — the machine moves it, the operator clicking a line moves
/// it — which is what lets two of these (a script and the program it describes) be kept in step by
/// whoever owns them. The <b>scrolling</b> is the part that is gated: the follow lets go as soon as the
/// operator touches the pane, so reading ahead is not interrupted, and cycle start arms it again
/// (<see cref="LineFollowController"/>).
/// </remarks>
public partial class ProgramTextView : UserControl
{
    /// <summary>The follow rule, shared with the main screen's listing.</summary>
    private readonly LineFollowController _follow = new();

    private readonly DragScrollHelper _dragScroll;

    /// <summary>True while this control is the one moving the selection, so it is not read back as a pick.</summary>
    private bool _settingLine;

    public ProgramTextView()
    {
        InitializeComponent();

        Body.SelectionChanged += OnSelectionChanged;

        // The operator taking hold — a click to place the caret, the wheel, a scrollbar drag or a key —
        // is what stops the follow. The scroll offset alone cannot tell their move apart from ours.
        Body.AddHandler(PreviewMouseDownEvent, new MouseButtonEventHandler(OnOperatorTookHold));
        Body.AddHandler(PreviewMouseWheelEvent, new MouseWheelEventHandler(OnOperatorTookHold));
        Body.AddHandler(PreviewKeyDownEvent, new KeyEventHandler(OnOperatorKey));

        _dragScroll = new DragScrollHelper(
            Body,
            isEnabled: () => IsReadOnly,
            getHorizontalOffset: () => Body.HorizontalOffset,
            getVerticalOffset: () => Body.VerticalOffset,
            setHorizontalOffset: offset => Body.ScrollToHorizontalOffset(offset),
            setVerticalOffset: offset => Body.ScrollToVerticalOffset(offset),
            onUserTookHold: () => _follow.OperatorTookHold(),
            updateIdleCursor: UpdateReadOnlyCursor);

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>
    /// Hands the page's automation id down to the text box: the pane <b>is</b> a text box, so a
    /// scenario (and a screen reader) should reach the text itself, not the wrapper around it — and the
    /// surface audit needs the element the operator actually types into to be the one carrying the id.
    /// </summary>
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateReadOnlyCursor();

        string id = AutomationProperties.GetAutomationId(this);

        if (id.Length == 0)
            return;

        AutomationProperties.SetAutomationId(this, string.Empty);
        AutomationProperties.SetAutomationId(Body, id);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => _dragScroll.Cancel();

    // ── What the pane shows ─────────────────────────────

    /// <summary>The text, two-way: what the control shows, and what the operator typed into it.</summary>
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(ProgramTextView),
        new FrameworkPropertyMetadata(string.Empty,
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnTextChanged));

    /// <summary>Whether the operator may type into the pane (the script) or only read it (the GCode).</summary>
    public static readonly DependencyProperty IsReadOnlyProperty = DependencyProperty.Register(
        nameof(IsReadOnly), typeof(bool), typeof(ProgramTextView), new PropertyMetadata(false, OnIsReadOnlyChanged));

    /// <summary>
    /// The line shown as the current one, counted from one (0 when there is none). The machine's line is
    /// put here to highlight progress; the operator picking a line puts it here too.
    /// </summary>
    public static readonly DependencyProperty LineProperty = DependencyProperty.Register(
        nameof(Line), typeof(int), typeof(ProgramTextView),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnLineChanged));

    /// <summary>
    /// How many lines the highlight covers from <see cref="Line"/> — one for a plain line, or the whole
    /// block a script step expands into. Selecting the block is what makes a click on one line of the
    /// script show the several lines of program it stands for.
    /// </summary>
    public static readonly DependencyProperty HighlightLinesProperty = DependencyProperty.Register(
        nameof(HighlightLines), typeof(int), typeof(ProgramTextView),
        new PropertyMetadata(1, OnHighlightLinesChanged));

    /// <summary>Whether the job is running — what arms the follow, and what lets it go when it stops.</summary>
    public static readonly DependencyProperty IsRunningProperty = DependencyProperty.Register(
        nameof(IsRunning), typeof(bool), typeof(ProgramTextView),
        new PropertyMetadata(false, OnIsRunningChanged));

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public bool IsReadOnly
    {
        get => (bool)GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    public int Line
    {
        get => (int)GetValue(LineProperty);
        set => SetValue(LineProperty, value);
    }

    public int HighlightLines
    {
        get => (int)GetValue(HighlightLinesProperty);
        set => SetValue(HighlightLinesProperty, value);
    }

    public bool IsRunning
    {
        get => (bool)GetValue(IsRunningProperty);
        set => SetValue(IsRunningProperty, value);
    }

    // ── Showing the line ────────────────────────────────

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((ProgramTextView)d)._follow.ProgramChanged();

    private static void OnIsReadOnlyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var pane = (ProgramTextView)d;
        pane._dragScroll.Cancel();
        pane.UpdateReadOnlyCursor();
    }

    private static void OnLineChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((ProgramTextView)d).ShowLine((int)e.NewValue);

    private static void OnHighlightLinesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((ProgramTextView)d).ShowLine(((ProgramTextView)d).Line);

    private static void OnIsRunningChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var pane = (ProgramTextView)d;

        pane._follow.RunningChanged((bool)e.NewValue);

        // Cycle start asks for the line the job is on to be brought back into view.
        if (pane._follow.IsFollowing)
            pane.ShowLine(pane.Line);
    }

    /// <summary>
    /// Highlights <see cref="Line"/> — and the <see cref="HighlightLines"/> lines from it — and, when
    /// the follow is live, brings them into view. A line the pane cannot reach yet (the text has not
    /// been laid out) is left until it changes again.
    /// </summary>
    private void ShowLine(int line)
    {
        if (line <= 0 || line > Body.LineCount)
            return;

        int index = line - 1;
        int start = Body.GetCharacterIndexFromLineIndex(index);

        if (start < 0)
            return;

        int last = Math.Min(index + Math.Max(1, HighlightLines) - 1, Body.LineCount - 1);
        int end = Body.GetCharacterIndexFromLineIndex(last) + Body.GetLineLength(last);

        // The length of a line counts its break on this layout, which would drag the highlight onto the
        // start of the line below: the block ends at the last character of its last line.
        while (end > start && (Body.Text[end - 1] == '\r' || Body.Text[end - 1] == '\n'))
            end--;

        _settingLine = true;

        try
        {
            Body.Select(start, Math.Max(0, end - start));

            if (_follow.LineToFollow(line) is int target)
                Body.ScrollToLine(target - 1);
        }
        finally
        {
            _settingLine = false;
        }
    }

    // ── The operator picking a line ─────────────────────

    /// <summary>The caret moved: that is the line the operator is on, so it goes back out as the pick.</summary>
    private void OnSelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_settingLine)
            return;

        int index = Body.GetLineIndexFromCharacterIndex(Body.CaretIndex);

        if (index >= 0)
            Line = index + 1;
    }

    private void OnOperatorTookHold(object sender, RoutedEventArgs e) => _follow.OperatorTookHold();

    /// <summary>
    /// A key moves the caret, and the arrows and page keys are how the operator reads the program —
    /// so any key at all lets the follow go, which is what the main screen's listing does.
    /// </summary>
    private void OnOperatorKey(object sender, KeyEventArgs e) => _follow.OperatorTookHold();

    private void UpdateReadOnlyCursor() => Body.Cursor = IsReadOnly ? Cursors.Hand : Cursors.IBeam;
}
