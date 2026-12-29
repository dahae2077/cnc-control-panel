using System.Windows;
using GrblPilot.UI.Features.Workspace;
using GrblPilot.UI.Shell;

namespace GrblPilot.App.Controls.Docking;

/// <summary>
/// Resolves a widget instance into its WPF view, caching instances so reparenting across splits,
/// tabs, and floating windows preserves scroll position and 3D viewer state.
/// </summary>
public interface IWidgetViewFactory
{
    /// <summary>Returns the cached or newly created WPF element for <paramref name="state"/>.</summary>
    FrameworkElement GetOrCreateView(WidgetInstanceState state, MainViewModel mainViewModel);

    /// <summary>Resolves a human-readable header title for a widget tab.</summary>
    string GetWidgetTitle(WidgetInstanceState state);

    /// <summary>Clears cached views (for example on shutdown).</summary>
    void ClearCache();
}
