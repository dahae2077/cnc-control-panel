using System.Text.Json;
using GrblPilot.UI.Features.Workspace;

namespace GrblPilot.IntegrationTests;

public sealed class WorkspaceLayoutTests
{
    private static WidgetRegistry CreateRegistry()
    {
        var registry = new WidgetRegistry();
        registry.Register(new WidgetDescriptor
        {
            Id = "viewer.toolpath",
            TitleResourceKey = "Grbl_ProgramTab",
            Category = "Program",
            DefaultTemplateId = "standard",
            Templates =
            [
                new("standard", "Template_Standard"),
                new("compact", "Template_Compact"),
            ],
            MinWidth = 240,
            MinHeight = 180,
        });
        registry.Register(new WidgetDescriptor
        {
            Id = "program.gcode",
            TitleResourceKey = "Grbl_ProgramTab",
            Category = "Program",
            DefaultTemplateId = "standard",
            Templates = [new("standard", "Template_Standard")],
        });
        registry.Register(new WidgetDescriptor
        {
            Id = "console.log",
            TitleResourceKey = "Grbl_ConsoleTab",
            Category = "Monitoring",
            DefaultTemplateId = "standard",
            Templates = [new("standard", "Template_Standard")],
        });
        registry.Register(new WidgetDescriptor
        {
            Id = "control.jobBar",
            TitleResourceKey = "Job_CycleStart",
            Category = "Control",
            DefaultTemplateId = "standard",
            Templates = [new("standard", "Template_Standard")],
            CanClose = false,
            CanFloat = false,
            IsSafetyPinned = true,
        });
        return registry;
    }

    private static WorkspacePreset CreateDefaultPreset() => new()
    {
        PresetId = "builtin.default",
        DisplayName = "Default",
        IsBuiltIn = true,
        Layout = new WorkspaceLayout
        {
            SchemaVersion = WorkspaceLayout.CurrentSchemaVersion,
            ActivePresetId = "builtin.default",
            Root = new SplitNode
            {
                NodeId = "root-split",
                Orientation = DockOrientation.Horizontal,
                Sizes = [0.7, 0.3],
                Children =
                [
                    new TabGroupNode
                    {
                        NodeId = "center-tabs",
                        WidgetInstanceIds = ["viewer.toolpath#1", "console.log#1"],
                        ActiveWidgetInstanceId = "viewer.toolpath#1",
                    },
                    new TabGroupNode
                    {
                        NodeId = "right-tabs",
                        WidgetInstanceIds = ["program.gcode#1", "control.jobBar#1"],
                        ActiveWidgetInstanceId = "program.gcode#1",
                    },
                ],
            },
            Widgets = new Dictionary<string, WidgetInstanceState>(StringComparer.Ordinal)
            {
                ["viewer.toolpath#1"] = new() { InstanceId = "viewer.toolpath#1", WidgetId = "viewer.toolpath", TemplateId = "standard" },
                ["console.log#1"] = new() { InstanceId = "console.log#1", WidgetId = "console.log", TemplateId = "standard" },
                ["program.gcode#1"] = new() { InstanceId = "program.gcode#1", WidgetId = "program.gcode", TemplateId = "standard" },
                ["control.jobBar#1"] = new() { InstanceId = "control.jobBar#1", WidgetId = "control.jobBar", TemplateId = "standard" },
            },
        },
    };

    private sealed class InMemoryLayoutStore : ILayoutStore
    {
        public WorkspaceLayout? Active { get; set; }
        public Dictionary<string, WorkspacePreset> Presets { get; } = new(StringComparer.Ordinal);

        public WorkspaceLayout? LoadActive() => Active?.Clone();
        public void SaveActive(WorkspaceLayout layout) => Active = layout.Clone();
        public IReadOnlyList<WorkspacePreset> ListPresets() => Presets.Values.ToList();
        public WorkspacePreset? LoadPreset(string presetId) => Presets.GetValueOrDefault(presetId);
        public void SavePreset(WorkspacePreset preset) => Presets[preset.PresetId] = preset;
        public bool DeletePreset(string presetId) => Presets.Remove(presetId);
    }

    [Fact]
    public void DockWidget_SplitRight_CreatesNestedSplitAndNormalizesWeights()
    {
        var store = new InMemoryLayoutStore();
        var service = new WorkspaceLayoutService(CreateRegistry(), store, [CreateDefaultPreset()]);

        bool ok = service.DockWidget("console.log#1", "right-tabs", DockPosition.Bottom);

        ok.Should().BeTrue();
        var root = service.Current.Root.Should().BeOfType<SplitNode>().Subject;
        root.Sizes.Sum().Should().BeApproximately(1.0, 1e-6);
        root.Children[0].Should().BeOfType<TabGroupNode>()
            .Which.WidgetInstanceIds.Should().Equal("viewer.toolpath#1");

        var rightSplit = root.Children[1].Should().BeOfType<SplitNode>().Subject;
        rightSplit.Orientation.Should().Be(DockOrientation.Vertical);
        rightSplit.Children[1].Should().BeOfType<TabGroupNode>()
            .Which.WidgetInstanceIds.Should().Equal("console.log#1");
    }

