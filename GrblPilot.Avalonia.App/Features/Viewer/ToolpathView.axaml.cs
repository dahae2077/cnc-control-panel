using Avalonia.Controls;
using Avalonia.Input;
using GrblPilot.Avalonia.App.Controls;
using GrblPilot.UI.Shell;

namespace GrblPilot.Avalonia.App.Features.Viewer;

/// <summary>
/// Hosts the toolpath canvas and its toolbar.
/// </summary>
/// <remarks>
/// The only logic here is the wiring the view owns: a file dropped on the canvas is loaded the
/// same way the program list loads one, through the job runner, so the rest of the app follows
/// along. Everything else is bound in XAML.
/// </remarks>
public partial class ToolpathView : UserControl
{
    public ToolpathView()
    {
        InitializeComponent();

        Viewport.FileDropped += OnFileDropped;
    }

    private void OnFileDropped(object? sender, string path)
    {
        // The job view model owns file loading; find it through the window's data context.
        if (TopLevel.GetTopLevel(this) is { DataContext: MainViewModel main })
            main.Job.LoadFileCommand.Execute(path);
    }
}
