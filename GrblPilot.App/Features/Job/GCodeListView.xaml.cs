/*
 * GCodeListView.xaml.cs - part of GrblPilot App (WPF)
 *
 * AvalonEdit-backed NC viewer and editor with:
 *  - lossless Core GCode syntax highlighting (GCodeSyntaxColorizer),
 *  - executing-line highlight & squiggly diagnostics (GCodeLineBackgroundRenderer),
 *  - debounced live syntax/required-word validation (GCodeDocumentValidator),
 *  - follow-the-running-line auto-scroll (LineFollowController),
 *  - file drag-and-drop.
 */

using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GrblPilot.App.Controls;
using GrblPilot.UI.Controls;
using GrblPilot.UI.Features.Job;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;

namespace GrblPilot.App.Features.Job;

/// <summary>
/// AvalonEdit-based GCode viewer and editor view.
/// </summary>
public partial class GCodeListView : UserControl
{
    private readonly LineFollowController _follow = new();
    private readonly GCodeSyntaxColorizer _colorizer;
    private readonly GCodeLineBackgroundRenderer _backgroundRenderer;
    private readonly GCodeBreakpointMargin _breakpointMargin;
    private readonly DispatcherTimer _validateTimer;
    private readonly DragScrollHelper _dragScroll;

    private GCodeListViewModel? _viewModel;
    private bool _isSyncingFromViewModel;
    private bool _isSyncingCaretFromViewModel;
    private int _scrollVersion;

    public GCodeListView()
    {
        InitializeComponent();

        _colorizer = new GCodeSyntaxColorizer(this);
        _backgroundRenderer = new GCodeLineBackgroundRenderer(Editor);
        _breakpointMargin = new GCodeBreakpointMargin(line => _viewModel?.ToggleBreakAtLine(line));

        ConfigureEditor();

        _validateTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(220)
        };
        _validateTimer.Tick += OnValidateTimerTick;

        AddHandler(DragDrop.DragEnterEvent, new DragEventHandler(OnDragEnter));
        AddHandler(DragDrop.DragOverEvent, new DragEventHandler(OnDragOver));
        AddHandler(DragDrop.DragLeaveEvent, new DragEventHandler(OnDragLeave));
        AddHandler(DragDrop.DropEvent, new DragEventHandler(OnDrop));

        Editor.TextChanged += OnEditorTextChanged;
        Editor.TextArea.Caret.PositionChanged += OnCaretPositionChanged;
        Editor.AddHandler(UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler(OnUserInteraction));
        Editor.AddHandler(UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(OnUserInteraction));
        Editor.AddHandler(UIElement.PreviewTouchDownEvent, new EventHandler<TouchEventArgs>(OnUserInteraction));

        _dragScroll = new DragScrollHelper(
            Editor,
            isEnabled: () => Editor.IsReadOnly,
            getHorizontalOffset: () => Editor.HorizontalOffset,
            getVerticalOffset: () => Editor.VerticalOffset,
            setHorizontalOffset: offset => Editor.ScrollToHorizontalOffset(offset),
            setVerticalOffset: offset => Editor.ScrollToVerticalOffset(offset),
            onUserTookHold: () => _follow.OperatorTookHold(),
            onDragStarted: () => Editor.SelectionLength = 0,
            updateIdleCursor: UpdateReadOnlyCursor);

        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void ConfigureEditor()
    {
        Editor.Options.EnableHyperlinks = false;
        Editor.Options.EnableEmailHyperlinks = false;
        Editor.Options.ShowSpaces = false;
        Editor.Options.ShowTabs = false;
        Editor.Options.HighlightCurrentLine = false;
        Editor.Options.AllowScrollBelowDocument = false;
        Editor.Options.ConvertTabsToSpaces = true;
        Editor.Options.IndentationSize = 2;

        // Larger, comfortable selection contrast for shop-floor displays.
        Editor.TextArea.SelectionBrush = CreateFrozenBrush(Color.FromArgb(0x66, 0x63, 0x66, 0xF1));
        Editor.TextArea.SelectionBorder = null;
        Editor.TextArea.SelectionForeground = null;
        Editor.TextArea.TextView.ElementGenerators.Add(new GCodeLineSpacingGenerator(lineHeight: 36));
        Editor.TextArea.TextView.LineTransformers.Add(_colorizer);
        Editor.TextArea.TextView.BackgroundRenderers.Add(_backgroundRenderer);

        ConfigureLineNumberMarginAndDivider();
        UpdateReadOnlyCursor();
    }

