/*
 * LatheConversationView.xaml.cs - part of ioSender App (WPF)
 *
 * Tail-following auto-scroll. View-only concern, so it lives in code-behind (AGENTS.md allows it for
 * auto-scroll and drag&drop, and nothing else).
 *
 * v0.04 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GrblPilot.UI.Features.Lathe;

namespace GrblPilot.App.Features.Lathe;

/// <summary>
/// The console's talk — what the operator said, what the console answered, and the line to say it
/// with. Everything it does lives in <c>LatheConversationViewModel</c> behind
/// <c>LatheViewModel.Conversation</c>.
/// <para>
/// The one thing the view owns is following the newest line: the answer to what was just said belongs
/// on screen, not below the fold. An answer taller than the panel is the exception — it starts at its
/// first line, so the operator who asked for it reads where it begins, not where it ends.
/// </para>
/// </summary>
public partial class LatheConversationView : UserControl
{
    /// <summary>True while the view moves itself to a new line; false once the operator scrolls away.</summary>
    private bool _followTail = true;

    /// <summary>The offset of our own jump to an answer's first line — not the operator scrolling away.</summary>
    private double? _answerTop;

    private LatheViewModel? _console;

    public LatheConversationView()
    {
        InitializeComponent();

        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;

        TalkScroll.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnScrollChanged));
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Subscribe(DataContext as LatheViewModel);
        FollowTail();   // opening the console shows the newest line, not the first
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => Subscribe(null);

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e) =>
        Subscribe(e.NewValue as LatheViewModel);

    /// <summary>Attaches/detaches the auto-scroll hook exactly once per console.</summary>
    private void Subscribe(LatheViewModel? console)
    {
        if (ReferenceEquals(_console, console))
            return;

        if (_console is not null)
            _console.Conversation.Lines.CollectionChanged -= OnLinesChanged;

        _console = console;

        if (_console is not null)
            _console.Conversation.Lines.CollectionChanged += OnLinesChanged;

        _followTail = true;   // a new session starts at its last line
    }

    /// <summary>A line was said or answered: the view comes along unless the operator scrolled away.</summary>
    private void OnLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            _followTail = true;
            FollowTail();
            return;
        }

        if (_followTail && e.Action == NotifyCollectionChangedAction.Add)
            FollowAnswer(e.NewStartingIndex, e.NewItems?.Count ?? 0);
    }

    /// <summary>
    /// The other half: the <i>operator</i> moved the view. What the layout did on its own is ignored
    /// here (an extent change is not a scroll), and so is our own jump to an answer's first line —
    /// following resumes only at the newest line.
    /// </summary>
    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.Source is not ScrollViewer scroll || e.ExtentHeightChange != 0)
            return;

        if (_answerTop is double top && Math.Abs(scroll.VerticalOffset - top) < 0.5)
        {
            _answerTop = null;
            return;
        }

        if (e.VerticalChange != 0 || e.ViewportHeightChange != 0)
            _followTail = scroll.VerticalOffset >= scroll.ExtentHeight - scroll.ViewportHeight - 1;
    }

    private void FollowTail()
    {
        if (_console is not null && _console.Conversation.Lines.Count == 0)
            return;

        // Posted: the new line is not laid out yet when the collection reports it.
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => TalkScroll.ScrollToEnd()));
    }

    /// <summary>
    /// A new answer, once it is laid out: the newest line as usual, unless the answer is taller than
    /// the panel — then its first line, because that is the line the operator asked for.
    /// </summary>
    private void FollowAnswer(int startIndex, int count)
    {
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background,
            new Action(() => ScrollToAnswer(startIndex, count)));
    }

    private void ScrollToAnswer(int startIndex, int count)
    {
        double height = 0;
        FrameworkElement? head = null;

        for (int i = startIndex; i < startIndex + count; i++)
        {
            if (TalkLines.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement line)
                continue;

            head ??= line;
            height += line.ActualHeight;
        }

        if (head is null || TalkScroll.ViewportHeight <= 0 || height <= TalkScroll.ViewportHeight)
        {
            TalkScroll.ScrollToEnd();
            return;
        }

        double top = Math.Max(0, TalkScroll.VerticalOffset + head.TranslatePoint(new Point(0, 0), TalkScroll).Y);
        double target = Math.Min(top, TalkScroll.ScrollableHeight);

        // Already there — nothing moves, so no scroll event comes to clear the mark. Remembering an
        // offset the operator did not move to would swallow their next scroll.
        if (Math.Abs(target - TalkScroll.VerticalOffset) < 0.5)
            return;

        _answerTop = target;
        TalkScroll.ScrollToVerticalOffset(target);
    }
}
