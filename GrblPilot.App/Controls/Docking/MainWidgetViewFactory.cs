using System.Windows;
using System.Windows.Controls;
using GrblPilot.App.Features.Console;
using GrblPilot.App.Features.Job;
using GrblPilot.App.Features.Jog;
using GrblPilot.App.Features.MachineStatus;
using GrblPilot.App.Features.Macros;
using GrblPilot.App.Features.Mdi;
using GrblPilot.App.Features.Viewer;
using GrblPilot.UI.Features.Workspace;
using GrblPilot.UI.Shell;

namespace GrblPilot.App.Controls.Docking;

/// <summary>
/// Creates and caches built-in WPF widget views for <see cref="DockHostControl"/>.
/// Keyed by <c>(InstanceId, TemplateId)</c> so switching templates rebuilds only the affected
/// widget while reparenting preserves scroll and 3D viewport state.
/// </summary>
public sealed class MainWidgetViewFactory : IWidgetViewFactory
{
    private readonly IWidgetRegistry _registry;
    private readonly Dictionary<string, (string TemplateId, FrameworkElement View)> _cache = new(StringComparer.Ordinal);

    public MainWidgetViewFactory(IWidgetRegistry registry)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    }

    /// <inheritdoc />
    public FrameworkElement GetOrCreateView(WidgetInstanceState state, MainViewModel mainViewModel)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(mainViewModel);

        if (_cache.TryGetValue(state.InstanceId, out var existing)
            && string.Equals(existing.TemplateId, state.TemplateId, StringComparison.Ordinal))
        {
            return existing.View;
        }

        FrameworkElement created = CreateView(state, mainViewModel);
        _cache[state.InstanceId] = (state.TemplateId, created);
        return created;
    }

    /// <inheritdoc />
    public string GetWidgetTitle(WidgetInstanceState state)
    {
        if (!string.IsNullOrWhiteSpace(state.CustomTitle))
            return state.CustomTitle;

        return state.WidgetId switch
        {
            BuiltInWorkspace.Widgets.ToolpathViewer => "3D 뷰어",
            BuiltInWorkspace.Widgets.GCodeList => "G코드 목록",
            BuiltInWorkspace.Widgets.Console => TryResource("Grbl_ConsoleTab", "콘솔"),
            BuiltInWorkspace.Widgets.DroJog => "DRO / 조그",
            BuiltInWorkspace.Widgets.Coolant => "냉각수",
            BuiltInWorkspace.Widgets.Spindle => "스핀들",
            BuiltInWorkspace.Widgets.Overrides => "오버라이드",
            BuiltInWorkspace.Widgets.Mdi => "MDI",
            BuiltInWorkspace.Widgets.Macros => TryResource("Macro_Editor_List", "매크로"),
            BuiltInWorkspace.Widgets.ThcMonitor => "THC 모니터",
            _ => _registry.Find(state.WidgetId) is { } d
                ? TryResource(d.TitleResourceKey, state.WidgetId)
                : state.WidgetId,
        };
    }

    /// <inheritdoc />
    public void ClearCache() => _cache.Clear();

    private static FrameworkElement CreateView(WidgetInstanceState state, MainViewModel vm) =>
        state.WidgetId switch
        {
            BuiltInWorkspace.Widgets.ToolpathViewer => new ToolpathView { DataContext = vm.GCodeViewer, Margin = new Thickness(4) },
            BuiltInWorkspace.Widgets.GCodeList => new GCodeListView { DataContext = vm.GCodeList, Margin = new Thickness(4) },
            BuiltInWorkspace.Widgets.Console => new ConsoleView { DataContext = vm.Console, Margin = new Thickness(4) },
            BuiltInWorkspace.Widgets.DroJog => CreateDroJogView(vm),
            BuiltInWorkspace.Widgets.Coolant => new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new CoolantPanelView { DataContext = vm.Status, Margin = new Thickness(4) } },
            BuiltInWorkspace.Widgets.Spindle => new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new SpindlePanelView { DataContext = vm.Status, Margin = new Thickness(4) } },
            BuiltInWorkspace.Widgets.Overrides => new OverrideView { DataContext = vm.Status.Overrides, Margin = new Thickness(4) },
            BuiltInWorkspace.Widgets.Mdi => new MDIView { DataContext = vm.MDI, Margin = new Thickness(4) },
            BuiltInWorkspace.Widgets.Macros => new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new MacroExecuteView { DataContext = vm.MacroExecute, Margin = new Thickness(4) } },
            BuiltInWorkspace.Widgets.ThcMonitor => new THCMonitorView { DataContext = vm.THCMonitor, Margin = new Thickness(4) },
            _ => new TextBlock
            {
                Text = $"Unknown widget: {state.WidgetId}",
                Margin = new Thickness(8),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
            },
        };

    private static FrameworkElement CreateDroJogView(MainViewModel vm) =>
        new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new UnifiedJogDroStripView { DataContext = vm },
            Padding = new Thickness(2),
        };

    private static string TryResource(string key, string fallback) =>
        Application.Current?.TryFindResource(key) as string ?? fallback;
}
