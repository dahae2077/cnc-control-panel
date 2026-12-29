using System.Text.Json;

namespace GrblPilot.UI.Features.Workspace;

/// <summary>
/// Single entry point for mutating, normalizing, persisting, and switching docking workspace layouts.
/// </summary>
public interface IWorkspaceLayoutService
{
    /// <summary>The current active layout tree and widget state.</summary>
    WorkspaceLayout Current { get; }

    /// <summary>All built-in and user-saved presets available to the operator.</summary>
    IReadOnlyList<WorkspacePreset> GetPresets();

    /// <summary>Raised whenever the active layout changes.</summary>
    event EventHandler? LayoutChanged;

    /// <summary>Docks an existing widget instance relative to <paramref name="targetNodeId"/>.</summary>
    bool DockWidget(string instanceId, string targetNodeId, DockPosition position);

    /// <summary>Moves a widget tab into <paramref name="targetGroupId"/> at <paramref name="index"/>.</summary>
    bool MoveTab(string instanceId, string targetGroupId, int index);

    /// <summary>Detaches a widget instance into a new floating window.</summary>
    bool FloatWidget(string instanceId, double left, double top, double width, double height);

    /// <summary>Updates proportional star sizes of a <see cref="SplitNode"/>.</summary>
    bool ResizeSplit(string splitNodeId, IReadOnlyList<double> sizes);

    /// <summary>Selects the active tab inside a <see cref="TabGroupNode"/>.</summary>
    bool SetActiveTab(string tabGroupNodeId, string instanceId);

    /// <summary>Shows or hides a widget instance (blocked for safety-pinned widgets).</summary>
    bool SetWidgetVisibility(string instanceId, bool isVisible);

    /// <summary>Switches the template variant used by a widget instance.</summary>
    bool SetWidgetTemplate(string instanceId, string templateId);

    /// <summary>Updates a single custom JSON option on a widget instance.</summary>
    bool SetWidgetSetting(string instanceId, string key, JsonElement value);

    /// <summary>Locks or unlocks layout editing (drag/split/float/close).</summary>
    void SetLayoutLocked(bool isLocked);

    /// <summary>Applies a built-in or user preset by ID.</summary>
    bool ApplyPreset(string presetId);

    /// <summary>Saves the current layout as a new user preset.</summary>
    WorkspacePreset SaveCurrentAsPreset(string displayName, string? presetId = null);

    /// <summary>Imports and activates an external preset definition.</summary>
    bool ImportPreset(WorkspacePreset preset);

    /// <summary>Deletes a user-saved preset.</summary>
    bool DeletePreset(string presetId);

    /// <summary>Restores the default built-in preset.</summary>
    void ResetToDefault();

    /// <summary>Moves any completely off-screen floating windows back inside visible monitor bounds.</summary>
    void ClampFloatingWindows(IReadOnlyList<WorkspaceMonitorRect> monitors);

    /// <summary>Persists the current layout immediately.</summary>
    void Save();
}