    /// <summary>
    /// Adds comfortable horizontal spacing and a subtle vertical divider between line numbers and code.
    /// </summary>
    private void ConfigureLineNumberMarginAndDivider()
    {
        var leftMargins = Editor.TextArea.LeftMargins;
        leftMargins.Insert(0, _breakpointMargin);

        for (int i = 0; i < leftMargins.Count; i++)
        {
            if (leftMargins[i] is LineNumberMargin lineNumbers)
            {
                lineNumbers.Margin = new Thickness(8, 0, 14, 0);
            }
            else if (leftMargins[i] is FrameworkElement marginElement && marginElement.GetType().Name.Contains("Line", StringComparison.Ordinal))
            {
                // Replace AvalonEdit's dotted line with a clean vertical divider with left/right margin.
                leftMargins.RemoveAt(i);
                i--;
            }
        }

        var divider = new Border
        {
            Width = 1,
            Margin = new Thickness(0, 0, 16, 0),
            SnapsToDevicePixels = true,
            IsHitTestVisible = false
        };
        divider.SetResourceReference(Border.BackgroundProperty, "AppCardBorderBrush");
        leftMargins.Add(divider);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _colorizer.InvalidateThemeBrushes();
        UpdateReadOnlyCursor();
        Subscribe(DataContext as GCodeListViewModel);
        SyncDocumentFromViewModel();
        RefreshRenderState();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _dragScroll.Cancel();
        _validateTimer.Stop();
        Subscribe(null);
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        Subscribe(DataContext as GCodeListViewModel);
        SyncDocumentFromViewModel();
        RefreshRenderState();
    }

    private void Subscribe(GCodeListViewModel? viewModel)
    {
        if (ReferenceEquals(_viewModel, viewModel))
            return;

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelChanged;
            _viewModel.ScrollIntoViewRequested -= OnScrollIntoViewRequested;
            _viewModel.NavigateToPositionRequested -= OnNavigateToPositionRequested;
            _viewModel.SyncEditorTextRequested -= OnSyncEditorTextRequested;
            _viewModel.BreakpointsChanged -= OnBreakpointsChanged;
        }

