/*
 * GCodeListView.xaml.cs - part of ioSender App (WPF)
 *
 * GCode listing: file drag-and-drop and the follow-the-running-line auto-scroll.
 * View-only concerns, so they live in code-behind (AGENTS.md allows it for auto-scroll and drag&drop).
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GrblPilot.UI.Controls;
using GrblPilot.UI.Features.Job;

namespace GrblPilot.App.Features.Job;

/// <summary>
/// GCode list view with DataGrid, context menu, file drag-and-drop, and auto-scroll that follows the
/// line the controller is running.
/// <para>
/// Pressing cycle start starts the follow; it stops as soon as the operator takes hold of the grid
/// (clicking a row or scrolling) so reading ahead is not interrupted mid-job, and the next cycle start
/// arms it again. The rule itself lives in <see cref="LineFollowController"/>, shared with the lathe
/// console's script and program panes so a running program is followed the same way wherever it is
/// shown.
/// </para>
/// </summary>
public partial class GCodeListView : UserControl
{
    /// <summary>Whether the listing follows the line the machine is on.</summary>
    private readonly LineFollowController _follow = new();

    private GCodeListViewModel? _viewModel;

    public GCodeListView()
    {
        InitializeComponent();

        AddHandler(DragDrop.DragEnterEvent, new DragEventHandler(OnDragEnter));
        AddHandler(DragDrop.DragOverEvent, new DragEventHandler(OnDragOver));
        AddHandler(DragDrop.DragLeaveEvent, new DragEventHandler(OnDragLeave));
        AddHandler(DragDrop.DropEvent, new DragEventHandler(OnDrop));

        BlocksGrid.SelectionChanged += OnSelectionChanged;

        // The operator taking hold of the grid (a click on a row, the scrollbar, or the wheel) is what
        // stops the follow — the scroll offset alone cannot tell their move apart from ours. Avalonia's
        // tunnelling pointer events are WPF's preview events.
        BlocksGrid.AddHandler(UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler(OnUserInteraction));
        BlocksGrid.AddHandler(UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(OnUserInteraction));

        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => Subscribe(DataContext as GCodeListViewModel);

    private void OnUnloaded(object sender, RoutedEventArgs e) => Subscribe(null);

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e) =>
        Subscribe(DataContext as GCodeListViewModel);

    /// <summary>Attaches/detaches the follow hook exactly once per ViewModel.</summary>
    private void Subscribe(GCodeListViewModel? viewModel)
    {
        if (ReferenceEquals(_viewModel, viewModel))
            return;

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelChanged;
            _viewModel.ScrollIntoViewRequested -= OnScrollIntoViewRequested;
        }

        _viewModel = viewModel;

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelChanged;
            _viewModel.ScrollIntoViewRequested += OnScrollIntoViewRequested;
        }

        _follow.ProgramChanged();
    }

    /// <summary>
    /// Brings a line the operator asked for into view.
    /// </summary>
    /// <remarks>
    /// Not through the follow controller: that one is the machine's line, and it stops the moment the
    /// operator takes hold of the grid. This is the operator moving the grid themselves, so it goes
    /// straight to the grid — the controller is told about the interaction by its own handler.
    /// </remarks>
    private void OnScrollIntoViewRequested(object? sender, GCodeBlock block) =>
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background,
            new Action(() => BlocksGrid.ScrollIntoView(block, null)));

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(GCodeListViewModel.IsJobRunning):
                // Cycle start is what asks for the follow; stopping the job lets it be.
                _follow.RunningChanged(_viewModel?.IsJobRunning ?? false);
                break;

            case nameof(GCodeListViewModel.Blocks):
                _follow.ProgramChanged();   // a newly loaded program starts at its first line
                break;

            case nameof(GCodeListViewModel.ExecutingBlock):
                Follow();
                break;
        }
    }

    private void OnUserInteraction(object sender, RoutedEventArgs e) => _follow.OperatorTookHold();

    /// <summary>Brings the block the machine has reached into view once the grid has laid it out.</summary>
    private void Follow()
    {
        if (_viewModel?.ExecutingBlock is not { } block)
            return;

        if (_follow.LineToFollow((int)block.LineNum) is null)
            return;

        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background,
            new Action(() => BlocksGrid.ScrollIntoView(block, null)));
    }

    // ── Selection (view → ViewModel) ────────────────────

    /// <summary>
    /// Mirrors the grid's multi-selection into the ViewModel. <c>DataGrid.SelectedItems</c> is
    /// read-only (no public setter), so it cannot be bound; the list commands (send / copy / toggle
    /// breakpoint) would otherwise only ever see one line.
    /// </summary>
    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is GCodeListViewModel viewModel)
            viewModel.SelectedBlocks = BlocksGrid.SelectedItems?.OfType<GCodeBlock>().ToList();
    }

    // ── Drag & Drop ─────────────────────────────────────

    private void OnDragEnter(object sender, DragEventArgs e)
    {
        bool accepts = HasFileDrop(e);
        e.Effects = accepts ? DragDropEffects.Copy : DragDropEffects.None;
        DropOverlay.Visibility = accepts ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnDragOver(object sender, DragEventArgs e) =>
        e.Effects = HasFileDrop(e) ? DragDropEffects.Copy : DragDropEffects.None;

    private void OnDragLeave(object sender, DragEventArgs e) =>
        DropOverlay.Visibility = Visibility.Collapsed;

    private async void OnDrop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;

        try
        {
            if (DataContext is not GCodeListViewModel viewModel)
                return;

            string? path = GetDroppedPath(e);
            if (path is null)
                return;

            await viewModel.HandleFileDrop(path);
        }
        catch (Exception ex)
        {
            // An async void handler must not let exceptions escape; HandleFileDrop already reports
            // user-visible problems, so a trace entry is enough here.
            Trace.TraceError($"GCodeListView: drop failed: {ex}");
        }
    }

    // ── Helpers ─────────────────────────────────────────

    private static bool HasFileDrop(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop);

    /// <summary>Path of the first dropped file, or null when the drop carries none.</summary>
    private static string? GetDroppedPath(DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files)
            return null;

        string path = files[0];
        return string.IsNullOrWhiteSpace(path) ? null : path;
    }
}
