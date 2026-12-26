/*
 * SettingsViewModel.cs - part of ioSender UI library
 *
 * Controller settings viewer / editor with tree grouping, find, auto-load, save, restore and file
 * export/import.
 *
 * v0.06 / 2026-10-09 / Io Engineering (Terje Io)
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
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Settings;

/// <summary>
/// The controller's <c>$$</c> settings: read them, find one among them, edit them, write back what
/// changed, and keep a copy of them as a file.
/// </summary>
/// <remarks>
/// <para>
/// The panel works on <b>copies</b> of what the controller reported. The list a protocol hands back
/// is cached for the whole link and the machine model reads the very same objects off it, so a panel
/// that typed into them would move a value the controller has not been told about — and "restore"
/// would re-read the edit instead of the controller's answer.
/// </para>
/// <para>
/// "Changed" is measured against what the controller reported (<see cref="ControllerSetting.IsDirty"/>),
/// which is what makes the Save button honest: it is live exactly when a row is a change, and Save
/// writes those rows and no others. A value the controller published a range for is refused here
/// rather than sent to be rejected, so the operator gets a sentence naming the row and the range
/// instead of an error number in the console.
/// </para>
/// <para>
/// <see cref="Settings"/> is the table; <see cref="SettingGroups"/> is how it is shown, rebuilt from
/// the table whenever the <see cref="Filter"/> moves. Save and export walk the table, so a row the
/// filter hides is still written — the filter is a way to find a setting, not a way to lose one.
/// </para>
/// </remarks>
public partial class SettingsViewModel : ObservableObject
{
    /// <summary>The group a setting lands in when the controller named none for it.</summary>
    private const string UngroupedName = "General";

    private readonly IControllerSettings _settings;
    private readonly ICommunicationService _commService;
    private readonly IFileDialogService? _fileDialog;
    private readonly ILocalizationService? _localization;

    /// <summary>
    /// Captured at construction so the load a connection starts runs on the thread the panel lives on:
    /// the link's own events arrive on whatever thread the connect ran on.
    /// </summary>
    private readonly SynchronizationContext? _syncContext;

    public SettingsViewModel(IControllerSettings settings, ICommunicationService commService,
                             IFileDialogService? fileDialog = null,
                             ILocalizationService? localization = null,
                             StepperCalibrationViewModel? stepperCalibration = null)
    {
        _settings = settings;
        _commService = commService;
        _fileDialog = fileDialog;
        _localization = localization;
        StepperCalibration = stepperCalibration;
        _syncContext = SynchronizationContext.Current;

        // Auto-load settings when connection is established
        _commService.Connected += OnConnected;

        // The panel is built when the operator first opens the dialog, which is usually after the
        // link is already up — Connected has been and gone by then, so a panel that only waited for
        // it opened empty. A link that is already open is asked for its settings here.
        if (commService.ActiveStream?.IsOpen == true)
            OnConnected(this, EventArgs.Empty);
    }

    // ── Embedded sub-panels ─────────────────────────────

    /// <summary>Stepper steps/mm calibration wizard hosted inside the controller settings dialog.</summary>
    public StepperCalibrationViewModel? StepperCalibration { get; }

    // ── Grouped settings for the list ───────────────────

    /// <summary>Settings grouped by the controller's own group names, for the dialog's list.</summary>
    public ObservableCollection<ControllerSettingGroup> SettingGroups { get; } = new();

    /// <summary>Every setting, in the order the controller listed them. What save and export walk.</summary>
    public ObservableCollection<ControllerSetting> Settings { get; } = new();

    [ObservableProperty]
    private bool _isLoading;

    /// <summary>
    /// Whether some row is a change waiting to be written. The Save button follows it, and it moves
    /// with a row rather than only when the panel is touched — which is what makes an edit enable the
    /// button at all.
    /// </summary>
    [ObservableProperty]
    private bool _hasUnsavedChanges;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private ControllerIdentity? _firmwareInfo;

    [ObservableProperty]
    private ControllerSetting? _selectedSetting;

    /// <summary>
    /// What the list is being searched for: a setting's number, its name, or its group. A controller
    /// with about two hundred settings is not read top to bottom, it is searched.
    /// </summary>
    [ObservableProperty]
    private string _filter = string.Empty;

    /// <summary>Whether the search left anything to show, so the dialog can say that it did not.</summary>
    [ObservableProperty]
    private bool _hasMatches = true;

    /// <summary>
    /// Whether there is a head to ask for a file. Without one export and import have nowhere to go,
    /// so the buttons say so rather than looking live and doing nothing.
    /// </summary>
    public bool CanUseFiles => _fileDialog is not null;

    /// <summary>Rebuild the list when the search moves.</summary>
    partial void OnFilterChanged(string value) => ApplyView();

    // ── Load (auto-triggered on connect) ────────────────

    private void OnConnected(object? sender, EventArgs e)
    {
        if (_syncContext != null)
            _syncContext.Post(_ => LoadSettingsCommand.Execute(null), null);
        else
            LoadSettingsCommand.Execute(null);
    }

    /// <summary>
    /// Read the controller's settings and put them in the panel, discarding what was edited here.
    /// This is what "restore" runs, so it must really ask: the panel's rows are copies and the
    /// controller's answer is what they are rebuilt from.
    /// </summary>
    [RelayCommand]
    private async Task LoadSettingsAsync(CancellationToken ct)
    {
        IsLoading = true;
        StatusMessage = "Loading settings...";

        try
        {
            FirmwareInfo = await _settings.GetIdentityAsync(ct);

            IReadOnlyList<ControllerSetting> loaded = await _settings.LoadSettingsAsync(ct);
            Replace(loaded);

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

    /// <summary>
    /// Rebuild the panel from what the controller reported: a fresh copy of every setting, grouped
    /// the way the controller groups them, with nothing marked as a change.
    /// </summary>
    private void Replace(IReadOnlyList<ControllerSetting> loaded)
    {
        foreach (ControllerSetting row in Settings)
            row.PropertyChanged -= OnSettingChanged;

        Settings.Clear();

        foreach (ControllerSetting source in loaded.OrderBy(setting => setting.Id))
            AddRow(source.Clone());

        ApplyView();
        HasUnsavedChanges = false;
    }

    /// <summary>Put one row in the table, subscribed to its own changes.</summary>
    /// <remarks>
    /// The table only: what the dialog shows is rebuilt from it by <see cref="ApplyView"/>, so a
    /// batch of rows costs one rebuild rather than one per row.
    /// </remarks>
    private void AddRow(ControllerSetting row)
    {
        row.PropertyChanged += OnSettingChanged;
        Settings.Add(row);
    }

    /// <summary>
    /// Rebuild the list the dialog shows: every row of the table the search is looking for, grouped
    /// by the controller's own group names.
    /// </summary>
    private void ApplyView()
    {
        SettingGroups.Clear();

        foreach (ControllerSetting row in Settings)
        {
            if (Matches(row))
                GroupFor(row.GroupName).Settings.Add(row);
        }

        HasMatches = SettingGroups.Count > 0;
    }

    /// <summary>Whether the search is looking for <paramref name="setting"/>.</summary>
    private bool Matches(ControllerSetting setting)
    {
        string filter = Filter.Trim();

        if (filter.Length == 0)
            return true;

        return setting.Id.ToString(CultureInfo.InvariantCulture)
                   .Contains(filter, StringComparison.OrdinalIgnoreCase)
            || setting.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || setting.GroupName.Contains(filter, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The group a row belongs in, made when the panel has not seen that name yet.</summary>
    private ControllerSettingGroup GroupFor(string? groupName)
    {
        string name = string.IsNullOrEmpty(groupName) ? UngroupedName : groupName;

        ControllerSettingGroup? group = SettingGroups.FirstOrDefault(g => g.GroupName == name);

        if (group is null)
        {
            group = new ControllerSettingGroup { GroupName = name };
            SettingGroups.Add(group);
        }

        return group;
    }

    /// <summary>A row changed: the Save button follows whether any of them is still a change.</summary>
    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ControllerSetting.Value) or nameof(ControllerSetting.IsDirty))
            RefreshChangedState();
    }

    private void RefreshChangedState() => HasUnsavedChanges = Settings.Any(setting => setting.IsDirty);

    // ── Save ────────────────────────────────────────────

    /// <summary>
    /// Write the rows that are a change, and only those. A row the controller published a range for
    /// and the value falls outside is refused without being sent; it stays changed, so the operator
    /// can fix it and save again.
    /// </summary>
    [RelayCommand]
    private async Task SaveAllAsync(CancellationToken ct)
    {
        List<ControllerSetting> changed = Settings.Where(setting => setting.IsDirty).ToList();

        if (changed.Count == 0)
        {
            StatusMessage = "No changes to save.";
            return;
        }

        IsLoading = true;
        int saved = 0;
        var refused = new List<string>();

        foreach (ControllerSetting setting in changed)
        {
            if (!TryValue(setting, out double value, out string why))
            {
                refused.Add($"${setting.Id} {why}");
                continue;
            }

            try
            {
                await _settings.SaveSettingAsync(setting.Id, value, ct);
                setting.AcceptChanges();
                saved++;
            }
            catch (Exception ex)
            {
                refused.Add($"${setting.Id} ({ex.Message})");
            }
        }

        IsLoading = false;
        RefreshChangedState();

        StatusMessage = refused.Count == 0
            ? $"Saved {saved} setting(s) to the controller."
            : $"Saved {saved} of {changed.Count}; not written: {string.Join(", ", refused)}.";
    }

    /// <summary>
    /// The number to write for <paramref name="setting"/>, or why it cannot be written.
    /// </summary>
    /// <remarks>
    /// The range is the controller's own (<c>$ES</c>): a setting it named none for carries
    /// <see cref="double.NaN"/> and is not range-checked, where reading a missing range as zero would
    /// refuse every value.
    /// </remarks>
    private static bool TryValue(ControllerSetting setting, out double value, out string why)
    {
        why = string.Empty;

        if (!double.TryParse(setting.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            why = "is not a number";
            return false;
        }

        if (!double.IsNaN(setting.Min) && value < setting.Min)
        {
            why = $"is below the controller's minimum of {setting.Min.ToString(CultureInfo.InvariantCulture)}";
            return false;
        }

        if (!double.IsNaN(setting.Max) && value > setting.Max)
        {
            why = $"is above the controller's maximum of {setting.Max.ToString(CultureInfo.InvariantCulture)}";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Restore: read the settings back from the controller, discarding what was edited here.
    /// </summary>
    [RelayCommand]
    private async Task RestoreAsync(CancellationToken ct)
    {
        await LoadSettingsAsync(ct);
        StatusMessage = "Settings restored from controller.";
    }

    // ── Export / Import ─────────────────────────────────

    /// <summary>
    /// Write the panel's settings to a file the operator picks, in the controller's own
    /// <c>$N=V</c> text format — the same text a <c>$$</c> dump is, so it can be read back here.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanUseFiles))]
    private void ExportSettings()
    {
        string text = _settings.ExportSettings(Settings, FirmwareInfo);

        string? path = _fileDialog!.SaveFile(
            Text("Settings_ExportTitle", "Export controller settings"),
            FileFilter(),
            $"grbl-settings-{DateTime.Now:yyyyMMdd-HHmm}.txt");

        if (string.IsNullOrEmpty(path))
        {
            StatusMessage = "Export cancelled.";
            return;
        }

        try
        {
            File.WriteAllText(path, text);
            StatusMessage = $"Exported {Settings.Count} settings to {Path.GetFileName(path)}.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Export failed: {ex.Message}";
        }
    }

    /// <summary>
    /// Read a settings file the operator picks into the panel. Nothing reaches the controller: the
    /// file's values come in as changes and Save is what writes them.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanUseFiles))]
    private void ImportSettings()
    {
        string? path = _fileDialog!.OpenFile(
            Text("Settings_ImportTitle", "Import controller settings"),
            FileFilter());

        if (string.IsNullOrEmpty(path))
        {
            StatusMessage = "Import cancelled.";
            return;
        }

        string data;

        try
        {
            data = File.ReadAllText(path);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Import failed: {ex.Message}";
            return;
        }

        ApplyImport(data, Path.GetFileName(path));
    }

    /// <summary>
    /// Fold a settings text block into the panel. A setting the controller knows takes the file's
    /// value, which is a change exactly when it differs; one the controller does not know is added
    /// and marked to be written, because there is no value of its own for it to be measured against.
    /// </summary>
    private void ApplyImport(string data, string source)
    {
        List<ControllerSetting> imported = _settings.ImportSettings(data);

        if (imported.Count == 0)
        {
            StatusMessage = $"{source} held no settings.";
            return;
        }

        int added = 0;

        foreach (ControllerSetting incoming in imported)
        {
            ControllerSetting? row = Settings.FirstOrDefault(setting => setting.Id == incoming.Id);

            if (row is null)
            {
                row = incoming.Clone();
                row.MarkForWrite();
                AddRow(row);
                added++;
            }
            else
            {
                row.Value = incoming.Value;
            }
        }

        ApplyView();
        RefreshChangedState();

        StatusMessage = added == 0
            ? $"Imported {imported.Count} settings from {source}. Save to apply."
            : $"Imported {imported.Count} settings from {source} ({added} the controller did not list). Save to apply.";
    }

    /// <summary>The file filter the head's dialog shows, in the framework's own syntax.</summary>
    private string FileFilter() =>
        Text("Settings_FileFilter", "Settings file (*.txt)|*.txt|All files (*.*)|*.*");

    private string Text(string key, string fallback) =>
        _localization?.GetString(key, fallback) ?? fallback;
}
