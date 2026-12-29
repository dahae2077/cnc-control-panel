using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GrblPilot.UI.Features.Workspace;
using GrblPilot.UI.Shell;
using DockPosition = GrblPilot.UI.Features.Workspace.DockPosition;

namespace GrblPilot.App.Controls.Docking;

/// <summary>
/// Renders a <see cref="WorkspaceLayout"/> tree recursively using WPF <see cref="Grid"/>,
/// touch-friendly <see cref="GridSplitter"/>, and <see cref="TabControl"/> containers,
/// with drag-to-dock preview overlay and floating tool window synchronization.
/// </summary>
public sealed class DockHostControl : ContentControl
{
    private const double SplitterThickness = 6.0;
    private const double TabHeaderMinHeight = 32.0;
    private const double DragStartThreshold = 8.0;

    public static readonly DependencyProperty WorkspaceHostProperty = DependencyProperty.Register(
        nameof(WorkspaceHost),
        typeof(WorkspaceHostViewModel),
        typeof(DockHostControl),
        new PropertyMetadata(null, OnWorkspaceHostChanged));

    public WorkspaceHostViewModel? WorkspaceHost
    {
        get => (WorkspaceHostViewModel?)GetValue(WorkspaceHostProperty);
        set => SetValue(WorkspaceHostProperty, value);
    }

    private IWorkspaceLayoutService? _layoutService;
    private IWidgetRegistry? _registry;
    private IWidgetViewFactory? _viewFactory;
    private MainViewModel? _mainViewModel;
    private bool _isRebuilding;
    private readonly DispatcherTimer _saveTimer;

    private readonly List<(string NodeId, TabControl Control)> _tabGroups = [];
    private readonly Dictionary<string, FloatingToolWindow> _floatingWindows = new(StringComparer.Ordinal);

    private bool _isPointerDown;
    private bool _isDragging;
    private Point _dragStartScreen;
    private string? _draggedInstanceId;
    private UIElement? _dragSourceElement;
    private DockDropOverlay? _dropOverlay;
    private string? _hoveredGroupId;
    private DockPosition? _hoveredPosition;

    public DockHostControl()
    {
        AutomationProperties.SetAutomationId(this, "dock.workspace");
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            _layoutService?.Save();
        };

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private bool IsEffectiveLocked =>
        WorkspaceHost?.IsEffectiveLocked ?? (_layoutService?.Current.IsLayoutLocked ?? false);

