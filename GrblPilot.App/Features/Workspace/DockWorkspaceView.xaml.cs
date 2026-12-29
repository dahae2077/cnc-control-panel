using System.Windows.Controls;
using GrblPilot.App.Controls.Docking;
using GrblPilot.UI.Features.Workspace;
using GrblPilot.UI.Shell;

namespace GrblPilot.App.Features.Workspace;

/// <summary>Thin host view wrapping <see cref="DockHostControl"/>.</summary>
public partial class DockWorkspaceView : UserControl
{
    public DockWorkspaceView()
    {
        InitializeComponent();
    }

    public void Initialize(
        IWorkspaceLayoutService layoutService,
        IWidgetRegistry registry,
        IWidgetViewFactory viewFactory,
        MainViewModel mainViewModel)
    {
        Host.Initialize(layoutService, registry, viewFactory, mainViewModel);
    }
}
