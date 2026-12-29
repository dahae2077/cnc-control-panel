namespace GrblPilot.UI.Features.Workspace;

/// <summary>
/// A selectable visual template variant for a widget (for example: Classic, InlineStrip, TabbedPad).
/// </summary>
public sealed record WidgetTemplateDescriptor(
    string TemplateId,
    string DisplayNameResourceKey,
    string DescriptionResourceKey = "",
    bool IsBuiltIn = true);

/// <summary>Data type of a customizable widget option.</summary>
public enum WidgetOptionKind
{
    Boolean = 0,
    Integer = 1,
    Number = 2,
    Text = 3,
    Select = 4,
    Color = 5,
}

/// <summary>Describes one user-customizable setting exposed by a widget.</summary>
public sealed record WidgetOptionDescriptor(
    string Key,
    string LabelResourceKey,
    WidgetOptionKind Kind,
    object? DefaultValue = null,
    double? Min = null,
    double? Max = null,
    double? Step = null,
    IReadOnlyList<string>? Choices = null);

/// <summary>
/// Immutable metadata describing a widget type that can be hosted in the docking workspace.
/// </summary>
public sealed record WidgetDescriptor
{
    /// <summary>Globally unique stable widget identifier (e.g. "viewer.toolpath", "machine.dro").</summary>
    public required string Id { get; init; }

    /// <summary>Resource dictionary key for the localized widget title.</summary>
    public required string TitleResourceKey { get; init; }

    /// <summary>Logical grouping category (e.g. "Machine", "Program", "Control", "Monitoring").</summary>
    public string Category { get; init; } = "General";

    /// <summary>Default template identifier used when a new instance is created.</summary>
    public required string DefaultTemplateId { get; init; }

    /// <summary>Built-in templates available for this widget.</summary>
    public required IReadOnlyList<WidgetTemplateDescriptor> Templates { get; init; }

    /// <summary>Optional schema of per-instance customizable settings.</summary>
    public IReadOnlyList<WidgetOptionDescriptor> Options { get; init; } = [];

    /// <summary>Recommended minimum width in device-independent pixels.</summary>
    public double MinWidth { get; init; } = 180;

    /// <summary>Recommended minimum height in device-independent pixels.</summary>
    public double MinHeight { get; init; } = 120;

    /// <summary>Whether multiple instances of this widget may coexist in a workspace.</summary>
    public bool AllowMultiple { get; init; }

    /// <summary>Whether the user is allowed to close (hide) this widget.</summary>
    public bool CanClose { get; init; } = true;

    /// <summary>Whether the user is allowed to float this widget into a separate window.</summary>
    public bool CanFloat { get; init; } = true;

    /// <summary>
    /// Marks safety-critical widgets that must not be closed or hidden even during layout customization.
    /// </summary>
    public bool IsSafetyPinned { get; init; }
}

/// <summary>
/// Implemented by feature modules that contribute built-in widgets to the docking workspace.
/// </summary>
public interface IWidgetContributor
{
    void RegisterWidgets(IWidgetRegistry registry);
}
