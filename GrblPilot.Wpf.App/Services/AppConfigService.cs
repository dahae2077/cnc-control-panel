/*
 * AppConfigService.cs - part of ioSender App (WPF)
 *
 * JSON file-backed implementation of IAppConfigService.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.IO;
using System.Text.Json;
using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Features.AppConfig;

namespace GrblPilot.Wpf.App.Services;

/// <summary>
/// JSON file-backed configuration service. Values are kept in memory and
/// persisted to disk on <see cref="Save"/>.
/// <para>
/// Access is serialised with a lock because ViewModels may read/write from the UI
/// thread while background work (job streaming, diagnostics) does the same. A failed
/// write is reported through <see cref="IDiagnosticsService"/> instead of crashing.
/// </para>
/// </summary>
public class AppConfigService : IAppConfigService
{
    private readonly string _filePath;
    private readonly IDiagnosticsService? _diagnostics;
    private readonly object _gate = new();
    private readonly Dictionary<string, Dictionary<string, string>> _data;

    /// <param name="diagnostics">Optional sink for load/save problems.</param>
    /// <param name="filePath">Optional path override (used by tests).</param>
    public AppConfigService(IDiagnosticsService? diagnostics = null, string? filePath = null)
    {
        _diagnostics = diagnostics;
        _filePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GrblPilot",
            "appconfig.json");
        _data = LoadFromFile();
    }

    /// <inheritdoc />
    public string GetString(string section, string key, string defaultValue = "")
    {
        lock (_gate)
        {
            if (_data.TryGetValue(section, out var keys)
                && keys.TryGetValue(key, out var value))
                return value;
            return defaultValue;
        }
    }

    /// <inheritdoc />
    public int GetInt(string section, string key, int defaultValue = 0)
    {
        var str = GetString(section, key);
        return int.TryParse(str, out var val) ? val : defaultValue;
    }

    /// <inheritdoc />
    public bool GetBool(string section, string key, bool defaultValue = false)
    {
        var str = GetString(section, key);
        return bool.TryParse(str, out var val) ? val : defaultValue;
    }

    /// <inheritdoc />
    public double GetDouble(string section, string key, double defaultValue = 0d)
    {
        var str = GetString(section, key);
        return double.TryParse(str, NumberStyles.Float, CultureInfo.InvariantCulture, out var val)
            ? val
            : defaultValue;
    }

    /// <inheritdoc />
    public uint GetUInt(string section, string key, uint defaultValue = 0u)
    {
        var str = GetString(section, key);
        return uint.TryParse(str, NumberStyles.Integer, CultureInfo.InvariantCulture, out var val)
            ? val
            : defaultValue;
    }

    /// <inheritdoc />
    public void SetDouble(string section, string key, double value) =>
        SetString(section, key, value.ToString("R", CultureInfo.InvariantCulture));

    /// <inheritdoc />
    public void SetUInt(string section, string key, uint value) =>
        SetString(section, key, value.ToString(CultureInfo.InvariantCulture));

    /// <inheritdoc />
    public void SetString(string section, string key, string value)
    {
        lock (_gate)
        {
            if (!_data.TryGetValue(section, out var keys))
            {
                keys = new Dictionary<string, string>();
                _data[section] = keys;
            }
            keys[key] = value;
        }
    }

    /// <inheritdoc />
    public void SetInt(string section, string key, int value)
    {
        SetString(section, key, value.ToString());
    }

    /// <inheritdoc />
    public void SetBool(string section, string key, bool value)
    {
        SetString(section, key, value.ToString());
    }

    /// <inheritdoc />
    public void Save()
    {
        lock (_gate)
        {
            try
            {
                var dir = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                var json = JsonSerializer.Serialize(_data, new JsonSerializerOptions
                {
                    WriteIndented = true
                });
                File.WriteAllText(_filePath, json);
            }
            catch (Exception ex)
            {
                _diagnostics?.LogWarning(
                    $"AppConfigService: could not save '{_filePath}': {ex.Message}");
            }
        }
    }

    private Dictionary<string, Dictionary<string, string>> LoadFromFile()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                var json = File.ReadAllText(_filePath);
                return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(json)
                       ?? new Dictionary<string, Dictionary<string, string>>();
            }
        }
        catch (Exception ex)
        {
            // Unreadable/corrupt file: keep the broken file for inspection instead of
            // silently discarding the user's settings.
            _diagnostics?.LogWarning(
                $"AppConfigService: '{_filePath}' could not be read ({ex.Message}); starting with defaults.");
            BackupUnreadableFile();
        }
        return new Dictionary<string, Dictionary<string, string>>();
    }

    private void BackupUnreadableFile()
    {
        try
        {
            if (File.Exists(_filePath))
                File.Move(_filePath, _filePath + ".invalid", overwrite: true);
        }
        catch (Exception ex)
        {
            _diagnostics?.LogWarning(
                $"AppConfigService: could not move aside '{_filePath}': {ex.Message}");
        }
    }
}
