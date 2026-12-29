using System.Text.Json;
using System.Text.Json.Serialization;

namespace GrblPilot.UI.Features.Workspace;

/// <summary>Orientation of a <see cref="SplitNode"/>.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DockOrientation
{
    Horizontal = 0,
    Vertical = 1,
}

/// <summary>Drop target position when docking a widget relative to a node.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DockPosition
{
    CenterTab = 0,
    Left = 1,
    Right = 2,
    Top = 3,
    Bottom = 4,
}

/// <summary>Optional edge used by auto-hide tool strips (reserved for later phase).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DockEdge
{
    Left = 0,
    Right = 1,
    Top = 2,
    Bottom = 3,
}

/// <summary>Work-area bounds of an attached display in device-independent pixels.</summary>
public readonly record struct WorkspaceMonitorRect(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;

    public bool Intersects(double left, double top, double width, double height) =>
        left < Right && left + width > Left && top < Bottom && top + height > Top;
}

/// <summary>Base node of the serializable docking layout tree.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(SplitNode), "split")]
[JsonDerivedType(typeof(TabGroupNode), "tabGroup")]
public abstract class LayoutNode
{
    /// <summary>Stable identifier for this node within a workspace layout.</summary>
    public string NodeId { get; set; } = string.Empty;

    public abstract LayoutNode Clone();
}

/// <summary>Splits space horizontally or vertically among child nodes using proportional star weights.</summary>
public sealed class SplitNode : LayoutNode
{
    public DockOrientation Orientation { get; set; } = DockOrientation.Horizontal;

    /// <summary>Proportional star weights corresponding to <see cref="Children"/>.</summary>
    public List<double> Sizes { get; set; } = [];

    public List<LayoutNode> Children { get; set; } = [];

    public override LayoutNode Clone() => new SplitNode
    {
        NodeId = NodeId,
        Orientation = Orientation,
        Sizes = [.. Sizes],
        Children = Children.Select(c => c.Clone()).ToList(),
    };
}

/// <summary>Stacks one or more widget instances as tabs sharing the same pane.</summary>
public sealed class TabGroupNode : LayoutNode
{
    public List<string> WidgetInstanceIds { get; set; } = [];

    public string? ActiveWidgetInstanceId { get; set; }

    public DockEdge? AutoHideEdge { get; set; }

    public override LayoutNode Clone() => new TabGroupNode
    {
        NodeId = NodeId,
        WidgetInstanceIds = [.. WidgetInstanceIds],
        ActiveWidgetInstanceId = ActiveWidgetInstanceId,
        AutoHideEdge = AutoHideEdge,
    };
}

/// <summary>An independent floating window hosting its own layout subtree.</summary>
public sealed class FloatingWindowLayout
{
    public string WindowId { get; set; } = string.Empty;
    public double Left { get; set; } = 100;
    public double Top { get; set; } = 100;
    public double Width { get; set; } = 480;
    public double Height { get; set; } = 360;
    public bool IsMaximized { get; set; }
    public bool IsTopmost { get; set; }
    public string? MonitorDeviceId { get; set; }
    public LayoutNode? Root { get; set; }

    public FloatingWindowLayout Clone() => new()
    {
        WindowId = WindowId,
        Left = Left,
        Top = Top,
        Width = Width,
        Height = Height,
        IsMaximized = IsMaximized,
        IsTopmost = IsTopmost,
        MonitorDeviceId = MonitorDeviceId,
        Root = Root?.Clone(),
    };
}

/// <summary>Persisted state of one widget instance placed in a workspace.</summary>
public sealed class WidgetInstanceState
{
    public string InstanceId { get; set; } = string.Empty;
    public string WidgetId { get; set; } = string.Empty;
    public string TemplateId { get; set; } = string.Empty;
    public string? CustomTitle { get; set; }
    public bool IsVisible { get; set; } = true;
    public Dictionary<string, JsonElement> Settings { get; set; } = new(StringComparer.Ordinal);

    public WidgetInstanceState Clone() => new()
    {
        InstanceId = InstanceId,
        WidgetId = WidgetId,
        TemplateId = TemplateId,
        CustomTitle = CustomTitle,
        IsVisible = IsVisible,
        Settings = Settings.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.Ordinal),
    };
}

/// <summary>Complete serializable workspace layout state.</summary>
public sealed class WorkspaceLayout
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public string ActivePresetId { get; set; } = "builtin.default";
    public bool IsLayoutLocked { get; set; }
    public LayoutNode? Root { get; set; }
    public List<FloatingWindowLayout> FloatingWindows { get; set; } = [];
    public Dictionary<string, WidgetInstanceState> Widgets { get; set; } = new(StringComparer.Ordinal);

    public WorkspaceLayout Clone() => new()
    {
        SchemaVersion = SchemaVersion,
        ActivePresetId = ActivePresetId,
        IsLayoutLocked = IsLayoutLocked,
        Root = Root?.Clone(),
        FloatingWindows = FloatingWindows.Select(w => w.Clone()).ToList(),
        Widgets = Widgets.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.Ordinal),
    };
}

/// <summary>A named built-in or user-saved workspace layout preset.</summary>
public sealed class WorkspacePreset
{
    public string PresetId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public bool IsBuiltIn { get; set; }
    public WorkspaceLayout Layout { get; set; } = new();
}