    private void OnWorkspaceHostPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WorkspaceHostViewModel.IsEffectiveLocked))
            Rebuild();
    }

    private static void OnWorkspaceHostChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not DockHostControl host)
            return;

        if (e.OldValue is WorkspaceHostViewModel oldHost)
            oldHost.PropertyChanged -= host.OnWorkspaceHostPropertyChanged;
        if (e.NewValue is WorkspaceHostViewModel newHost)
            newHost.PropertyChanged += host.OnWorkspaceHostPropertyChanged;

        if (host.IsLoaded)
            host.TryAutoInitialize();
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => TryAutoInitialize();

    private void TryAutoInitialize()
    {
        if (_layoutService is not null)
            return;

        if (WorkspaceHost is not { } host)
            return;

        if (DataContext is not MainViewModel mainVm)
            return;

        var factory = TryFindResource("WidgetViewFactory") as IWidgetViewFactory
                      ?? new MainWidgetViewFactory(host.Registry);

        Initialize(host.LayoutService, host.Registry, factory, mainVm);
    }

    /// <summary>Binds this host to the active workspace services and builds the visual tree.</summary>
    public void Initialize(
        IWorkspaceLayoutService layoutService,
        IWidgetRegistry registry,
        IWidgetViewFactory viewFactory,
        MainViewModel mainViewModel)
    {
        ArgumentNullException.ThrowIfNull(layoutService);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(viewFactory);
        ArgumentNullException.ThrowIfNull(mainViewModel);

        if (_layoutService is not null)
            _layoutService.LayoutChanged -= OnLayoutChanged;

        _layoutService = layoutService;
        _registry = registry;
        _viewFactory = viewFactory;
        _mainViewModel = mainViewModel;

        _layoutService.ClampFloatingWindows([
            new WorkspaceMonitorRect(
                SystemParameters.WorkArea.Left,
                SystemParameters.WorkArea.Top,
                SystemParameters.WorkArea.Width,
                SystemParameters.WorkArea.Height),
        ]);

        _layoutService.LayoutChanged += OnLayoutChanged;
        Rebuild();
    }

    /// <summary>Forces a visual tree rebuild from <see cref="IWorkspaceLayoutService.Current"/>.</summary>
    public void Rebuild()
    {
        if (_layoutService is null || _viewFactory is null || _mainViewModel is null || _isRebuilding)
            return;

        _isRebuilding = true;
        try
        {
            _tabGroups.Clear();
            Content = null;
            LayoutNode? root = _layoutService.Current.Root;
            Content = root is not null ? BuildNode(root) : null;
            SyncFloatingWindows();
        }
        finally
        {
            _isRebuilding = false;
        }
    }

    private void SyncFloatingWindows()
    {
        if (_layoutService is null || _registry is null || _viewFactory is null || _mainViewModel is null)
            return;

        var activeIds = _layoutService.Current.FloatingWindows.Select(w => w.WindowId).ToHashSet(StringComparer.Ordinal);
        foreach (string staleId in _floatingWindows.Keys.Where(id => !activeIds.Contains(id)).ToList())
        {
            _floatingWindows[staleId].CloseSilently();
            _floatingWindows.Remove(staleId);
        }

        Window? owner = Window.GetWindow(this);
        foreach (FloatingWindowLayout model in _layoutService.Current.FloatingWindows)
        {
            if (_floatingWindows.ContainsKey(model.WindowId))
                continue;

            var win = new FloatingToolWindow(
                model,
                _layoutService,
                _registry,
                _viewFactory,
                _mainViewModel,
                ScheduleSave,
                () => DockFloatingWindowBack(model));

            if (owner is not null && owner.IsLoaded)
                win.Owner = owner;

            _floatingWindows[model.WindowId] = win;
            win.Show();
        }
    }

    private void DockFloatingWindowBack(FloatingWindowLayout model)
    {
        if (_layoutService is null || model.Root is not TabGroupNode group)
            return;

        string? targetGroupId = _tabGroups.FirstOrDefault().NodeId;
        if (string.IsNullOrEmpty(targetGroupId))
            return;

        foreach (string instanceId in group.WidgetInstanceIds.ToList())
            _layoutService.DockWidget(instanceId, targetGroupId, DockPosition.CenterTab);
    }

    private void OnLayoutChanged(object? sender, EventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(Rebuild);
            return;
        }

        Rebuild();
        ScheduleSave();
    }

    private void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _saveTimer.Stop();
        CancelDrag();
        if (_layoutService is not null)
            _layoutService.LayoutChanged -= OnLayoutChanged;

        foreach (FloatingToolWindow win in _floatingWindows.Values.ToList())
            win.CloseSilently();
        _floatingWindows.Clear();
    }

    private FrameworkElement BuildNode(LayoutNode node) => node switch
    {
        SplitNode split => BuildSplitNode(split),
        TabGroupNode group => BuildTabGroupNode(group),
        _ => new Border(),
    };

    private FrameworkElement BuildSplitNode(SplitNode split)
    {
        var grid = new Grid();
        AutomationProperties.SetAutomationId(grid, $"dock.split.{split.NodeId}");
        bool isHorizontal = split.Orientation == DockOrientation.Horizontal;
        bool isLocked = IsEffectiveLocked;

        int childCount = split.Children.Count;
        for (int i = 0; i < childCount; i++)
        {
            double weight = i < split.Sizes.Count && split.Sizes[i] > 0 ? split.Sizes[i] : 1.0;
            if (isHorizontal)
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight, GridUnitType.Star) });
            else
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(weight, GridUnitType.Star) });

            FrameworkElement childElement = BuildNode(split.Children[i]);
            int gridIndex = i * 2;
            if (isHorizontal)
                Grid.SetColumn(childElement, gridIndex);
            else
                Grid.SetRow(childElement, gridIndex);

            grid.Children.Add(childElement);

            if (i < childCount - 1)
            {
                if (isHorizontal)
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SplitterThickness) });
                else
                    grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(SplitterThickness) });

                var splitter = new GridSplitter
                {
                    ResizeDirection = isHorizontal ? GridResizeDirection.Columns : GridResizeDirection.Rows,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    IsEnabled = !isLocked,
                    Background = TryFindBrush("AppBorderBrush") ?? Brushes.Gray,
                };
                AutomationProperties.SetAutomationId(splitter, $"dock.splitter.{split.NodeId}.{i}");

                int splitterIndex = gridIndex + 1;
                if (isHorizontal)
                    Grid.SetColumn(splitter, splitterIndex);
                else
                    Grid.SetRow(splitter, splitterIndex);

                splitter.DragCompleted += (_, _) => CommitSplitSizes(split.NodeId, grid, isHorizontal);
                grid.Children.Add(splitter);
            }
        }

        return grid;
    }

    private void CommitSplitSizes(string splitNodeId, Grid grid, bool isHorizontal)
    {
        if (_layoutService is null)
            return;

        var weights = new List<double>();
        if (isHorizontal)
        {
            for (int i = 0; i < grid.ColumnDefinitions.Count; i += 2)
                weights.Add(Math.Max(grid.ColumnDefinitions[i].ActualWidth, 1.0));
        }
        else
        {
            for (int i = 0; i < grid.RowDefinitions.Count; i += 2)
                weights.Add(Math.Max(grid.RowDefinitions[i].ActualHeight, 1.0));
        }

        _layoutService.ResizeSplit(splitNodeId, weights);
    }

    private FrameworkElement BuildTabGroupNode(TabGroupNode group)
    {
        var tabs = new TabControl
        {
            Margin = new Thickness(2),
            Padding = new Thickness(0),
        };
        AutomationProperties.SetAutomationId(tabs, $"dock.tabGroup.{group.NodeId}");
        tabs.SetResourceReference(BackgroundProperty, "AppSurfaceBrush");
        _tabGroups.Add((group.NodeId, tabs));

        bool isLocked = IsEffectiveLocked;
        int activeIndex = 0;

        for (int i = 0; i < group.WidgetInstanceIds.Count; i++)
        {
            string instanceId = group.WidgetInstanceIds[i];
            if (_layoutService is null || !_layoutService.Current.Widgets.TryGetValue(instanceId, out WidgetInstanceState? state))
                continue;

            FrameworkElement view = _viewFactory!.GetOrCreateView(state, _mainViewModel!);
            DetachFromParent(view);

            var header = BuildTabHeader(state, isLocked);
            var item = new TabItem
            {
                Header = header,
                Content = view,
                Tag = instanceId,
                MinHeight = TabHeaderMinHeight,
            };
            AutomationProperties.SetAutomationId(item, $"dock.tab.{instanceId}");
            tabs.Items.Add(item);

            if (string.Equals(instanceId, group.ActiveWidgetInstanceId, StringComparison.Ordinal))
                activeIndex = tabs.Items.Count - 1;
        }

        if (tabs.Items.Count > 0)
            tabs.SelectedIndex = Math.Clamp(activeIndex, 0, tabs.Items.Count - 1);

        tabs.SelectionChanged += (_, e) =>
        {
            if (_isRebuilding || e.Source != tabs)
                return;

            if (tabs.SelectedItem is TabItem { Tag: string selectedId })
                _layoutService?.SetActiveTab(group.NodeId, selectedId);
        };

        return tabs;
    }

    private FrameworkElement BuildTabHeader(WidgetInstanceState state, bool isLocked)
    {
        var text = new TextBlock
        {
            Text = _viewFactory!.GetWidgetTitle(state),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 2, 4, 2),
        };
        text.SetResourceReference(TextBlock.ForegroundProperty, "AppTextPrimaryBrush");

        if (!isLocked)
        {
            text.Cursor = Cursors.SizeAll;
            text.PreviewMouseLeftButtonDown += (_, e) => OnTabDragStartCandidate(text, state.InstanceId, e);
            text.PreviewMouseMove += (_, e) => OnTabDragMove(e);
            text.PreviewMouseLeftButtonUp += (_, e) => OnTabDragEnd(e);
            text.LostMouseCapture += (_, _) => CancelDrag();
        }

        var menu = new ContextMenu();
        WidgetDescriptor? descriptor = _registry?.Find(state.WidgetId);
        if (descriptor is not null && descriptor.Templates.Count > 1)
        {
            var templateRoot = new MenuItem { Header = "템플릿" };
            foreach (WidgetTemplateDescriptor tpl in descriptor.Templates)
            {
                string tplLabel = Application.Current?.TryFindResource(tpl.DisplayNameResourceKey) as string
                                  ?? tpl.TemplateId;
                var tplItem = new MenuItem
                {
                    Header = tplLabel,
                    IsCheckable = true,
                    IsChecked = string.Equals(state.TemplateId, tpl.TemplateId, StringComparison.Ordinal),
                };
                tplItem.Click += (_, _) => _layoutService?.SetWidgetTemplate(state.InstanceId, tpl.TemplateId);
                templateRoot.Items.Add(tplItem);
            }
            menu.Items.Add(templateRoot);
        }

        if (!isLocked && (descriptor?.CanFloat ?? true))
        {
            var floatItem = new MenuItem { Header = "플로팅으로 분리" };
            floatItem.Click += (_, _) => _layoutService?.FloatWidget(state.InstanceId, 160, 120, 480, 360);
            menu.Items.Add(floatItem);
        }

        if (!isLocked && descriptor is not null && descriptor.CanClose && !descriptor.IsSafetyPinned)
        {
            if (menu.Items.Count > 0)
                menu.Items.Add(new Separator());

            var hideItem = new MenuItem { Header = "숨기기" };
            hideItem.Click += (_, _) => _layoutService?.SetWidgetVisibility(state.InstanceId, false);
            menu.Items.Add(hideItem);
        }

        if (menu.Items.Count > 0)
            text.ContextMenu = menu;

        return text;
    }

    // ── Drag-to-dock handling ────────────────────────────────

    private void OnTabDragStartCandidate(UIElement source, string instanceId, MouseButtonEventArgs e)
    {
        _isPointerDown = true;
        _isDragging = false;
        _draggedInstanceId = instanceId;
        _dragSourceElement = source;
        _dragStartScreen = source.PointToScreen(e.GetPosition(source));
    }

    private void OnTabDragMove(MouseEventArgs e)
    {
        if (!_isPointerDown || _dragSourceElement is null || _draggedInstanceId is null)
            return;

        Point currentScreen = _dragSourceElement.PointToScreen(e.GetPosition(_dragSourceElement));
        if (!_isDragging)
        {
            Vector delta = currentScreen - _dragStartScreen;
            if (delta.Length < DragStartThreshold)
                return;

            _isDragging = true;
            Mouse.Capture(_dragSourceElement);
        }

        UpdateDropTarget(currentScreen);
    }

    private void OnTabDragEnd(MouseButtonEventArgs e)
    {
        if (!_isPointerDown)
            return;

        bool wasDragging = _isDragging;
        string? instanceId = _draggedInstanceId;
        string? targetGroupId = _hoveredGroupId;
        DockPosition? targetPos = _hoveredPosition;
        Point releaseScreen = _dragSourceElement is not null
            ? _dragSourceElement.PointToScreen(e.GetPosition(_dragSourceElement))
            : new Point(160, 120);

        CancelDrag();

        if (!wasDragging || instanceId is null || _layoutService is null)
            return;

        if (targetGroupId is not null && targetPos is not null)
        {
            _layoutService.DockWidget(instanceId, targetGroupId, targetPos.Value);
        }
        else
        {
            _layoutService.FloatWidget(instanceId, releaseScreen.X - 100, releaseScreen.Y - 16, 480, 360);
        }
    }

    private void UpdateDropTarget(Point screenPoint)
    {
        string? hitGroupId = null;
        Rect hitRect = Rect.Empty;

        foreach (var (nodeId, control) in _tabGroups)
        {
            if (!control.IsVisible || control.ActualWidth <= 0 || control.ActualHeight <= 0)
                continue;

            Point topLeft = control.PointToScreen(new Point(0, 0));
            var bounds = new Rect(topLeft, new Size(control.ActualWidth, control.ActualHeight));
            if (bounds.Contains(screenPoint))
            {
                hitGroupId = nodeId;
                hitRect = bounds;
                break;
            }
        }

        _hoveredGroupId = hitGroupId;
        if (hitGroupId is null)
        {
            _hoveredPosition = null;
            _dropOverlay?.Hide();
            return;
        }

        _dropOverlay ??= new DockDropOverlay();
        _dropOverlay.ShowOver(hitRect);
        _hoveredPosition = _dropOverlay.UpdatePointer(screenPoint);
    }

    private void CancelDrag()
    {
        if (_dragSourceElement is not null && Mouse.Captured == _dragSourceElement)
            Mouse.Capture(null);

        _isPointerDown = false;
        _isDragging = false;
        _draggedInstanceId = null;
        _dragSourceElement = null;
        _hoveredGroupId = null;
        _hoveredPosition = null;
        _dropOverlay?.Hide();
    }

    internal static void DetachFromParent(FrameworkElement element)
    {
        switch (element.Parent)
        {
            case ContentControl contentControl:
                contentControl.Content = null;
                break;
            case Panel panel:
                panel.Children.Remove(element);
                break;
            case Decorator decorator:
                decorator.Child = null;
                break;
        }
    }

    private Brush? TryFindBrush(string key) => TryFindResource(key) as Brush;
}