    [Fact]
    public void FloatWidget_MovesOutOfMainTree_AndBlocksSafetyPinnedWidget()
    {
        var store = new InMemoryLayoutStore();
        var service = new WorkspaceLayoutService(CreateRegistry(), store, [CreateDefaultPreset()]);

        service.FloatWidget("control.jobBar#1", 10, 10, 300, 100).Should().BeFalse();
        service.FloatWidget("console.log#1", 120, 80, 500, 350).Should().BeTrue();

        service.Current.FloatingWindows.Should().HaveCount(1);
        service.Current.FloatingWindows[0].Root.Should().BeOfType<TabGroupNode>()
            .Which.WidgetInstanceIds.Should().Equal("console.log#1");
    }

    [Fact]
    public void SetWidgetVisibility_SafetyPinnedCannotBeHidden_RegularCanHideAndRestore()
    {
        var store = new InMemoryLayoutStore();
        var service = new WorkspaceLayoutService(CreateRegistry(), store, [CreateDefaultPreset()]);

        service.SetWidgetVisibility("control.jobBar#1", false).Should().BeFalse();
        service.SetWidgetVisibility("console.log#1", false).Should().BeTrue();
        service.Current.Widgets["console.log#1"].IsVisible.Should().BeFalse();

        service.SetWidgetVisibility("console.log#1", true).Should().BeTrue();
        service.Current.Widgets["console.log#1"].IsVisible.Should().BeTrue();
    }

    [Fact]
    public void LayoutLock_BlocksStructuralMutations()
    {
        var store = new InMemoryLayoutStore();
        var service = new WorkspaceLayoutService(CreateRegistry(), store, [CreateDefaultPreset()]);

        service.SetLayoutLocked(true);

        service.DockWidget("console.log#1", "right-tabs", DockPosition.Left).Should().BeFalse();
        service.FloatWidget("console.log#1", 0, 0, 400, 300).Should().BeFalse();
        service.SetWidgetVisibility("console.log#1", false).Should().BeFalse();
        service.ResizeSplit("root-split", [0.5, 0.5]).Should().BeFalse();
    }

    [Fact]
    public void SetWidgetTemplate_And_Settings_PersistThroughJsonRoundTrip()
    {
        var store = new InMemoryLayoutStore();
        var service = new WorkspaceLayoutService(CreateRegistry(), store, [CreateDefaultPreset()]);

        service.SetWidgetTemplate("viewer.toolpath#1", "unknown").Should().BeFalse();
        service.SetWidgetTemplate("viewer.toolpath#1", "compact").Should().BeTrue();
        service.SetWidgetSetting("viewer.toolpath#1", "fontScale", JsonSerializer.SerializeToElement(1.25)).Should().BeTrue();
        service.Save();

        string json = JsonSerializer.Serialize(store.Active);
        var restored = JsonSerializer.Deserialize<WorkspaceLayout>(json);

        restored.Should().NotBeNull();
        restored!.Widgets["viewer.toolpath#1"].TemplateId.Should().Be("compact");
        restored.Widgets["viewer.toolpath#1"].Settings["fontScale"].GetDouble().Should().BeApproximately(1.25, 1e-6);
        restored.Root.Should().BeOfType<SplitNode>();
    }

    [Fact]
    public void ClampFloatingWindows_MovesOffScreenWindowIntoPrimaryMonitor()
    {
        var store = new InMemoryLayoutStore();
        var service = new WorkspaceLayoutService(CreateRegistry(), store, [CreateDefaultPreset()]);
        service.FloatWidget("console.log#1", 5000, 5000, 400, 300);

        service.ClampFloatingWindows([new WorkspaceMonitorRect(0, 0, 1920, 1080)]);

        FloatingWindowLayout win = service.Current.FloatingWindows[0];
        win.Left.Should().BeGreaterThanOrEqualTo(0);
        win.Top.Should().BeGreaterThanOrEqualTo(0);
        (win.Left + win.Width).Should().BeLessThanOrEqualTo(1920);
        (win.Top + win.Height).Should().BeLessThanOrEqualTo(1080);
    }

    [Fact]
    public void SaveAndApplyPreset_RoundTripsUserLayout()
    {
        var store = new InMemoryLayoutStore();
        var service = new WorkspaceLayoutService(CreateRegistry(), store, [CreateDefaultPreset()]);

        service.SetWidgetTemplate("viewer.toolpath#1", "compact");
        WorkspacePreset saved = service.SaveCurrentAsPreset("My Compact Layout");

        service.ResetToDefault();
        service.Current.Widgets["viewer.toolpath#1"].TemplateId.Should().Be("standard");

        service.ApplyPreset(saved.PresetId).Should().BeTrue();
        service.Current.Widgets["viewer.toolpath#1"].TemplateId.Should().Be("compact");
    }

