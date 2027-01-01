using System.IO;
using System.Text.Json;
using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Features.Connection;

namespace GrblPilot.App.Services;

/// <summary>
/// Pure-portable JSON implementation of <see cref="ILastConnectionStore"/>.
/// Stores <c>&lt;AppContext.BaseDirectory&gt;/config/connection.last.json</c> without touching
/// the registry or <c>%APPDATA%</c>.
/// </summary>
public sealed class PortableLastConnectionStore : ILastConnectionStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _filePath;
    private readonly IDiagnosticsService? _diagnostics;
    private readonly object _gate = new();

    public PortableLastConnectionStore(IDiagnosticsService? diagnostics = null, string? configDirectory = null)
    {
        _diagnostics = diagnostics;
        string root = configDirectory ?? Path.Combine(AppContext.BaseDirectory, "config");
        _filePath = Path.Combine(root, "connection.last.json");
    }

    /// <inheritdoc />
    public LastConnectionProfile? Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_filePath))
                return null;

            try
            {
                string json = File.ReadAllText(_filePath);
                return JsonSerializer.Deserialize<LastConnectionProfile>(json, JsonOptions);
            }
            catch (Exception ex)
            {
                _diagnostics?.LogWarning($"PortableLastConnectionStore: '{_filePath}' could not be read ({ex.Message}); backing up as .invalid.");
                try
                {
                    File.Move(_filePath, _filePath + ".invalid", overwrite: true);
                }
                catch (Exception moveEx)
                {
                    _diagnostics?.LogWarning($"PortableLastConnectionStore: could not move aside '{_filePath}': {moveEx.Message}");
                }
                return null;
            }
        }
    }

    /// <inheritdoc />
    public void Save(LastConnectionProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        lock (_gate)
        {
            try
            {
                string? dir = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                string tempPath = _filePath + ".tmp";
                string json = JsonSerializer.Serialize(profile, JsonOptions);
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, _filePath, overwrite: true);
            }
            catch (Exception ex)
            {
                _diagnostics?.LogWarning($"PortableLastConnectionStore: could not save '{_filePath}': {ex.Message}");
            }
        }
    }
}
