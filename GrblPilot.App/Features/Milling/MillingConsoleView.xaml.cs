/*
 * MillingConsoleView.xaml.cs - part of ioSender App (WPF)
 *
 * Tail-following auto-scroll for the console's talk. View-only concern, so it lives in code-behind
 * (AGENTS.md allows it for auto-scroll and drag&drop, and nothing else).
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace GrblPilot.App.Features.Milling;

/// <summary>
/// The milling console's page. Everything it shows lives in <c>MillingConsoleViewModel</c> and the
/// keys it presses in <c>MillingConsolePadViewModel</c>; the one thing the view owns is following the
/// newest line of the conversation, because the answer to what was just pressed belongs on screen
/// rather than below the fold.
/// </summary>
public partial class MillingConsoleView : UserControl
{
    /// <summary>True while the view moves itself to a new line; false once the operator scrolls away.</summary>
    private bool _followTail = true;

    private INotifyCollectionChanged? _lines;

    public MillingConsoleView()
    {
        InitializeComponent();

        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;

        TalkScroll.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnScrollChanged));
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Subscribe(DataContext as GrblPilot.UI.Features.Milling.MillingConsoleViewModel);
        FollowTail();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => Subscribe(null);

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e) =>
        Subscribe(e.NewValue as GrblPilot.UI.Features.Milling.MillingConsoleViewModel);

    /// <summary>Attaches/detaches the tail hook exactly once per console.</summary>
    private void Subscribe(GrblPilot.UI.Features.Milling.MillingConsoleViewModel? console)
    {
        if (_lines is not null)
            _lines.CollectionChanged -= OnLinesChanged;

        _lines = console?.Lines;

        if (_lines is not null)
            _lines.CollectionChanged += OnLinesChanged;
    }

    private void OnLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        _followTail = true;
        FollowTail();
    }

    /// <summary>
    /// Scrolls to the newest line, once layout has run: the line's own height is not known until it
    /// has been measured, so scrolling any earlier lands one line short.
    /// </summary>
    private void FollowTail()
    {
        if (!_followTail)
            return;

        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (_followTail)
                TalkScroll.ScrollToEnd();
        });
    }

    /// <summary>
    /// The operator scrolling up stops the following: a talk that pulled itself back down while they
    /// were reading would be unusable. Scrolling back to the bottom resumes it.
    /// </summary>
    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.ExtentHeightChange != 0)
            return;   // our own new line moved the extent, not the operator

        _followTail = TalkScroll.VerticalOffset >= TalkScroll.ScrollableHeight - 2;
    }
}
