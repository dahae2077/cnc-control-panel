namespace GrblPilot.UI.Features.Workspace;

/// <summary>
/// Stable IDs for the built-in widgets and workspace presets shipped with GrblPilot.
/// </summary>
public static class BuiltInWorkspace
{
    public static class Widgets
    {
        public const string ToolpathViewer = "viewer.toolpath";
        public const string GCodeList = "program.gcode";
        public const string Console = "console.log";
        public const string DroJog = "machine.dro-jog";
        public const string Coolant = "machine.coolant";
        public const string Spindle = "machine.spindle";
        public const string Overrides = "machine.overrides";
        public const string Mdi = "machine.mdi";
        public const string Macros = "macro.execute";
        public const string ThcMonitor = "monitor.thc";
    }

    public static class Presets
    {
        public const string Default = "builtin.default";
        public const string ViewerFocus = "builtin.viewer-focus";
    }

    public static class DroJogTemplates
    {
        public const string InlineStrip = "inline-strip";
    }

    /// <summary>Creates the built-in presets offered out of the box.</summary>
    public static IReadOnlyList<WorkspacePreset> CreateBuiltInPresets() =>
    [
        CreateDefaultPreset(Presets.Default, "기본 통합형", DroJogTemplates.InlineStrip),
        CreateViewerFocusPreset(),
    ];

    private static WorkspacePreset CreateDefaultPreset(string presetId, string displayName, string droJogTemplate) =>
        new()
        {
            PresetId = presetId,
            DisplayName = displayName,
            IsBuiltIn = true,
            Layout = new WorkspaceLayout
            {
                SchemaVersion = WorkspaceLayout.CurrentSchemaVersion,
                ActivePresetId = presetId,
                Root = new SplitNode
                {
                    NodeId = "root-split",
                    Orientation = DockOrientation.Horizontal,
                    Sizes = [0.76, 0.24],
                    Children =
                    [
                        new SplitNode
                        {
                            NodeId = "main-area",
                            Orientation = DockOrientation.Vertical,
                            Sizes = [0.72, 0.28],
                            Children =
                            [
                                new SplitNode
                                {
                                    NodeId = "program-split",
                                    Orientation = DockOrientation.Horizontal,
                                    Sizes = [0.5, 0.5],
                                    Children =
                                    [
                                        SingleTab("viewer-pane", $"{Widgets.ToolpathViewer}#1"),
                                        SingleTab("gcode-pane", $"{Widgets.GCodeList}#1"),
                                    ],
                                },
                                SingleTab("console-pane", $"{Widgets.Console}#1"),
                            ],
                        },
                        new SplitNode
                        {
                            NodeId = "right-column",
                            Orientation = DockOrientation.Vertical,
                            Sizes = [0.68, 0.32],
                            Children =
                            [
                                new TabGroupNode
                                {
                                    NodeId = "operator-tabs",
                                    WidgetInstanceIds =
                                    [
                                        $"{Widgets.DroJog}#1",
                                        $"{Widgets.Overrides}#1",
                                    ],
                                    ActiveWidgetInstanceId = $"{Widgets.DroJog}#1",
                                },
                                new TabGroupNode
                                {
                                    NodeId = "command-tabs",
                                    WidgetInstanceIds =
                                    [
                                        $"{Widgets.Mdi}#1",
                                        $"{Widgets.Coolant}#1",
                                        $"{Widgets.Spindle}#1",
                                        $"{Widgets.Macros}#1",
                                    ],
                                    ActiveWidgetInstanceId = $"{Widgets.Mdi}#1",
                                },
                            ],
                        },
                    ],
                },
                Widgets = CreateStandardWidgets(droJogTemplate),
            },
        };

