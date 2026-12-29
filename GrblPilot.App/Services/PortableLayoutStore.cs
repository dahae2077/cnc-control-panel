using System.IO;
using System.Text.Json;
using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Features.Workspace;

namespace GrblPilot.App.Services;

/// <summary>
/// Pure-portable JSON implementation of <see cref="ILayoutStore"/>.
/// Stores files under <c>&lt;AppContext.BaseDirectory&gt;/config/</c> without touching
/// the registry or <c>%APPDATA%</c>.
/// </summary>
public sealed class PortableLayoutStore : ILayoutStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _activeFilePath;
    private readonly string _presetsDir;
    private readonly IDiagnosticsService? _diagnostics;
    private readonly object _gate = new();

    public PortableLayoutStore(IDiagnosticsService? diagnostics = null, string? configDirectory = null)
    {
        _diagnostics = diagnostics;
        string root = configDirectory ?? Path.Combine(AppContext.BaseDirectory, "config");
        _activeFilePath = Path.Combine(root, "layout.active.json");
        _presetsDir = Path.Combine(root, "layouts");
    }

    /// <inheritdoc />
    public WorkspaceLayout? LoadActive()
    {
        lock (_gate)
            return ReadJsonOrBackup<WorkspaceLayout>(_activeFilePath);
    }

    /// <inheritdoc />
    public void SaveActive(WorkspaceLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        lock (_gate)
            WriteJsonAtomic(_activeFilePath, layout);
    }

    /// <inheritdoc />
    public IReadOnlyList<WorkspacePreset> ListPresets()
    {
        lock (_gate)
        {
            if (!Directory.Exists(_presetsDir))
                return [];

            var presets = new List<WorkspacePreset>();
            foreach (string file in Directory.EnumerateFiles(_presetsDir, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                WorkspacePreset? preset = ReadJsonOrBackup<WorkspacePreset>(file);
                if (preset is not null && !string.IsNullOrWhiteSpace(preset.PresetId))
                    presets.Add(preset);
            }

            return presets;
        }
    }

    /// <inheritdoc />
    public WorkspacePreset? LoadPreset(string presetId)
    {
        if (string.IsNullOrWhiteSpace(presetId))
            return null;

        lock (_gate)
            return ReadJsonOrBackup<WorkspacePreset>(GetPresetPath(presetId));
    }

    /// <inheritdoc />
    public void SavePreset(WorkspacePreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        ArgumentException.ThrowIfNullOrWhiteSpace(preset.PresetId);

        lock (_gate)
            WriteJsonAtomic(GetPresetPath(preset.PresetId), preset);
    }

    /// <inheritdoc />
    public bool DeletePreset(string presetId)
    {
        if (string.IsNullOrWhiteSpace(presetId))
            return false;

        lock (_gate)
        {
            string path = GetPresetPath(presetId);
            if (!File.Exists(path))
                return false;

            File.Delete(path);
            return true;
        }
    }

    private string GetPresetPath(string presetId)
    {
        string safeName = string.Concat(presetId.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        return Path.Combine(_presetsDir, $"{safeName}.json");
    }

    private T? ReadJsonOrBackup<T>(string path) where T : class
    {
        if (!File.Exists(path))
            return null;

        try
        {
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<T>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            _diagnostics?.LogWarning($"PortableLayoutStore: '{path}' could not be read ({ex.Message}); backing up as .invalid.");
            try
            {
                File.Move(path, path + ".invalid", overwrite: true);
            }
            catch (Exception moveEx)
            {
                _diagnostics?.LogWarning($"PortableLayoutStore: could not move aside '{path}': {moveEx.Message}");
            }
            return null;
        }
    }

    private void WriteJsonAtomic<T>(string path, T value)
    {
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string tempPath = path + ".tmp";
            string json = JsonSerializer.Serialize(value, JsonOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, path, overwrite: true);
        }
        catch (Exception ex)
        {
            _diagnostics?.LogWarning($"PortableLayoutStore: could not save '{path}': {ex.Message}");
        }
    }
}
