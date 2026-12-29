using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GrblPilot.UI.Features.Workspace;
using GrblPilot.UI.Shell;

namespace GrblPilot.App.Controls.Docking;

/// <summary>
/// Independent floating tool window hosting a detached widget subtree.
/// Owned by the main window and synchronized with <see cref="FloatingWindowLayout"/>.
/// </summary>
public sealed class FloatingToolWindow : Window
{
    private readonly FloatingWindowLayout _model;
    private readonly IWorkspaceLayoutService _layoutService;
    private readonly IWidgetRegistry _registry;
    private readonly IWidgetViewFactory _viewFactory;
    private readonly MainViewModel _mainViewModel;
    private readonly Action _onBoundsChanged;
    private readonly Action _onRequestDockBack;
    private bool _suppressCloseHandler;

    public FloatingToolWindow(
        FloatingWindowLayout model,
        IWorkspaceLayoutService layoutService,
        IWidgetRegistry registry,
        IWidgetViewFactory viewFactory,
        MainViewModel mainViewModel,
        Action onBoundsChanged,
        Action onRequestDockBack)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _layoutService = layoutService ?? throw new ArgumentNullException(nameof(layoutService));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _viewFactory = viewFactory ?? throw new ArgumentNullException(nameof(viewFactory));
        _mainViewModel = mainViewModel ?? throw new ArgumentNullException(nameof(mainViewModel));
        _onBoundsChanged = onBoundsChanged;
        _onRequestDockBack = onRequestDockBack;

        WindowStyle = WindowStyle.ToolWindow;
        ShowInTaskbar = false;
        Left = model.Left;
        Top = model.Top;
        Width = Math.Max(model.Width, 240);
        Height = Math.Max(model.Height, 180);
        Topmost = model.IsTopmost;
        AutomationProperties.SetAutomationId(this, $"dock.floating.{model.WindowId}");
        SetResourceReference(BackgroundProperty, "AppBackgroundBrush");

        string title = "GrblPilot — 위젯";
        if (model.Root is TabGroupNode group
            && group.ActiveWidgetInstanceId is { } activeId
            && layoutService.Current.Widgets.TryGetValue(activeId, out WidgetInstanceState? state))
        {
            title = viewFactory.GetWidgetTitle(state);
        }
        Title = title;

        var dockBar = new Border
        {
            Padding = new Thickness(6, 3, 6, 3),
            BorderThickness = new Thickness(0, 0, 0, 1),
        };
        dockBar.SetResourceReference(Border.BorderBrushProperty, "AppBorderBrush");
        dockBar.SetResourceReference(Border.BackgroundProperty, "AppPanelBrush");

        var dockBackBtn = new Button
        {
            Content = "메인 창으로 도킹",
            HorizontalAlignment = HorizontalAlignment.Right,
            Padding = new Thickness(10, 2, 10, 2),
            FontSize = 15,
        };
        AutomationProperties.SetAutomationId(dockBackBtn, $"dock.floating.{model.WindowId}.dockBack");
        dockBackBtn.Click += (_, _) => _onRequestDockBack();
        dockBar.Child = dockBackBtn;

        var host = new ContentControl
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        if (model.Root is TabGroupNode rootGroup && rootGroup.WidgetInstanceIds.Count > 0)
        {
            string id = rootGroup.ActiveWidgetInstanceId ?? rootGroup.WidgetInstanceIds[0];
            if (layoutService.Current.Widgets.TryGetValue(id, out WidgetInstanceState? ws))
            {
                FrameworkElement view = viewFactory.GetOrCreateView(ws, mainViewModel);
                DockHostControl.DetachFromParent(view);
                host.Content = view;
            }
        }

        var panel = new DockPanel();
        DockPanel.SetDock(dockBar, Dock.Top);
        panel.Children.Add(dockBar);
        panel.Children.Add(host);
        Content = panel;

        LocationChanged += OnBoundsUpdated;
        SizeChanged += OnBoundsUpdated;
        Closing += OnWindowClosing;
    }

    public string WindowId => _model.WindowId;

    /// <summary>Closes this window programmatically without re-docking its content.</summary>
    public void CloseSilently()
    {
        _suppressCloseHandler = true;
        Close();
    }

    private void OnBoundsUpdated(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Normal)
        {
            _model.Left = Left;
            _model.Top = Top;
            _model.Width = Width;
            _model.Height = Height;
        }
        _model.IsMaximized = WindowState == WindowState.Maximized;
        _onBoundsChanged();
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_suppressCloseHandler)
            return;

        // Re-dock rather than losing the widget when the operator closes a floating window.
        e.Cancel = true;
        _onRequestDockBack();
    }
}
