using GrblPilot.Core.Extensions;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Features;
using GrblPilot.UI.Extensions;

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
/// Pins the feature-module boundary. Each feature owns its ViewModels and registers them itself, so a
/// feature can be composed on its own instead of only through the whole application
/// (docs/feature-modules-redesign.md). No feature depends on another feature's ViewModel — the one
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
            typeof(StatusViewModel), typeof(OverrideViewModel),
            typeof(MachinePositionViewModel), typeof(THCMonitorViewModel),
        ],
        ["Jog"] = [typeof(JogViewModel)],
        ["Job"] =
        [
            typeof(JobViewModel), typeof(GCodeListViewModel), typeof(JobParametersViewModel),
            typeof(ToolChangePromptViewModel),
        ],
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
            typeof(AboutViewModel), typeof(ErrorsAndAlarmsViewModel), typeof(PIDLogViewModel),
            typeof(StepperCalibrationViewModel), typeof(TrinamicViewModel), typeof(PortDialogViewModel),
        ],
        ["Wizards"] = [typeof(LatheWizardsViewModel), typeof(DragKnifeViewModel), typeof(CameraViewModel)],
        ["Converters"] =
        [
            typeof(ExcellonConverterViewModel), typeof(HpglConverterViewModel), typeof(GCodeRotateViewModel),
            typeof(GCodeWrapViewModel), typeof(NumericFieldViewModel), typeof(NumericComboBoxViewModel),
            typeof(LEDControlViewModel),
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
}
