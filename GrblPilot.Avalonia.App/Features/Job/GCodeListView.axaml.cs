/*
 * GCodeListView.axaml.cs - part of ioSender App (Avalonia)
 *
 * Code-behind for the GCode list DataGrid view with file drag-and-drop and follow-the-running-line
 * auto-scroll. Only view concerns live here: the drag overlay, handing the dropped file to the
 * ViewModel, and scrolling the listing (see AGENTS.md — auto-scroll and drag & drop are the two
 * sanctioned view-only concerns).
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using GrblPilot.UI.Features.Job;

namespace GrblPilot.Avalonia.App.Features.Job;

/// <summary>
/// GCode list view with DataGrid, context menu, file drag-and-drop, and auto-scroll that follows
/// the line the controller is running.
/// <para>
/// Pressing cycle start starts the follow; it stops as soon as the operator takes hold of the grid
/// (clicking a row or scrolling) so reading ahead is not interrupted mid-job, and the next cycle
/// start arms it again.
/// </para>
/// </summary>
public partial class GCodeListView : UserControl
{
    /// <summary>True while the listing follows the line the controller is on.</summary>
    private bool _follow;

    private GCodeListViewModel? _viewModel;

    public GCodeListView()
    {
        InitializeComponent();

        AddHandler(DragDrop.DragEnterEvent, OnDragEnter);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDrop);

        BlocksGrid.SelectionChanged += OnSelectionChanged;

        // The operator taking hold of the grid (a click on a row, the scrollbar, or the wheel) is
        // what stops the follow — the scroll offset alone cannot tell their move apart from ours.
        BlocksGrid.AddHandler(PointerPressedEvent, OnUserInteraction, RoutingStrategies.Tunnel);
        BlocksGrid.AddHandler(PointerWheelChangedEvent, OnUserInteraction, RoutingStrategies.Tunnel);

        DataContextChanged += OnDataContextChanged;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Subscribe(DataContext as GCodeListViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Subscribe(null);
        base.OnDetachedFromVisualTree(e);
    }

    private void OnDataContextChanged(object? sender, EventArgs e) =>
        Subscribe(DataContext as GCodeListViewModel);

    /// <summary>Attaches/detaches the follow hook exactly once per ViewModel.</summary>
    private void Subscribe(GCodeListViewModel? viewModel)
    {
        if (ReferenceEquals(_viewModel, viewModel))
            return;

        if (_viewModel is not null)
            _viewModel.PropertyChanged -= OnViewModelChanged;

        _viewModel = viewModel;

        if (_viewModel is not null)
            _viewModel.PropertyChanged += OnViewModelChanged;

        _follow = false;
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(GCodeListViewModel.IsJobRunning):
                // Cycle start is what asks for the follow; stopping the job lets it be.
                _follow = _viewModel?.IsJobRunning ?? false;
                break;

            case nameof(GCodeListViewModel.Blocks):
                _follow = false;   // a newly loaded program starts at its first line
                break;

            case nameof(GCodeListViewModel.ExecutingBlock):
                if (_follow && _viewModel?.ExecutingBlock is { } block)
                    ScrollTo(block);
                break;
        }
    }

    private void OnUserInteraction(object? sender, RoutedEventArgs e) => _follow = false;

    /// <summary>Bring the block into view once the grid has laid it out.</summary>
    private void ScrollTo(GCodeBlock block) =>
        Dispatcher.UIThread.Post(() => BlocksGrid.ScrollIntoView(block, null),
            DispatcherPriority.Background);

    // ── Selection (view → ViewModel) ────────────────────

    /// <summary>
    /// Mirrors the grid's multi-selection into the ViewModel. <c>DataGrid.SelectedItems</c>
    /// is read-only (no public setter), so it cannot be bound; the list commands
    /// (send / copy / toggle breakpoint) would otherwise only ever see one line.
    /// </summary>
    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is GCodeListViewModel viewModel)
            viewModel.SelectedBlocks = BlocksGrid.SelectedItems?.OfType<GCodeBlock>().ToList();
    }

    // ── Drag & Drop ─────────────────────────────────────

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        bool accepts = HasFileDrop(e);
        e.DragEffects = accepts ? DragDropEffects.Copy : DragDropEffects.None;
        DropOverlay.IsVisible = accepts;
    }

    private void OnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = HasFileDrop(e) ? DragDropEffects.Copy : DragDropEffects.None;

    private void OnDragLeave(object? sender, DragEventArgs e) =>
        DropOverlay.IsVisible = false;

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        DropOverlay.IsVisible = false;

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
            // An async void handler must not let exceptions escape; HandleFileDrop already
            // reports user-visible problems, so a trace entry is enough here.
            Trace.TraceError($"GCodeListView: drop failed: {ex}");
        }
    }

    // ── Helpers ─────────────────────────────────────────

    private static bool HasFileDrop(DragEventArgs e) => e.Data.Contains(DataFormats.Files);

    /// <summary>Path of the first dropped file, or null when the drop carries none.</summary>
    private static string? GetDroppedPath(DragEventArgs e)
    {
        var file = e.Data.GetFiles()?.FirstOrDefault();
        if (file is null)
            return null;

        string? path = file.Path.LocalPath ?? file.Path.AbsolutePath;
        return string.IsNullOrWhiteSpace(path) ? null : path;
    }
}