    [Fact]
    public void Normalize_CollapsesSingleChildSplitAndRemovesEmptyGroups()
    {
        var layout = new WorkspaceLayout
        {
            Root = new SplitNode
            {
                NodeId = "outer",
                Orientation = DockOrientation.Horizontal,
                Sizes = [0.5, 0.5],
                Children =
                [
                    new TabGroupNode { NodeId = "empty", WidgetInstanceIds = [] },
                    new TabGroupNode { NodeId = "only", WidgetInstanceIds = ["viewer.toolpath#1"] },
                ],
            },
        };

        WorkspaceLayoutService.Normalize(layout);

        var root = layout.Root.Should().BeOfType<TabGroupNode>().Subject;
        root.NodeId.Should().Be("only");
        root.ActiveWidgetInstanceId.Should().Be("viewer.toolpath#1");
    }

    [Fact]
    public void BuiltInPresets_ReferenceOnlyRegisteredWidgetsAndTemplates()
    {
        var registry = new WidgetRegistry([new BuiltInWidgetContributor()]);
        var presets = BuiltInWorkspace.CreateBuiltInPresets();

        presets.Should().HaveCountGreaterThanOrEqualTo(2);

        foreach (WorkspacePreset preset in presets)
        {
            var service = new WorkspaceLayoutService(registry, new InMemoryLayoutStore(), [preset]);
            service.Current.Root.Should().NotBeNull($"preset '{preset.PresetId}' must have a root node");

            foreach (WidgetInstanceState widget in service.Current.Widgets.Values)
            {
                registry.Find(widget.WidgetId).Should().NotBeNull(
                    $"preset '{preset.PresetId}' references unregistered widget '{widget.WidgetId}'");
                registry.HasTemplate(widget.WidgetId, widget.TemplateId).Should().BeTrue(
                    $"preset '{preset.PresetId}' references unknown template '{widget.TemplateId}' for '{widget.WidgetId}'");
            }
        }
    }

    [Fact]
    public void WorkspaceHostViewModel_AutoLockDuringJob_ComputesEffectiveLock()
    {
        var registry = CreateRegistry();
        var service = new WorkspaceLayoutService(registry, new InMemoryLayoutStore(), [CreateDefaultPreset()]);
        var hostVm = new WorkspaceHostViewModel(service, registry);

        hostVm.IsEffectiveLocked.Should().BeFalse();

        hostVm.SetJobRunning(true);
        hostVm.IsEffectiveLocked.Should().BeTrue();

        hostVm.ToggleAutoLockDuringJobCommand.Execute(null);
        hostVm.IsEffectiveLocked.Should().BeFalse();

        hostVm.ToggleLayoutLockCommand.Execute(null);
        hostVm.IsEffectiveLocked.Should().BeTrue();
    }

    [Fact]
    public void WorkspaceHostViewModel_PersistsDockToggleInAppConfig()
    {
        var config = Substitute.For<GrblPilot.UI.Features.AppConfig.IAppConfigService>();
        config.GetBool("Workspace", "IsDockWorkspaceEnabled", false).Returns(false);
        config.GetBool("Workspace", "AutoLockDuringJob", true).Returns(true);

        var registry = CreateRegistry();
        var service = new WorkspaceLayoutService(registry, new InMemoryLayoutStore(), [CreateDefaultPreset()]);
        var hostVm = new WorkspaceHostViewModel(service, registry, config);

        hostVm.ToggleDockWorkspaceCommand.Execute(null);

        hostVm.IsDockWorkspaceEnabled.Should().BeTrue();
        config.Received(1).SetBool("Workspace", "IsDockWorkspaceEnabled", true);
        config.Received(1).Save();
    }

    [Fact]
    public void ImportPreset_ReplacesActiveLayoutWithImportedDefinition()
    {
        var store = new InMemoryLayoutStore();
        var service = new WorkspaceLayoutService(CreateRegistry(), store, [CreateDefaultPreset()]);
        var imported = CreateDefaultPreset().Layout.Clone();
        imported.Widgets["viewer.toolpath#1"].TemplateId = "compact";

        bool ok = service.ImportPreset(new WorkspacePreset
        {
            PresetId = "import.test",
            DisplayName = "Imported",
            Layout = imported,
        });

        ok.Should().BeTrue();
        service.Current.ActivePresetId.Should().Be("import.test");
        service.Current.Widgets["viewer.toolpath#1"].TemplateId.Should().Be("compact");
    }
}
