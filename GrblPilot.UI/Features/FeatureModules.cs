/*
 * FeatureModules.cs - part of ioSender UI library
 *
 * The explicit list of feature modules that make up the application UI.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Features.Console;
using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Features.Jog;
using GrblPilot.UI.Features.Lathe;
using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Features.Macros;
using GrblPilot.UI.Features.Mdi;
using GrblPilot.UI.Features.Milling;
using GrblPilot.UI.Features.Offsets;
using GrblPilot.UI.Features.Probing;
using GrblPilot.UI.Features.Settings;
using GrblPilot.UI.Features.ToolWindows;
using GrblPilot.UI.Features.Tools;
using GrblPilot.UI.Features.Updates;
using GrblPilot.UI.Features.Viewer;
using GrblPilot.UI.Features.Workspace;

namespace GrblPilot.UI.Features;

/// <summary>
/// The one place that lists every feature module.
/// <para>
/// The list is explicit rather than discovered by reflection: the set of features stays greppable,
/// and a feature cannot start registering itself by appearing in a folder. Adding a feature means
/// adding its module here — nothing else in the composition root changes.
/// </para>
/// </summary>
public static class FeatureModules
{
    /// <summary>Every feature module, in registration order.</summary>
    public static IReadOnlyList<IFeatureModule> All { get; } =
    [
        new ConnectionFeature(),
        new MachineStatusFeature(),
        new JogFeature(),
        new ProbingFeature(),
        new JobFeature(),
        new MdiFeature(),
        new MacroFeature(),
        new ConsoleFeature(),
        new OffsetsFeature(),
        new ToolsFeature(),
        new LatheFeature(),
        new MillingFeature(),
        new SettingsFeature(),
        new AppConfigFeature(),
        new UpdatesFeature(),
        new ViewerFeature(),
        new WorkspaceFeature(),
        new ToolWindowsFeature(),
    ];
}
