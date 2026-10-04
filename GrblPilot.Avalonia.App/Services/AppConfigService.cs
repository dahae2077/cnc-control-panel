/*
 * AppConfigService.cs - part of ioSender App (Avalonia)
 *
 * JSON file-backed implementation of IAppConfigService.
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.Globalization;
using System.Text.Json;
using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Features.AppConfig;

namespace GrblPilot.Avalonia.App.Services;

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
