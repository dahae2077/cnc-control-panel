using Avalonia.Headless.XUnit;
using GrblPilot.Avalonia.App.Extensions;
using GrblPilot.Core.Extensions;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Features;
using GrblPilot.UI.Extensions;
using Microsoft.Extensions.Hosting;

using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Features.Console;
using GrblPilot.UI.Features.Converters;
using GrblPilot.UI.Features.Goto;
using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Features.Jog;
using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Features.Macros;
using GrblPilot.UI.Features.Mdi;
using GrblPilot.UI.Features.Offsets;
using GrblPilot.UI.Features.Outline;
using GrblPilot.UI.Features.Settings;
using GrblPilot.UI.Features.Tools;
using GrblPilot.UI.Features.ToolWindows;
using GrblPilot.UI.Features.Viewer;
using GrblPilot.UI.Features.Wizards;
using GrblPilot.UI.Features.WorkParameters;

namespace GrblPilot.IntegrationTests.Features;

/// <summary>
/// Pins the feature-module boundary. Each feature owns its ViewModels and registers them itself,
/// so a feature can be composed on its own instead of only through the whole application
/// (docs/feature-modules-redesign.md).
/// </summary>
public class FeatureModuleTests
{
    /// <summary>
    /// The contract: which feature owns which ViewModels. Written out by hand so the test fails when
    /// a module silently starts owning something else — the map is the specification, not a copy of
    /// the code.
    /// </summary>
    private static readonly Dictionary<string, Type[]> OwnedViewModels = new()
    {
        ["Connection"] = [typeof(ConnectionViewModel)],
        ["MachineStatus"] = [typeof(StatusViewModel), typeof(MachinePositionViewModel), typeof(THCMonitorViewModel)],
        ["Jog"] = [typeof(JogViewModel)],
        ["Job"] = [typeof(JobViewModel), typeof(GCodeListViewModel), typeof(JobParametersViewModel)],
        ["Mdi"] = [typeof(MDIViewModel)],
        ["Macro"] = [typeof(MacroExecuteViewModel), typeof(MacroEditorViewModel)],
        ["Goto"] = [typeof(GotoViewModel)],
        ["Outline"] = [typeof(OutlineViewModel)],
        ["WorkParameters"] = [typeof(WorkParametersViewModel)],
        ["Console"] = [typeof(ConsoleViewModel)],
        ["Offsets"] = [typeof(OffsetViewModel)],
        ["Tools"] = [typeof(ToolViewModel)],
        ["Settings"] = [typeof(SettingsViewModel)],
        ["AppConfig"] = [typeof(AppConfigViewModel), typeof(LanguageViewModel)],
        ["Viewer"] = [typeof(GCodeViewerViewModel), typeof(GCodeViewerConfigViewModel)],
        ["ToolWindows"] =
        [
            typeof(ToolWindowsViewModel), typeof(AboutViewModel), typeof(ErrorsAndAlarmsViewModel),
            typeof(PIDLogViewModel), typeof(StepperCalibrationViewModel), typeof(TrinamicViewModel),
            typeof(PortDialogViewModel),
        ],
        ["Wizards"] = [typeof(LatheWizardsViewModel), typeof(DragKnifeViewModel), typeof(CameraViewModel)],
        ["Converters"] =
        [
            typeof(ExcellonConverterViewModel), typeof(HpglConverterViewModel), typeof(GCodeRotateViewModel),
            typeof(GCodeWrapViewModel), typeof(NumericFieldViewModel), typeof(NumericComboBoxViewModel),
            typeof(LEDControlViewModel),
        ],
    };

    /// <summary>
    /// The only feature-to-feature coupling left: the tool-window menu injects the ViewModels of the
    /// dialogs it opens, two of which belong to other features. Declared here so it is visible —
    /// removing it (a navigation abstraction that resolves a dialog by type) is tracked in
    /// docs/feature-modules-redesign.md §4.
    /// </summary>
    private static readonly Dictionary<string, string[]> DependsOn = new()
    {
        ["ToolWindows"] = ["Connection", "AppConfig"],
    };

    [Fact]
    public void TheModuleList_HoldsExactlyTheKnownFeatures()
    {
        FeatureModules.All.Select(module => module.Name)
            .Should().BeEquivalentTo(OwnedViewModels.Keys,
                "every feature module must be listed, and no extra module may appear");
    }

    [Fact]
    public void EveryModule_RegistersExactlyItsOwnViewModels()
    {
        foreach (IFeatureModule module in FeatureModules.All)
        {
            var services = new ServiceCollection();

            module.Register(services);

            services.Select(descriptor => descriptor.ServiceType)
                .Should().BeEquivalentTo(OwnedViewModels[module.Name],
                    $"the '{module.Name}' module registers exactly the ViewModels it owns and nothing else");
        }
    }

    [Fact]
    public void NoViewModel_IsOwnedByTwoFeatures()
    {
        OwnedViewModels.SelectMany(pair => pair.Value)
            .Should().OnlyHaveUniqueItems("a ViewModel belongs to exactly one feature");
    }

    /// <summary>
    /// A whole feature — the real host services plus that one module (and the features it declares
    /// it depends on) — resolves on its own. That is what makes a feature individually testable: it
    /// does not need the rest of the application standing.
    /// </summary>
    [AvaloniaFact]
    public void EachFeature_ComposesOnItsOwn()
    {
        foreach (IFeatureModule module in FeatureModules.All)
        {
            IFeatureModule[] composition =
            [
                .. FeatureModules.All.Where(dependency => Declares(module.Name, dependency.Name)),
                module,
            ];

            using IHost host = Host.CreateDefaultBuilder([])
                .ConfigureServices((_, services) => services
                    .AddGrblPilotCore()
                    .AddGrblPilotInfrastructure()
                    .AddGrblPilotAvaloniaHost()
                    .AddGrblPilotUI(composition))
                .Build();

            foreach (Type viewModel in OwnedViewModels[module.Name])
            {
                host.Services.GetService(viewModel).Should().NotBeNull(
                    $"'{module.Name}' must compose without the unrelated features registered " +
                    $"(missing: {viewModel.Name})");
            }
        }
    }

    /// <summary>Every feature ViewModel resolves from the production composition root.</summary>
    [AvaloniaFact]
    public void EveryFeatureViewModel_ResolvesFromTheProductionContainer()
    {
        using IHost host = Host.CreateDefaultBuilder([])
            .ConfigureServices((_, services) => services.AddGrblPilotAvaloniaApp())
            .Build();

        foreach (Type viewModel in OwnedViewModels.Values.SelectMany(types => types))
        {
            host.Services.GetService(viewModel).Should().NotBeNull(
                $"{viewModel.Name} must resolve from AddGrblPilotAvaloniaApp()");
        }
    }

    /// <summary>True when <paramref name="feature"/> declares <paramref name="dependency"/>.</summary>
    private static bool Declares(string feature, string dependency) =>
        DependsOn.TryGetValue(feature, out string[]? dependencies)
        && dependencies.Contains(dependency);
}
