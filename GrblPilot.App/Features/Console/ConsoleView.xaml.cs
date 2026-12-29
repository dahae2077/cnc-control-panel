/*
 * ConsoleView.xaml.cs - part of ioSender App (WPF)
 *
 * Tail-following auto-scroll. View-only concern, so it lives in code-behind (AGENTS.md allows it for
 * auto-scroll and drag&drop, and nothing else).
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GrblPilot.UI.Features.Console;

namespace GrblPilot.App.Features.Console;

/// <summary>
/// Console view: numbered Grbl response log with filters and tail-following auto-scroll.
/// <para>
/// The log follows its newest line, but only while the operator has not scrolled away from it: reading
/// back through the protocol trace must not be interrupted by every incoming line, and returning to
/// the bottom resumes following.
/// </para>
/// </summary>
public partial class ConsoleView : UserControl
{
    /// <summary>
    /// True while the view follows the newest line. Set false when the operator scrolls away from the
    /// tail, true again once they come back to it.
    /// </summary>
    private bool _followTail = true;

    private ConsoleViewModel? _viewModel;

    public ConsoleView()
    {
        InitializeComponent();

        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;

        // Raised by the list's own ScrollViewer and routed up to it. It is how this view tells "the
        // operator scrolled" from "a line arrived" — the second keeps following, the first is the
        // operator's choice.
        OutputListBox.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnScrollChanged));
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Subscribe(DataContext as ConsoleViewModel);
        FollowTail();   // opening the console shows the newest line, not the oldest
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => Subscribe(null);

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e) =>
        Subscribe(DataContext as ConsoleViewModel);

    /// <summary>Attaches/detaches the auto-scroll hook exactly once per ViewModel.</summary>
    private void Subscribe(ConsoleViewModel? viewModel)
    {
        if (ReferenceEquals(_viewModel, viewModel))
            return;

        if (_viewModel is not null)
            _viewModel.OutputLog.CollectionChanged -= OnOutputLogChanged;

        _viewModel = viewModel;

        if (_viewModel is not null)
            _viewModel.OutputLog.CollectionChanged += OnOutputLogChanged;

        _followTail = true;   // a new session starts at its tail
    }

    /// <summary>
    /// A new line is followed from here rather than from the scroll change the Avalonia view listened
    /// for: in WPF the growth arrives with the collection, and driving the scroll from the same event
    /// that caused it is what makes "a line arrived" and "the operator scrolled" two separate things.
    /// </summary>
    private void OnOutputLogChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            // A cleared log is a fresh start: follow its tail again.
            _followTail = true;
            FollowTail();
            return;
        }

        if (_followTail && e.Action == NotifyCollectionChangedAction.Add)
            FollowTail();
    }

    /// <summary>
    /// The other half: the <i>operator</i> moved the view. Everything the layout did on its own is
    /// ignored here (an extent change is not a scroll), so following resumes only once they are back at
    /// the newest line.
    /// </summary>
    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.Source is not ScrollViewer scroll || e.ExtentHeightChange != 0)
            return;

        if (e.VerticalChange != 0 || e.ViewportHeightChange != 0)
            _followTail = IsAtBottom(scroll);
    }

    private void FollowTail()
    {
        if (OutputListBox.Items.Count == 0)
            return;

        // Posted: the new line is not laid out yet when the collection reports it.
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            if (OutputListBox.Items.Count > 0)
                OutputListBox.ScrollIntoView(OutputListBox.Items[^1]);
        }));
    }

    /// <summary>True while the view sits at the newest line (a pixel of slack for rounding).</summary>
    private static bool IsAtBottom(ScrollViewer scroll) =>
        scroll.VerticalOffset >= scroll.ExtentHeight - scroll.ViewportHeight - 1;
}
