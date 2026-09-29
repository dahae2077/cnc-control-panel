/*
 * AppConfigService.cs - part of ioSender App (WPF)
 *
 * JSON file-backed implementation of IAppConfigService.
 *
 * v0.01 / 2025-06-21 / Io Engineering (Terje Io)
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

using System.IO;
using System.Text.Json;
using ioSender.UI.ViewModels;

namespace ioSender.App.Services;

/// <summary>
/// JSON file-backed configuration service. Values are kept in memory and
/// persisted to disk on <see cref="Save"/>.
/// </summary>
public class AppConfigService : IAppConfigService
{
    private readonly string _filePath;
    private Dictionary<string, Dictionary<string, string>> _data;

    public AppConfigService()
    {
        _filePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ioSender",
            "appconfig.json");

        _data = LoadFromFile();
    }

    /// <inheritdoc />
    public string GetString(string section, string key, string defaultValue = "")
    {
        if (_data.TryGetValue(section, out var keys)
            && keys.TryGetValue(key, out var value))
            return value;
        return defaultValue;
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
    public void SetString(string section, string key, string value)
    {
        if (!_data.TryGetValue(section, out var keys))
        {
            keys = new Dictionary<string, string>();
            _data[section] = keys;
        }
        keys[key] = value;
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
        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(_data, new JsonSerializerOptions
        {
            WriteIndented = true
        });
        File.WriteAllText(_filePath, json);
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
        catch
        {
            // Corrupt file — start fresh
        }
        return new Dictionary<string, Dictionary<string, string>>();
    }
}