    private static WorkspacePreset CreateViewerFocusPreset() => new()
    {
        PresetId = Presets.ViewerFocus,
        DisplayName = "3D 뷰어 집중형",
        IsBuiltIn = true,
        Layout = new WorkspaceLayout
        {
            SchemaVersion = WorkspaceLayout.CurrentSchemaVersion,
            ActivePresetId = Presets.ViewerFocus,
            Root = new SplitNode
            {
                NodeId = "root-split",
                Orientation = DockOrientation.Horizontal,
                Sizes = [0.80, 0.20],
                Children =
                [
                    new SplitNode
                    {
                        NodeId = "main-area",
                        Orientation = DockOrientation.Vertical,
                        Sizes = [0.76, 0.24],
                        Children =
                        [
                            SingleTab("viewer-pane", $"{Widgets.ToolpathViewer}#1"),
                            new TabGroupNode
                            {
                                NodeId = "bottom-tabs",
                                WidgetInstanceIds =
                                [
                                    $"{Widgets.GCodeList}#1",
                                    $"{Widgets.Console}#1",
                                ],
                                ActiveWidgetInstanceId = $"{Widgets.GCodeList}#1",
                            },
                        ],
                    },
                    new SplitNode
                    {
                        NodeId = "right-column",
                        Orientation = DockOrientation.Vertical,
                        Sizes = [0.72, 0.28],
                        Children =
                        [
                            SingleTab("operator-tabs", $"{Widgets.DroJog}#1"),
                            new TabGroupNode
                            {
                                NodeId = "command-tabs",
                                WidgetInstanceIds =
                                [
                                    $"{Widgets.Mdi}#1",
                                    $"{Widgets.Overrides}#1",
                                    $"{Widgets.Coolant}#1",
                                    $"{Widgets.Spindle}#1",
                                    $"{Widgets.Macros}#1",
                                ],
                                ActiveWidgetInstanceId = $"{Widgets.Mdi}#1",
                            },
                        ],
                    },
                ],
            },
            Widgets = CreateStandardWidgets(DroJogTemplates.InlineStrip),
        },
    };

    private static TabGroupNode SingleTab(string nodeId, string instanceId) => new()
    {
        NodeId = nodeId,
        WidgetInstanceIds = [instanceId],
        ActiveWidgetInstanceId = instanceId,
    };

    private static Dictionary<string, WidgetInstanceState> CreateStandardWidgets(string droJogTemplate) =>
        new(StringComparer.Ordinal)
        {
            [$"{Widgets.ToolpathViewer}#1"] = new() { InstanceId = $"{Widgets.ToolpathViewer}#1", WidgetId = Widgets.ToolpathViewer, TemplateId = "standard" },
            [$"{Widgets.GCodeList}#1"] = new() { InstanceId = $"{Widgets.GCodeList}#1", WidgetId = Widgets.GCodeList, TemplateId = "standard" },
            [$"{Widgets.Console}#1"] = new() { InstanceId = $"{Widgets.Console}#1", WidgetId = Widgets.Console, TemplateId = "standard" },
            [$"{Widgets.DroJog}#1"] = new() { InstanceId = $"{Widgets.DroJog}#1", WidgetId = Widgets.DroJog, TemplateId = droJogTemplate },
            [$"{Widgets.Coolant}#1"] = new() { InstanceId = $"{Widgets.Coolant}#1", WidgetId = Widgets.Coolant, TemplateId = "standard" },
            [$"{Widgets.Spindle}#1"] = new() { InstanceId = $"{Widgets.Spindle}#1", WidgetId = Widgets.Spindle, TemplateId = "standard" },
            [$"{Widgets.Overrides}#1"] = new() { InstanceId = $"{Widgets.Overrides}#1", WidgetId = Widgets.Overrides, TemplateId = "standard" },
            [$"{Widgets.Mdi}#1"] = new() { InstanceId = $"{Widgets.Mdi}#1", WidgetId = Widgets.Mdi, TemplateId = "standard" },
            [$"{Widgets.Macros}#1"] = new() { InstanceId = $"{Widgets.Macros}#1", WidgetId = Widgets.Macros, TemplateId = "list" },
            [$"{Widgets.ThcMonitor}#1"] = new() { InstanceId = $"{Widgets.ThcMonitor}#1", WidgetId = Widgets.ThcMonitor, TemplateId = "standard", IsVisible = false },
        };
}