        _viewModel = viewModel;

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelChanged;
            _viewModel.ScrollIntoViewRequested += OnScrollIntoViewRequested;
            _viewModel.NavigateToPositionRequested += OnNavigateToPositionRequested;
            _viewModel.SyncEditorTextRequested += OnSyncEditorTextRequested;
            _viewModel.BreakpointsChanged += OnBreakpointsChanged;
        }

        if (_viewModel?.IsJobRunning == true)
            _follow.RunningChanged(true);
        else
            _follow.ProgramChanged();
        UpdateBreakpoints();
    }

    private void OnBreakpointsChanged(object? sender, EventArgs e) => UpdateBreakpoints();

    private void UpdateBreakpoints()
    {
        IReadOnlyCollection<int>? lines = _viewModel?.BreakpointLines;
        _backgroundRenderer.SetBreakpoints(lines);
        _breakpointMargin.SetBreakpoints(lines);
        Editor.TextArea.TextView.InvalidateLayer(ICSharpCode.AvalonEdit.Rendering.KnownLayer.Background);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(GCodeListViewModel.IsJobRunning):
                _follow.RunningChanged(_viewModel?.IsJobRunning ?? false);
                RefreshRenderState();
                break;

            case nameof(GCodeListViewModel.Blocks):
                _follow.ProgramChanged();
                break;

            case nameof(GCodeListViewModel.ProgramText):
                if (!_isSyncingFromViewModel && !string.Equals(Editor.Text, _viewModel?.ProgramText ?? string.Empty, StringComparison.Ordinal))
                    SyncDocumentFromViewModel();
                break;

            case nameof(GCodeListViewModel.IsEditing):
                bool editing = _viewModel?.IsEditing ?? false;
                _dragScroll.Cancel();
                Editor.IsReadOnly = !editing;
                UpdateReadOnlyCursor();
                if (editing)
                {
                    Editor.Focus();
                    _validateTimer.Stop();
                    _viewModel?.UpdateDiagnostics(Editor.Text);
                }
                else
                {
                    _validateTimer.Stop();
                    SyncDocumentFromViewModel();
                }
                RefreshRenderState();
                break;

            case nameof(GCodeListViewModel.ExecutedLine):
            case nameof(GCodeListViewModel.ExecutingBlock):
                RefreshRenderState();
                Follow();
                break;

            case nameof(GCodeListViewModel.Diagnostics):
                _backgroundRenderer.SetDiagnostics(_viewModel?.Diagnostics);
                Editor.TextArea.TextView.InvalidateLayer(ICSharpCode.AvalonEdit.Rendering.KnownLayer.Background);
                break;
        }
    }

    private void SyncDocumentFromViewModel()
    {
        string text = _viewModel?.ProgramText ?? string.Empty;
        _isSyncingFromViewModel = true;
        _isSyncingCaretFromViewModel = true;
        try
        {
            if (Editor.Document is null)
                Editor.Document = new TextDocument(text);
            else if (!string.Equals(Editor.Text, text, StringComparison.Ordinal))
                Editor.Document.Text = text;

            if (_viewModel?.IsEditing != true)
            {
                Editor.TextArea.Caret.Offset = 0;
                Editor.ScrollToHome();
            }

            Editor.Document.UndoStack.ClearAll();
            _backgroundRenderer.SetDiagnostics(_viewModel?.Diagnostics);
        }
        finally
        {
            _isSyncingCaretFromViewModel = false;
            _isSyncingFromViewModel = false;
        }

        Editor.TextArea.TextView.Redraw();
    }

    private void RefreshRenderState()
    {
        int executed = _viewModel?.ExecutedLine ?? 0;
        bool running = _viewModel?.IsJobRunning ?? false;
        bool editing = _viewModel?.IsEditing ?? false;
        int activeLine = editing ? 0 : Editor.TextArea.Caret.Line;
        int dimUntilLine = running
            ? executed
            : (activeLine > 0 ? activeLine : executed);

        _colorizer.ExecutedLine = editing ? 0 : dimUntilLine;
        _colorizer.DimExecutedLines = !editing && dimUntilLine > 1;

        _backgroundRenderer.ExecutedLine = editing ? 0 : executed;
        _backgroundRenderer.IsJobRunning = running;
        _backgroundRenderer.ActiveLine = activeLine;
        _backgroundRenderer.SetDiagnostics(_viewModel?.Diagnostics);

        Editor.TextArea.TextView.Redraw();
    }

    private void OnEditorTextChanged(object? sender, EventArgs e)
    {
        if (_isSyncingFromViewModel || _viewModel is null || !_viewModel.IsEditing)
            return;

        _isSyncingFromViewModel = true;
        try
        {
            _viewModel.NotifyEditorTextChanged(Editor.Text);
        }
        finally
        {
            _isSyncingFromViewModel = false;
        }

        _validateTimer.Stop();
        _validateTimer.Start();
    }

    private void OnValidateTimerTick(object? sender, EventArgs e)
    {
        _validateTimer.Stop();
        _viewModel?.UpdateDiagnostics(Editor.Text);
    }

    private void OnCaretPositionChanged(object? sender, EventArgs e)
    {
        if (_isSyncingCaretFromViewModel)
            return;

        int line = Editor.TextArea.Caret.Line;
        if (_viewModel is not null && !_viewModel.IsEditing)
        {
            _viewModel.SelectBlockByLine(line);
            RefreshRenderState();
        }
    }

    private void OnSyncEditorTextRequested(object? sender, EventArgs e)
    {
        if (_viewModel is null)
            return;

        _isSyncingFromViewModel = true;
        try
        {
            _viewModel.ProgramText = Editor.Text;
        }
        finally
        {
            _isSyncingFromViewModel = false;
        }
    }

    private void OnNavigateToPositionRequested(object? sender, (int Line, int Column) position)
    {
        ScrollToLine(position.Line, position.Column);
    }

    private void OnScrollIntoViewRequested(object? sender, GCodeBlock block)
    {
        ScrollToLine((int)block.LineNum, 0);
    }

    private void ScrollToLine(int lineNumber, int column)
    {
        if (Editor.Document is null || Editor.Document.LineCount == 0)
            return;

        int clampedLine = Math.Clamp(lineNumber, 1, Editor.Document.LineCount);
        DocumentLine docLine = Editor.Document.GetLineByNumber(clampedLine);
        int offset = docLine.Offset + Math.Clamp(column, 0, docLine.Length);
        int version = ++_scrollVersion;

        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            if (version != _scrollVersion || Editor.Document is null || offset > Editor.Document.TextLength)
                return;

            _isSyncingCaretFromViewModel = true;
            try
            {
                Editor.TextArea.Caret.Offset = offset;
            }
            finally
            {
                _isSyncingCaretFromViewModel = false;
            }

            Editor.ScrollToLine(clampedLine);
            RefreshRenderState();
        }));
    }

    private void OnUserInteraction(object? sender, RoutedEventArgs e) => _follow.OperatorTookHold();

    private void UpdateReadOnlyCursor()
    {
        bool readOnly = Editor.IsReadOnly;
        Editor.TextArea.TextView.Cursor = readOnly ? Cursors.Hand : Cursors.IBeam;
        Editor.TextArea.Caret.CaretBrush = readOnly
            ? Brushes.Transparent
            : (TryFindResource("AppTextPrimaryBrush") as Brush ?? Editor.Foreground);
    }

    private void Follow()
    {
        if (_viewModel is null || _viewModel.IsEditing || _viewModel.ExecutingBlock is not { } block)
            return;

        if (_follow.LineToFollow((int)block.LineNum) is null)
            return;

        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded,
            new Action(() => Editor.ScrollToLine(Math.Clamp((int)block.LineNum, 1, Math.Max(1, Editor.Document?.LineCount ?? 1)))));
    }

    // ── Toolbar Undo / Redo ─────────────────────────────

    private void OnUndoClick(object sender, RoutedEventArgs e)
    {
        if (Editor.CanUndo)
            Editor.Undo();
    }

    private void OnRedoClick(object sender, RoutedEventArgs e)
    {
        if (Editor.CanRedo)
            Editor.Redo();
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
            Trace.TraceError($"GCodeListView: drop failed: {ex}");
        }
    }

    private static bool HasFileDrop(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop);

    private static string? GetDroppedPath(DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files)
            return null;

        string path = files[0];
        return string.IsNullOrWhiteSpace(path) ? null : path;
    }

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
