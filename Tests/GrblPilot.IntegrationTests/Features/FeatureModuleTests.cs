using GrblPilot.Core.Extensions;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Macros;
using GrblPilot.Core.Milling;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Features;
using GrblPilot.UI.Extensions;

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
using GrblPilot.UI.Features.Tools;
using GrblPilot.UI.Features.ToolWindows;
using GrblPilot.UI.Features.Updates;
using GrblPilot.UI.Features.Viewer;
using GrblPilot.UI.Features.Workspace;

namespace GrblPilot.IntegrationTests.Features;

/// <summary>
/// Pins the feature-module boundary. Each feature owns its ViewModels and registers them itself, so a
/// feature can be composed on its own instead of only through the whole application.
/// No feature depends on another feature's ViewModel — the one
/// that used to (the application menu) moved to the shell.
/// </summary>
/// <remarks>
/// Composed through the <b>UI layer</b> (<c>AddGrblPilotUI</c>) rather than a UI head: the modules and
/// their ViewModels live there, and the head only adds the services a window needs. That keeps these
/// tests free of any UI framework — the head itself is covered by the UI scenario suite.
/// </remarks>
public class FeatureModuleTests
{
    /// <summary>
    /// The contract: which feature owns which ViewModels. Written out by hand so the test fails when
    /// a module silently starts owning something else — the map is the specification, not a copy of
    /// the code. <c>Shell/</c> ViewModels (<c>MainViewModel</c>, <c>ToolWindowsViewModel</c>) are not
    /// features and belong to no entry here.
    /// </summary>
    private static readonly Dictionary<string, Type[]> OwnedViewModels = new()
    {
        ["Connection"] = [typeof(ConnectionViewModel)],
        ["MachineStatus"] =
        [
            typeof(StatusViewModel), typeof(DroViewModel),
            typeof(OverrideViewModel), typeof(THCMonitorViewModel),
        ],
        ["Jog"] = [typeof(JogViewModel)],
        ["Probing"] = [typeof(ProbingViewModel)],
        ["Job"] =
        [
            typeof(JobViewModel), typeof(GCodeListViewModel), typeof(JobParametersViewModel),
            typeof(JobEtaViewModel), typeof(ToolChangePromptViewModel),
        ],
        ["Mdi"] = [typeof(MDIViewModel)],
        ["Macro"] = [typeof(MacroExecuteViewModel), typeof(MacroEditorViewModel)],
        ["Console"] = [typeof(ConsoleViewModel)],
        ["Offsets"] = [typeof(OffsetViewModel)],
        ["Tools"] = [typeof(ToolViewModel)],
        ["Lathe"] =
        [
            typeof(LatheViewModel), typeof(LatheSequenceViewModel), typeof(LatheConversationViewModel),
            typeof(LatheParametersViewModel), typeof(LathePaletteViewModel), typeof(LatheMachineViewModel),
            typeof(LatheScriptViewModel), typeof(LatheRunViewModel),
        ],
        ["Milling"] = [typeof(MillingViewModel)],
        ["Settings"] = [typeof(SettingsViewModel), typeof(StepperCalibrationViewModel)],
        ["AppConfig"] = [typeof(AppConfigViewModel), typeof(LanguageViewModel)],
        ["Updates"] = [typeof(UpdatesViewModel), typeof(FirmwareUpdatesViewModel)],
        ["Viewer"] = [typeof(GCodeViewerViewModel), typeof(GCodeViewerConfigViewModel)],
        ["Workspace"] = [typeof(WorkspaceHostViewModel)],
        ["ToolWindows"] =
        [
            typeof(AboutViewModel), typeof(DebugWindowViewModel), typeof(PortDialogViewModel),
        ],
    };