/// <summary>Contributes all built-in main-screen widgets to <see cref="IWidgetRegistry"/>.</summary>
public sealed class BuiltInWidgetContributor : IWidgetContributor
{
    public void RegisterWidgets(IWidgetRegistry registry)
    {
        registry.Register(new WidgetDescriptor
        {
            Id = BuiltInWorkspace.Widgets.ToolpathViewer,
            TitleResourceKey = "Grbl_ProgramTab",
            Category = "Program",
            DefaultTemplateId = "standard",
            Templates =
            [
                new("standard", "Template_Standard"),
                new("compact", "Template_Compact"),
            ],
            MinWidth = 260,
            MinHeight = 180,
        });

        registry.Register(new WidgetDescriptor
        {
            Id = BuiltInWorkspace.Widgets.GCodeList,
            TitleResourceKey = "Grbl_ProgramTab",
            Category = "Program",
            DefaultTemplateId = "standard",
            Templates =
            [
                new("standard", "Template_Standard"),
                new("compact", "Template_Compact"),
            ],
            MinWidth = 220,
            MinHeight = 160,
        });

        registry.Register(new WidgetDescriptor
        {
            Id = BuiltInWorkspace.Widgets.Console,
            TitleResourceKey = "Grbl_ConsoleTab",
            Category = "Monitoring",
            DefaultTemplateId = "standard",
            Templates = [new("standard", "Template_Standard")],
            MinWidth = 220,
            MinHeight = 120,
        });

        registry.Register(new WidgetDescriptor
        {
            Id = BuiltInWorkspace.Widgets.DroJog,
            TitleResourceKey = "App_LayoutStripTitle",
            Category = "Machine",
            DefaultTemplateId = BuiltInWorkspace.DroJogTemplates.InlineStrip,
            Templates =
            [
                new(BuiltInWorkspace.DroJogTemplates.InlineStrip, "App_LayoutStripTitle", "App_LayoutStripDesc"),
            ],
            MinWidth = 280,
            MinHeight = 240,
        });

        registry.Register(new WidgetDescriptor
        {
            Id = BuiltInWorkspace.Widgets.Coolant,
            TitleResourceKey = "Coolant_Title",
            Category = "Control",
            DefaultTemplateId = "standard",
            Templates = [new("standard", "Template_Standard")],
            MinWidth = 140,
            MinHeight = 90,
        });

        registry.Register(new WidgetDescriptor
        {
            Id = BuiltInWorkspace.Widgets.Spindle,
            TitleResourceKey = "Spindle_Title",
            Category = "Control",
            DefaultTemplateId = "standard",
            Templates = [new("standard", "Template_Standard")],
            MinWidth = 140,
            MinHeight = 90,
        });

        registry.Register(new WidgetDescriptor
        {
            Id = BuiltInWorkspace.Widgets.Overrides,
            TitleResourceKey = "Override_Title",
            Category = "Control",
            DefaultTemplateId = "standard",
            Templates = [new("standard", "Template_Standard")],
            MinWidth = 240,
            MinHeight = 100,
        });

        registry.Register(new WidgetDescriptor
        {
            Id = BuiltInWorkspace.Widgets.Mdi,
            TitleResourceKey = "MDI_Title",
            Category = "Control",
            DefaultTemplateId = "standard",
            Templates = [new("standard", "Template_Standard")],
            MinWidth = 220,
            MinHeight = 80,
        });

        registry.Register(new WidgetDescriptor
        {
            Id = BuiltInWorkspace.Widgets.Macros,
            TitleResourceKey = "Macro_Editor_List",
            Category = "Control",
            DefaultTemplateId = "list",
            Templates =
            [
                new("list", "Template_Standard"),
                new("grid-touch", "Template_Compact"),
            ],
            MinWidth = 200,
            MinHeight = 120,
        });

        registry.Register(new WidgetDescriptor
        {
            Id = BuiltInWorkspace.Widgets.ThcMonitor,
            TitleResourceKey = "THC_Title",
            Category = "Monitoring",
            DefaultTemplateId = "standard",
            Templates = [new("standard", "Template_Standard")],
            MinWidth = 240,
            MinHeight = 120,
        });
    }
}
