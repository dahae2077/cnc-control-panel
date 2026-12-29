namespace GrblPilot.UI.Features.Workspace;

/// <summary>Persistence abstraction for workspace layouts and user presets.</summary>
public interface ILayoutStore
{
    /// <summary>Loads the active layout, or returns <c>null</c> when none exists yet.</summary>
    WorkspaceLayout? LoadActive();

    /// <summary>Persists the active layout.</summary>
    void SaveActive(WorkspaceLayout layout);

    /// <summary>Lists all user-saved presets.</summary>
    IReadOnlyList<WorkspacePreset> ListPresets();

    /// <summary>Loads a user-saved preset by ID.</summary>
    WorkspacePreset? LoadPreset(string presetId);

    /// <summary>Saves a user preset.</summary>
    void SavePreset(WorkspacePreset preset);

    /// <summary>Deletes a user preset by ID. Returns <c>true</c> when removed.</summary>
    bool DeletePreset(string presetId);
}

/// <summary>No-op layout store used in headless tests when no filesystem store is registered.</summary>
public sealed class NullLayoutStore : ILayoutStore
{
    public WorkspaceLayout? LoadActive() => null;
    public void SaveActive(WorkspaceLayout layout) { }
    public IReadOnlyList<WorkspacePreset> ListPresets() => [];
    public WorkspacePreset? LoadPreset(string presetId) => null;
    public void SavePreset(WorkspacePreset preset) { }
    public bool DeletePreset(string presetId) => false;
}