    /// <summary>
    /// The contracts a feature provides besides its own ViewModels — data the rest of the app reads
    /// through the shared layer. Declared for the same reason as the map above: a module that starts
    /// providing something else has to fail this test rather than pass quietly.
    /// </summary>
    private static readonly Dictionary<string, Type[]> ProvidedContracts = new()
    {
        // A program's G43 H… reads the tool table. The controller reports its work offsets, not the
        // lengths of the tools, so the panel that owns the table is what the viewer asks.
        ["Tools"] = [typeof(IToolLengthSource)],

        // The macros the operator defined, kept between runs. The panel and the editor work on one
        // set, so the feature that owns them is the one that says where they are kept — and a head
        // without a disk still gets the in-memory default rather than a panel that cannot be built.
        ["Macro"] = [typeof(IMacroStore)],

        // The milling console's own: the tables a recommendation is read from, the recommendation, and
        // the words a step is said back with. They are Core types the console is handed, so they are
        // provided rather than owned as ViewModels — and a head without them gets no console at all.
        ["Milling"] = [typeof(IMillingLibrary), typeof(MillingAdvisor), typeof(IMillingNarrator)],

        // The docking workspace's framework-agnostic layout store, widget registry, and service.
        ["Workspace"] =
        [
            typeof(ILayoutStore), typeof(IWidgetContributor),
            typeof(IWidgetRegistry), typeof(IWorkspaceLayoutService),
        ],
    };

    [Fact]
    public void TheModuleList_HoldsExactlyTheKnownFeatures()
    {
        FeatureModules.All.Select(module => module.Name)
            .Should().BeEquivalentTo(OwnedViewModels.Keys,
                "every feature module must be listed, and no extra module may appear");
    }

    [Fact]
    public void EveryModule_RegistersExactlyWhatItOwns()
    {
        foreach (IFeatureModule module in FeatureModules.All)
        {
            var services = new ServiceCollection();

            module.Register(services);

            Type[] expected = [.. OwnedViewModels[module.Name],
                                  .. ProvidedContracts.GetValueOrDefault(module.Name, [])];

            services.Select(descriptor => descriptor.ServiceType)
                .Should().BeEquivalentTo(expected,
                    $"the '{module.Name}' module registers exactly the ViewModels and contracts it " +
                    "owns and nothing else");
        }
    }

    [Fact]
    public void NoViewModel_IsOwnedByTwoFeatures()
    {
        OwnedViewModels.SelectMany(pair => pair.Value)
            .Should().OnlyHaveUniqueItems("a ViewModel belongs to exactly one feature");
    }

    /// <summary>
    /// Every feature composes on its own — the shared layer plus that one module, and nothing else. A
    /// feature that reached for another feature's ViewModel would fail here, which is what keeps
    /// "individually testable" true rather than aspirational.
    /// </summary>
    [Fact]
    public void EachFeature_ComposesOnItsOwn()
    {
        foreach (IFeatureModule module in FeatureModules.All)
        {
            var services = SharedComposition.Create();
            services.AddGrblPilotUI([module]);

            using ServiceProvider provider = services.BuildServiceProvider();

            foreach (Type viewModel in OwnedViewModels[module.Name])
            {
                provider.GetService(viewModel).Should().NotBeNull(
                    $"'{module.Name}' must compose without any other feature registered " +
                    $"(missing: {viewModel.Name})");
            }

            foreach (Type contract in ProvidedContracts.GetValueOrDefault(module.Name, []))
            {
                provider.GetService(contract).Should().NotBeNull(
                    $"'{module.Name}' must provide '{contract.Name}' on its own as well");
            }
        }
    }

    /// <summary>Every feature ViewModel resolves from the shared composition root.</summary>
    [Fact]
    public void EveryFeatureViewModel_ResolvesFromTheSharedContainer()
    {
        var services = SharedComposition.Create();

        using ServiceProvider provider = services.BuildServiceProvider();

        foreach (Type viewModel in OwnedViewModels.Values.SelectMany(types => types))
        {
            provider.GetService(viewModel).Should().NotBeNull(
                $"{viewModel.Name} must resolve from AddGrblPilotUI()");
        }
    }

    /// <summary>
    /// The tool table the viewer reads is the tools panel's own: asking for
    /// <see cref="IToolLengthSource"/> from the whole application has to give the panel, not Core's
    /// empty default.
    /// </summary>
    [Fact]
    public void TheToolLengthSource_IsTheToolsPanelsTable()
    {
        var services = SharedComposition.Create();

        using ServiceProvider provider = services.BuildServiceProvider();

        provider.GetRequiredService<IToolLengthSource>()
            .Should().BeSameAs(provider.GetRequiredService<ToolViewModel>());
    }
}
