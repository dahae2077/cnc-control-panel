/*
 * LatheConversationView.xaml.cs - part of ioSender App (WPF)
 *
 * Tail-following auto-scroll. View-only concern, so it lives in code-behind (AGENTS.md allows it for
 * auto-scroll and drag&drop, and nothing else).
 *
 * v0.02 / 2026-11-14 / Io Engineering (Terje Io)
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
/// on screen, not below the fold. Reading back through the talk is not interrupted — following resumes
/// when the operator returns to the bottom, exactly as the console's log behaves.
/// </para>
/// </summary>
public partial class LatheConversationView : UserControl
{
    /// <summary>True while the view follows the newest line; false once the operator scrolls away.</summary>
    private bool _followTail = true;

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
            FollowTail();
    }

    /// <summary>
    /// The other half: the <i>operator</i> moved the view. What the layout did on its own is ignored
    /// here (an extent change is not a scroll), so following resumes only at the newest line.
    /// </summary>
    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.Source is not ScrollViewer scroll || e.ExtentHeightChange != 0)
            return;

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
}
