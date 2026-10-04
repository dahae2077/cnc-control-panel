/*
 * SettingsViewModel.cs - part of ioSender UI library
 *
 * Grbl settings viewer / editor with tree grouping, auto-load,
 * save all, and restore.
 *
 * v0.02 / 2025-06-20 / Io Engineering (Terje Io)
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

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Grbl;
using GrblPilot.Infrastructure;

namespace GrblPilot.UI.Features.Settings;

/// <summary>
/// A named group of Grbl settings for TreeView display.
/// </summary>
public class GrblSettingGroup
{
    public string GroupName { get; set; } = string.Empty;
    public ObservableCollection<GrblSettingDetail> Settings { get; } = new();
}

/// <summary>
/// Load, view, edit, export, import Grbl settings with tree grouping.
/// Settings are auto-loaded when the communication service connects.
/// </summary>
public partial class SettingsViewModel : ObservableObject
{
    private readonly IGrblProtocol _grbl;
    private readonly ICommunicationService _commService;
    private readonly SynchronizationContext? _syncContext;

    public SettingsViewModel(IGrblProtocol grbl, ICommunicationService commService)
    {
        _grbl = grbl;
        _commService = commService;
        _syncContext = SynchronizationContext.Current;

        // Auto-load settings when connection is established
        _commService.Connected += OnConnected;
    }

    // ── Grouped settings for TreeView ─────────────────

    /// <summary>Settings grouped by GroupName for TreeView display.</summary>
    public ObservableCollection<GrblSettingGroup> SettingGroups { get; } = new();

    /// <summary>Flat list for export/import and simple iteration.</summary>
    public ObservableCollection<GrblSettingDetail> Settings { get; } = new();

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _hasUnsavedChanges;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private GrblFirmwareInfo? _firmwareInfo;

    [ObservableProperty]
    private string _exportedSettingsText = string.Empty;

    [ObservableProperty]
    private GrblSettingDetail? _selectedSetting;

    // ── Load (auto-triggered on connect) ────────────────

    private void OnConnected(object? sender, EventArgs e)
    {
        if (_syncContext != null)
            _syncContext.Post(_ => LoadSettingsCommand.Execute(null), null);
        else
            LoadSettingsCommand.Execute(null);
    }

    [RelayCommand]
    private async Task LoadSettingsAsync(CancellationToken ct)
    {
        IsLoading = true;
        StatusMessage = "Loading settings...";

        try
        {
            FirmwareInfo = await _grbl.GetFirmwareInfoAsync(ct);

            var settings = await _grbl.LoadSettingsAsync(ct);

            Settings.Clear();
            SettingGroups.Clear();

            // Group by GroupName
            var groups = new Dictionary<string, GrblSettingGroup>();
            foreach (var setting in settings.OrderBy(s => s.Id))
            {
                Settings.Add(setting);
                string groupName = string.IsNullOrEmpty(setting.GroupName)
                    ? "General"
                    : setting.GroupName;

                if (!groups.TryGetValue(groupName, out var group))
                {
                    group = new GrblSettingGroup { GroupName = groupName };
                    groups[groupName] = group;
                    SettingGroups.Add(group);
                }
                group.Settings.Add(setting);
            }

            HasUnsavedChanges = false;
            StatusMessage = $"Loaded {Settings.Count} settings in {SettingGroups.Count} groups.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Load failed: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    // ── Save ──────────────────────────────────────────

    [RelayCommand]
    private async Task SaveAllAsync(CancellationToken ct)
    {
        var dirty = Settings.Where(s => s.IsDirty).ToList();
        if (dirty.Count == 0)
        {
            StatusMessage = "No changes to save.";
            return;
        }

        IsLoading = true;
        StatusMessage = $"Saving {dirty.Count} settings...";
        int saved = 0;

        foreach (var setting in dirty)
        {
            if (!double.TryParse(setting.Value,
                    System.Globalization.NumberStyles.AllowDecimalPoint | System.Globalization.NumberStyles.AllowLeadingSign,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out double value))
            {
                StatusMessage = $"Skipping ${setting.Id}: invalid value.";
                continue;
            }

            try
            {
                await _grbl.SaveSettingAsync(setting.Id, value, ct);
                setting.IsDirty = false;
                saved++;
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error on ${setting.Id}: {ex.Message}";
            }
        }

        HasUnsavedChanges = Settings.Any(s => s.IsDirty);
        StatusMessage = $"Saved {saved}/{dirty.Count} settings.";
        IsLoading = false;
    }

    /// <summary>Restore: reload all settings from the controller, discarding local changes.</summary>
    [RelayCommand]
    private async Task RestoreAsync(CancellationToken ct)
    {
        await LoadSettingsAsync(ct);
        StatusMessage = "Settings restored from controller.";
    }

    // ── Export / Import ─────────────────────────────────

    [RelayCommand]
    private void ExportSettings()
    {
        ExportedSettingsText = GrblSettingSerializer.Export(Settings, FirmwareInfo);
        StatusMessage = "Settings exported.";
    }

    [RelayCommand]
    private void ImportSettings(string data)
    {
        if (string.IsNullOrWhiteSpace(data))
            return;

        var imported = GrblSettingSerializer.Import(data);
        if (imported.Count == 0)
        {
            StatusMessage = "No valid settings found in import data.";
            return;
        }

        foreach (var importedSetting in imported)
        {
            var existing = Settings.FirstOrDefault(s => s.Id == importedSetting.Id);
            if (existing != null)
            {
                existing.Value = importedSetting.Value;
            }
            else
            {
                Settings.Add(importedSetting);
            }
        }

        HasUnsavedChanges = Settings.Any(s => s.IsDirty);
        StatusMessage = $"Imported {imported.Count} settings. Save to apply.";
    }

    /// <summary>Mark a setting as dirty when the user edits it.</summary>
    [RelayCommand]
    private void MarkDirty(GrblSettingDetail? setting)
    {
        if (setting != null)
        {
            setting.IsDirty = true;
            HasUnsavedChanges = true;
        }
    }
}
