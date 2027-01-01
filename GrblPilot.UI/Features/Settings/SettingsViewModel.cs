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
using GrblPilot.Core.Grbl;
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
public partial class SettingsViewModel : ObservableObject, IConfirmClose
{
    /// <summary>The group a setting lands in when the controller named none for it.</summary>
    private const string UngroupedName = "General";

    /// <summary>IP assignment mode setting ID (0=Static, 1=DHCP, 2=AutoIP).</summary>
    private const int IpModeSettingId = 301;

    /// <summary>Static IPv4 configuration settings disabled when IP mode is DHCP or AutoIP.</summary>
    private static readonly int[] StaticIpSettingIds = [302, 303, 304];

    /// <summary>Homing cycle phase bitmask settings ($44 phase 1 .. $49 phase 6).</summary>
    private static readonly int[] HomingPhaseSettingIds = [44, 45, 46, 47, 48, 49];

    private static readonly string[] AxisLetters = ["X", "Y", "Z", "A", "B", "C"];

    private readonly IControllerSettings _settings;
    private readonly ICommunicationService _commService;
    private readonly IFileDialogService? _fileDialog;
    private readonly ILocalizationService? _localization;
    private readonly IUiDispatcher _dispatcher;
    private readonly IMachineOperationState? _operationState;

    public SettingsViewModel(IControllerSettings settings, ICommunicationService commService,
                             IFileDialogService? fileDialog = null,
                             ILocalizationService? localization = null,
                             StepperCalibrationViewModel? stepperCalibration = null,
                             IUiDispatcher? dispatcher = null,
                             IMachineOperationState? operationState = null)
    {
        _settings = settings;
        _commService = commService;
        _fileDialog = fileDialog;
        _localization = localization;
        StepperCalibration = stepperCalibration;
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();
        _operationState = operationState;
        MotionProfile = new AxisMotionProfileViewModel(Text);

        if (_operationState is not null)
        {
            _operationState.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(IMachineOperationState.CanWriteSettings)
                    or nameof(IMachineOperationState.Current))
                {
                    OnPropertyChanged(nameof(CanSaveSettings));
                    SaveAllCommand.NotifyCanExecuteChanged();
                }
            };
        }

        // Auto-load settings when connection is established
        _commService.Connected += OnConnected;

        if (_localization != null)
            _localization.CultureChanged += OnCultureChanged;

        // The panel is built when the operator first opens the dialog, which is usually after the
        // link is already up — Connected has been and gone by then, so a panel that only waited for
        // it opened empty. A link that is already open is asked for its settings here.
        if (commService.ActiveStream?.IsOpen == true)
            OnConnected(this, EventArgs.Empty);
    }

    // ── Embedded sub-panels ─────────────────────────────

    /// <summary>Stepper steps/mm calibration wizard hosted inside the controller settings dialog.</summary>
    public StepperCalibrationViewModel? StepperCalibration { get; }

    /// <summary>Theoretical velocity/acceleration graph and animation for the active axis tab.</summary>
    public AxisMotionProfileViewModel MotionProfile { get; }

    /// <summary>Top axis tabs (X, Y, Z, A, B, C) shown when the unified Axes &amp; Motors category is active.</summary>
    public ObservableCollection<AxisTabItemViewModel> AxisTabs { get; } = new();

    /// <summary>Currently active axis tab when <see cref="IsAxisTabMode"/> is true.</summary>
    [ObservableProperty]
    private AxisTabItemViewModel? _selectedAxisTab;

    /// <summary>True when showing the unified Axes &amp; Motors category without a search filter.</summary>
    [ObservableProperty]
    private bool _isAxisTabMode;

    /// <summary>True when at least one axis tab is present in <see cref="AxisTabs"/>.</summary>
    [ObservableProperty]
    private bool _hasAxisTabs;

    private int _selectedAxisIndex;

    // ── Grouped settings for the list ───────────────────

    /// <summary>Two-level category tree shown in the left navigation pane.</summary>
    public ObservableCollection<SettingCategoryNode> CategoryTree { get; } = new();

    /// <summary>Settings grouped by the controller's own group names, for the dialog's list.</summary>
    public ObservableCollection<ControllerSettingGroup> SettingGroups { get; } = new();

    /// <summary>Every setting, in the order the controller listed them. What save and export walk.</summary>
    public ObservableCollection<ControllerSetting> Settings { get; } = new();

    /// <summary>Per-row editor ViewModels indexed by setting ID (CheckBox / Bitmask / Radio / Text).</summary>
    private readonly Dictionary<int, ControllerSettingRowViewModel> _rowViewModels = new();

    /// <summary>
    /// Projected single-axis boolean rows for Stepper axis-bitmask settings (<c>$2/$3/$4/$8/$37/$742–$745</c>),
    /// keyed by <c>(settingId, axisIndex)</c>.
    /// </summary>
    private readonly Dictionary<(int Id, int AxisIndex), ControllerSettingRowViewModel> _axisBitRowViewModels = new();

    /// <summary>Currently selected node in <see cref="CategoryTree"/>.</summary>
    [ObservableProperty]
    private SettingCategoryNode? _selectedCategory;

    /// <summary>Breadcrumb heading shown above the settings list in the right pane.</summary>
    [ObservableProperty]
    private string _selectedCategoryTitle = string.Empty;

    /// <summary>Tracks per-row catalog group keys so category filtering works cleanly in any language.</summary>
    private readonly Dictionary<int, string> _settingGroupKeys = new();

    private string _selectedCategoryKey = string.Empty;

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

    private void OnConnected(object? sender, EventArgs e) =>
        _dispatcher.Post(() => LoadSettingsCommand.Execute(null));

    /// <summary>
    /// Read the controller's settings and put them in the panel, discarding what was edited here.
    /// This is what "restore" runs, so it must really ask: the panel's rows are copies and the
    /// controller's answer is what they are rebuilt from.
    /// </summary>
    [RelayCommand]
    private async Task LoadSettingsAsync(CancellationToken ct)
    {
        IsLoading = true;
        StatusMessage = Text("Settings_Status_Loading", "Loading settings...");

        try
        {
            FirmwareInfo = await _settings.GetIdentityAsync(ct);

            IReadOnlyList<ControllerSetting> loaded = await _settings.LoadSettingsAsync(ct);
            Replace(loaded);

            StatusMessage = Format("Settings_Status_Loaded",
                "Loaded {0} settings in {1} groups.",
                Settings.Count, SettingGroups.Count);
        }
        catch (Exception ex)
        {
            StatusMessage = Format("Settings_Status_LoadFailed",
                "Load failed: {0}",
                ex.Message);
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
        foreach (ControllerSettingRowViewModel bitVm in _axisBitRowViewModels.Values)
            bitVm.Detach();

        Settings.Clear();
        _rowViewModels.Clear();
        _axisBitRowViewModels.Clear();
        _settingGroupKeys.Clear();

        foreach (ControllerSetting source in loaded.OrderBy(setting => setting.Id))
        {
            ControllerSetting copy = source.Clone();
            LocalizeRow(copy);
            AddRow(copy);
        }

        RebuildAxisTabs();
        RebuildCategoryTree();
        UpdateDependentRowStates();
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
        _rowViewModels[row.Id] = new ControllerSettingRowViewModel(row, Text);
    }

    /// <summary>
    /// Rebuild the list the dialog shows: when a search filter is active, search across every
    /// setting; otherwise show the settings belonging to <see cref="SelectedCategory"/>.
    /// </summary>
    private void ApplyView()
    {
        SettingGroups.Clear();

        bool hasFilter = !string.IsNullOrWhiteSpace(Filter);
        bool showAxisTabs = !hasFilter &&
                            string.Equals(SelectedCategory?.Key, "Axes", StringComparison.OrdinalIgnoreCase);
        IsAxisTabMode = showAxisTabs;

        if (!showAxisTabs && MotionProfile.IsPlaying)
            MotionProfile.IsPlaying = false;

        var visible = new List<ControllerSetting>();
        var activeAxisBitmaskSettings = new List<ControllerSetting>();

        foreach (ControllerSetting row in Settings)
        {
            if (GrblSettingCatalog.IsHidden(row.Id))
                continue;

            if (hasFilter)
            {
                if (Matches(row))
                    visible.Add(row);
            }
            else if (showAxisTabs)
            {
                if (!InSelectedCategory(row) || !Matches(row))
                    continue;

                if (IsAxisSetting(row.Id) &&
                    GrblSettingCatalog.TryGetAxisGroup(row.Id, out int axisIndex, out _, out _))
                {
                    if (SelectedAxisTab is null || axisIndex == SelectedAxisTab.AxisIndex)
                        visible.Add(row);
                }
                else if (SelectedAxisTab is not null && IsStepperAxisBitmask(row.Id))
                {
                    // Decompose shared Stepper axis-bitmask settings ($2/$3/$4/$8/$37/$742–$745)
                    // into individual On/Off toggles inside the selected axis tab.
                    activeAxisBitmaskSettings.Add(row);
                }
                else
                {
                    // Truly common scalar motor/stepper timing settings ($0/$1/$29/$680) appear underneath.
                    visible.Add(row);
                }
            }
            else if (InSelectedCategory(row) && Matches(row))
            {
                visible.Add(row);
            }
        }

        // In unified Axes & Motors tab mode, place the selected axis's settings first,
        // followed by common motor/stepper timing settings. Otherwise keep general settings
        // first and order axis settings by axis (X -> Y -> Z -> A -> B -> C).
        var ordered = visible.OrderBy(row =>
        {
            bool isAxis = IsAxisSetting(row.Id) &&
                          GrblSettingCatalog.TryGetAxisGroup(row.Id, out int idx, out _, out _);
            int axisIndex = isAxis ? row.Id % 10 : 0;

            if (showAxisTabs)
                return (Bucket: isAxis ? 0 : 1, Axis: axisIndex, row.Id);

            return (Bucket: isAxis ? 1 : 0, Axis: axisIndex, row.Id);
        });

        foreach (ControllerSetting row in ordered)
            AddToGroup(row, commonStepperLabel: showAxisTabs, expandDetailGroups: hasFilter);

        // Append decomposed single-axis Stepper bitmask rows to the active axis group.
        if (showAxisTabs && SelectedAxisTab is not null && activeAxisBitmaskSettings.Count > 0)
        {
            int activeAxis = SelectedAxisTab.AxisIndex;
            string axisLetter = AxisLetters[activeAxis];
            string axisGroupName = Text($"Setting_AxisGroup_{axisLetter}", $"{axisLetter} Axis");
            ControllerSettingGroup axisGroup = GroupFor(axisGroupName);

            foreach (ControllerSetting bitSetting in activeAxisBitmaskSettings.OrderBy(s => s.Id))
            {
                axisGroup.Settings.Add(bitSetting);
                axisGroup.Rows.Add(GetOrCreateAxisBitRow(bitSetting, activeAxis));
            }

            // Ensure the active axis group appears before the common Stepper & Timing group
            // even on machines with only Stepper bitmasks and no $100-$199 rows for that axis.
            int groupIndex = SettingGroups.IndexOf(axisGroup);
            if (groupIndex > 0)
                SettingGroups.Move(groupIndex, 0);
        }

        // Keep collapsible Detail groups after normal groups for predictable reading order.
        List<ControllerSettingGroup> detailGroups = SettingGroups.Where(g => g.IsCollapsible).ToList();
        foreach (ControllerSettingGroup detailGroup in detailGroups)
        {
            SettingGroups.Remove(detailGroup);
            SettingGroups.Add(detailGroup);
        }

        HasMatches = SettingGroups.Count > 0;
        if (showAxisTabs)
            RefreshMotionProfile(resetDistanceToAxis: false);
        UpdateCategoryHeader();
    }

    [RelayCommand]
    private void SelectAxisTab(AxisTabItemViewModel? tab)
    {
        if (tab is null || tab == SelectedAxisTab)
            return;

        if (SelectedAxisTab is not null)
            SelectedAxisTab.IsSelected = false;

        tab.IsSelected = true;
        SelectedAxisTab = tab;
        _selectedAxisIndex = tab.AxisIndex;

        ApplyView();
        RefreshMotionProfile(resetDistanceToAxis: true);
    }

    private void RebuildAxisTabs()
    {
        int previousIndex = _selectedAxisIndex;
        AxisTabs.Clear();

        var presentAxes = new SortedSet<int>();
        foreach (ControllerSetting setting in Settings)
        {
            if (IsAxisSetting(setting.Id) &&
                GrblSettingCatalog.TryGetAxisGroup(setting.Id, out int axisIndex, out _, out _))
            {
                presentAxes.Add(axisIndex);
            }
        }

        AxisTabItemViewModel? restored = null;
        foreach (int index in presentAxes)
        {
            var tab = new AxisTabItemViewModel(index, AxisLetters[index]);
            AxisTabs.Add(tab);
            if (index == previousIndex)
                restored = tab;
        }

        HasAxisTabs = AxisTabs.Count > 0;
        SelectedAxisTab = restored ?? AxisTabs.FirstOrDefault();
        if (SelectedAxisTab is not null)
        {
            SelectedAxisTab.IsSelected = true;
            _selectedAxisIndex = SelectedAxisTab.AxisIndex;
        }

        RefreshAxisTabDirtyFlags();
        RefreshMotionProfile(resetDistanceToAxis: true);
    }

    private void RefreshAxisTabDirtyFlags()
    {
        foreach (AxisTabItemViewModel tab in AxisTabs)
        {
            int mask = 1 << tab.AxisIndex;
            bool hasAxisDirty = Settings.Any(s =>
                s.IsDirty &&
                IsAxisSetting(s.Id) &&
                GrblSettingCatalog.TryGetAxisGroup(s.Id, out int axisIndex, out _, out _) &&
                axisIndex == tab.AxisIndex);

            bool hasBitDirty = Settings.Any(s =>
                s.IsDirty &&
                IsStepperAxisBitmask(s.Id) &&
                ((ParseSettingInt(s.Value) & mask) != 0) != ((ParseSettingInt(s.LoadedValue) & mask) != 0));

            tab.HasDirty = hasAxisDirty || hasBitDirty;
        }
    }

    private static int ParseSettingInt(string? text)
    {
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            return (int)Math.Round(value);

        return 0;
    }

    private void RefreshMotionProfile(bool resetDistanceToAxis)
    {
        if (SelectedAxisTab is null)
        {
            MotionProfile.UpdateFromAxisSettings(0, "X", 0, 0, 0, 0, 0, 0, resetDistanceToAxis);
            return;
        }

        int i = SelectedAxisTab.AxisIndex;
        MotionProfile.UpdateFromAxisSettings(
            i,
            SelectedAxisTab.Letter,
            GetSettingNumber(100 + i),
            GetSettingNumber(110 + i),
            GetSettingNumber(120 + i),
            GetSettingNumber(130 + i),
            GetSettingNumber(140 + i),
            GetSettingNumber(150 + i),
            resetDistanceToAxis);
    }

    private double GetSettingNumber(int id)
    {
        ControllerSetting? setting = Settings.FirstOrDefault(s => s.Id == id);
        if (setting is not null &&
            double.TryParse(setting.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
        {
            return value;
        }

        return 0;
    }

    private bool IsAxisSetting(int id) =>
        _settingGroupKeys.TryGetValue(id, out string? key) &&
        string.Equals(key, "Axes", StringComparison.OrdinalIgnoreCase);

    private bool IsStepperAxisBitmask(int id) =>
        _settingGroupKeys.TryGetValue(id, out string? key) &&
        string.Equals(key, "Stepper", StringComparison.OrdinalIgnoreCase) &&
        GrblSettingCatalog.IsAxisBitmaskSetting(id);

    private ControllerSettingRowViewModel GetOrCreateAxisBitRow(ControllerSetting setting, int axisIndex)
    {
        var key = (setting.Id, axisIndex);
        if (!_axisBitRowViewModels.TryGetValue(key, out ControllerSettingRowViewModel? vm))
        {
            vm = new ControllerSettingRowViewModel(setting, Text, axisBitIndex: axisIndex);
            _axisBitRowViewModels[key] = vm;
        }

        return vm;
    }

    private void AddToGroup(ControllerSetting row, bool commonStepperLabel = false, bool expandDetailGroups = false)
    {
        if (GrblSettingCatalog.IsDetailSetting(row.Id))
        {
            string detailName = Text("Settings_Group_Detail", "Detail settings");
            ControllerSettingGroup detailGroup = GroupFor(detailName, isCollapsible: true, isExpanded: expandDetailGroups);
            detailGroup.Settings.Add(row);
            if (_rowViewModels.TryGetValue(row.Id, out ControllerSettingRowViewModel? detailRowVm))
                detailGroup.Rows.Add(detailRowVm);
            return;
        }

        string displayGroup = row.GroupName;
        if (IsAxisSetting(row.Id) &&
            GrblSettingCatalog.TryGetAxisGroup(row.Id, out _, out string axisKey, out string axisFallback))
        {
            displayGroup = Text(axisKey, axisFallback);
        }
        else if (commonStepperLabel &&
                 _settingGroupKeys.TryGetValue(row.Id, out string? groupKey) &&
                 string.Equals(groupKey, "Stepper", StringComparison.OrdinalIgnoreCase))
        {
            displayGroup = Text("Setting_Group_StepperCommon", "Common — All Axes (Motor Timing)");
        }

        ControllerSettingGroup group = GroupFor(displayGroup);
        group.Settings.Add(row);
        if (_rowViewModels.TryGetValue(row.Id, out ControllerSettingRowViewModel? rowVm))
            group.Rows.Add(rowVm);
    }

    private bool InSelectedCategory(ControllerSetting setting)
    {
        if (SelectedCategory is null || SelectedCategory.IncludedGroupKeys.Count == 0)
            return true;

        string groupKey = _settingGroupKeys.TryGetValue(setting.Id, out string? key)
            ? key
            : GrblSettingCatalog.DefaultGroupKey;

        return SelectedCategory.IncludedGroupKeys.Contains(groupKey);
    }

    private void OnCategoryNodeSelected(SettingCategoryNode node)
    {
        if (node.IsTopLevel)
            return;

        if (_selectedCategoryKey == node.Key && SelectedCategory == node)
            return;

        _selectedCategoryKey = node.Key;
        SelectedCategory = node;
        ApplyView();
    }

    private void UpdateCategoryHeader()
    {
        if (!string.IsNullOrWhiteSpace(Filter))
        {
            int count = SettingGroups.Sum(g => g.Settings.Count);
            SelectedCategoryTitle = Format("Settings_SearchResultFormat",
                "Search results ({0})", count);
        }
        else if (SelectedCategory is not null)
        {
            SelectedCategoryTitle = SelectedCategory.Breadcrumb;
        }
        else
        {
            SelectedCategoryTitle = Text(
                GrblSettingCatalog.GetCategoryResourceKey(GrblSettingCatalog.AllCategoryKey),
                GrblSettingCatalog.GetCategoryFallback(GrblSettingCatalog.AllCategoryKey));
        }
    }

    private void RebuildCategoryTree()
    {
        string previousKey = _selectedCategoryKey;
        var expandedByKey = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (SettingCategoryNode existing in CategoryTree)
            expandedByKey[existing.Key] = existing.IsExpanded;

        CategoryTree.Clear();

        SettingCategoryNode? restoredSelection = null;

        foreach (GrblSettingCategoryDefinition category in GrblSettingCatalog.Categories)
        {
            string categoryTitle = Text(
                GrblSettingCatalog.GetCategoryResourceKey(category.Key),
                GrblSettingCatalog.GetCategoryFallback(category.Key));

            var parentGroupKeys = category.GroupKeys
                .SelectMany(GrblSettingCatalog.GetSubcategoryGroupKeys)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var parentNode = new SettingCategoryNode(
                category.Key,
                isTopLevel: true,
                includedGroupKeys: parentGroupKeys,
                OnCategoryNodeSelected)
            {
                Title = categoryTitle,
                IsExpanded = expandedByKey.TryGetValue(category.Key, out bool wasExpanded)
                    ? wasExpanded
                    : true,
            };

            int parentCount = 0;
            bool parentDirty = false;

            foreach (string groupKey in category.GroupKeys)
            {
                IReadOnlyList<string> includedKeys = GrblSettingCatalog.GetSubcategoryGroupKeys(groupKey);
                var matching = Settings.Where(s =>
                {
                    if (GrblSettingCatalog.IsHidden(s.Id))
                        return false;

                    string key = _settingGroupKeys.TryGetValue(s.Id, out string? k)
                        ? k
                        : GrblSettingCatalog.DefaultGroupKey;
                    return includedKeys.Any(ik => string.Equals(key, ik, StringComparison.OrdinalIgnoreCase));
                }).ToList();

                // Hide empty subcategories when settings are loaded so the tree stays compact.
                if (Settings.Count > 0 && matching.Count == 0)
                    continue;

                bool childDirty = matching.Any(s => s.IsDirty);
                var childNode = new SettingCategoryNode(
                    groupKey,
                    isTopLevel: false,
                    includedGroupKeys: includedKeys,
                    OnCategoryNodeSelected)
                {
                    Title = Text(
                        GrblSettingCatalog.GetGroupResourceKey(groupKey),
                        GrblSettingCatalog.GetGroupFallback(groupKey)),
                    ParentTitle = categoryTitle,
                    Count = matching.Count,
                    HasDirty = childDirty,
                };

                parentNode.Children.Add(childNode);
                parentCount += matching.Count;
                parentDirty |= childDirty;

                if (previousKey == childNode.Key)
                    restoredSelection = childNode;
            }

            if (Settings.Count == 0 || parentCount > 0)
            {
                parentNode.Count = parentCount;
                parentNode.HasDirty = parentDirty;
                CategoryTree.Add(parentNode);
            }
        }

        SettingCategoryNode? target = restoredSelection ??
                                      CategoryTree.SelectMany(c => c.Children).FirstOrDefault();
        if (target is not null)
        {
            _selectedCategoryKey = target.Key;
            SelectedCategory = target;
            target.IsSelected = true;
        }
        else
        {
            _selectedCategoryKey = string.Empty;
            SelectedCategory = null;
        }
    }

    private void RefreshCategoryDirtyFlags()
    {
        foreach (SettingCategoryNode root in CategoryTree)
        {
            if (root.IncludedGroupKeys.Count == 0)
            {
                root.HasDirty = Settings.Any(s => s.IsDirty);
                root.Count = Settings.Count;
                continue;
            }

            bool anyDirty = false;
            foreach (SettingCategoryNode child in root.Children)
            {
                child.HasDirty = Settings.Any(s =>
                    s.IsDirty &&
                    _settingGroupKeys.TryGetValue(s.Id, out string? key) &&
                    child.IncludedGroupKeys.Contains(key));
                anyDirty |= child.HasDirty;
            }

            root.HasDirty = anyDirty;
        }
    }

    /// <summary>Whether the search is looking for <paramref name="setting"/>.</summary>
    private bool Matches(ControllerSetting setting)
    {
        string filter = Filter.Trim();

        if (filter.Length == 0)
            return true;

        bool exactId = filter.StartsWith('$');
        string numericFilter = exactId ? filter[1..] : filter;

        bool idMatch = exactId
            ? numericFilter.Length > 0 &&
              setting.Id.ToString(CultureInfo.InvariantCulture)
                  .Equals(numericFilter, StringComparison.OrdinalIgnoreCase)
            : setting.Id.ToString(CultureInfo.InvariantCulture)
                  .Contains(numericFilter, StringComparison.OrdinalIgnoreCase);

        return idMatch
            || setting.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || setting.EnglishName.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || setting.Description.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || setting.GroupName.Contains(filter, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The group a row belongs in, made when the panel has not seen that name yet.</summary>
    private ControllerSettingGroup GroupFor(string? groupName, bool isCollapsible = false, bool isExpanded = true)
    {
        string name = string.IsNullOrEmpty(groupName)
            ? Text(GrblSettingCatalog.GetGroupResourceKey(GrblSettingCatalog.DefaultGroupKey), UngroupedName)
            : groupName;

        ControllerSettingGroup? group = SettingGroups.FirstOrDefault(
            g => g.GroupName == name && g.IsCollapsible == isCollapsible);

        if (group is null)
        {
            group = new ControllerSettingGroup
            {
                GroupName = name,
                IsCollapsible = isCollapsible,
                IsExpanded = isExpanded,
            };
            SettingGroups.Add(group);
        }

        return group;
    }

    private void OnCultureChanged(object? sender, string culture)
    {
        void Refresh()
        {
            foreach (ControllerSetting row in Settings)
            {
                LocalizeRow(row);
                if (_rowViewModels.TryGetValue(row.Id, out ControllerSettingRowViewModel? rowVm))
                    rowVm.RefreshLocalization();
            }
            foreach (ControllerSettingRowViewModel bitVm in _axisBitRowViewModels.Values)
                bitVm.RefreshLocalization();
            RebuildCategoryTree();
            UpdateDependentRowStates();
            MotionProfile.RefreshLocalization();
            ApplyView();
            if (Settings.Count > 0)
            {
                StatusMessage = Format("Settings_Status_Loaded",
                    "Loaded {0} settings in {1} groups.",
                    Settings.Count, SettingGroups.Count);
            }
        }

        _dispatcher.Post(Refresh);
    }

    /// <summary>
    /// Applies localized name, description, group name, and default unit from
    /// <see cref="GrblSettingCatalog"/> while preserving any controller-reported metadata when
    /// the catalog does not know the setting.
    /// </summary>
    private void LocalizeRow(ControllerSetting row)
    {
        bool hasCatalog = GrblSettingCatalog.TryGet(row.Id, out GrblSettingMetadata? meta);

        if (hasCatalog && meta is not null)
        {
            if (string.IsNullOrWhiteSpace(row.EnglishName))
                row.EnglishName = meta.EnglishName;

            string fallbackName = !string.IsNullOrWhiteSpace(row.EnglishName)
                ? row.EnglishName
                : meta.EnglishName;
            row.Name = Text(GrblSettingCatalog.GetNameResourceKey(row.Id), fallbackName);

            string fallbackDesc = !string.IsNullOrWhiteSpace(meta.EnglishDescription)
                ? meta.EnglishDescription
                : row.Description;
            row.Description = Text(GrblSettingCatalog.GetDescriptionResourceKey(row.Id), fallbackDesc);

            if (string.IsNullOrWhiteSpace(row.Unit) && !string.IsNullOrEmpty(meta.DefaultUnit))
                row.Unit = meta.DefaultUnit;
        }

        string groupKey = GrblSettingCatalog.ResolveGroupKey(row.Id, hasCatalog ? null : row.GroupName);
        _settingGroupKeys[row.Id] = groupKey;
        if (hasCatalog || string.IsNullOrWhiteSpace(row.GroupName))
        {
            row.GroupName = Text(
                GrblSettingCatalog.GetGroupResourceKey(groupKey),
                GrblSettingCatalog.GetGroupFallback(groupKey));
        }
    }

    /// <summary>A row changed: the Save button follows whether any of them is still a change.</summary>
    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ControllerSetting.Value) &&
            sender is ControllerSetting { Id: IpModeSettingId })
        {
            UpdateDependentRowStates();
        }

        if (e.PropertyName == nameof(ControllerSetting.Value) &&
            sender is ControllerSetting { Id: >= 44 and <= 49 })
        {
            UpdateDependentRowStates(clearHomingConflicts: true);
        }

        if (e.PropertyName == nameof(ControllerSetting.Value) &&
            sender is ControllerSetting changedAxisSetting &&
            IsAxisTabMode &&
            SelectedAxisTab is not null &&
            GrblSettingCatalog.TryGetAxisGroup(changedAxisSetting.Id, out int changedAxisIndex, out _, out _) &&
            changedAxisIndex == SelectedAxisTab.AxisIndex)
        {
            RefreshMotionProfile(resetDistanceToAxis: false);
        }

        if (e.PropertyName is nameof(ControllerSetting.Value) or nameof(ControllerSetting.IsDirty))
            RefreshChangedState();
    }

    private void UpdateDependentRowStates(bool clearHomingConflicts = false)
    {
        bool staticIpEditable = true;
        ControllerSetting? ipModeSetting = Settings.FirstOrDefault(s => s.Id == IpModeSettingId);
        if (ipModeSetting is not null &&
            double.TryParse(ipModeSetting.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double modeValue))
        {
            int ipMode = (int)Math.Round(modeValue);
            // Disable static IP, gateway, and netmask when using DHCP (1) or AutoIP (2).
            staticIpEditable = ipMode == 0;
        }

        foreach (int id in StaticIpSettingIds)
        {
            if (_rowViewModels.TryGetValue(id, out ControllerSettingRowViewModel? rowVm))
                rowVm.IsEnabled = staticIpEditable;
        }

        // Homing cycle phases ($44-$49): any axis checked in phase 1..N-1 is disabled in phase N..6.
        int claimedAxesMask = 0;
        foreach (int phaseId in HomingPhaseSettingIds)
        {
            if (!_rowViewModels.TryGetValue(phaseId, out ControllerSettingRowViewModel? phaseRow) ||
                phaseRow.Bitmask is null)
            {
                continue;
            }

            phaseRow.Bitmask.SetDisabledMask(claimedAxesMask);

            int phaseMask = ParseSettingInt(phaseRow.Setting.Value);
            if (clearHomingConflicts && (phaseMask & claimedAxesMask) != 0)
            {
                int cleaned = phaseMask & ~claimedAxesMask;
                phaseRow.Setting.Value = cleaned.ToString(CultureInfo.InvariantCulture);
                phaseMask = cleaned;
            }

            claimedAxesMask |= phaseMask;
        }
    }

    private void RefreshChangedState()
    {
        HasUnsavedChanges = Settings.Any(setting => setting.IsDirty);
        RefreshCategoryDirtyFlags();
        RefreshAxisTabDirtyFlags();
    }

    // ── Save ────────────────────────────────────────────

    /// <summary>
    /// Write the rows that are a change, and only those. A row the controller published a range for
    /// and the value falls outside is refused without being sent; it stays changed, so the operator
    /// can fix it and save again.
    /// </summary>
    /// <summary>True when saving controller settings is allowed in the current operation state.</summary>
    public bool CanSaveSettings => _operationState?.CanWriteSettings ?? true;

    [RelayCommand(CanExecute = nameof(CanSaveSettings))]
    private async Task SaveAllAsync(CancellationToken ct)
    {
        List<ControllerSetting> changed = Settings.Where(setting => setting.IsDirty).ToList();

        if (changed.Count == 0)
        {
            StatusMessage = Text("Settings_Status_NoChanges", "No changes to save.");
            return;
        }

        IsLoading = true;
        int saved = 0;
        var refused = new List<string>();

        foreach (ControllerSetting setting in changed)
        {
            GrblSettingValueKind kind = GrblSettingCatalog.GetValueKind(setting.Id, setting.DataType);

            if (kind == GrblSettingValueKind.Text)
            {
                if (!TryTextValue(setting, out string textValue, out string why))
                {
                    refused.Add($"${setting.Id} {why}");
                    continue;
                }

                try
                {
                    await _settings.SaveSettingAsync(setting.Id, textValue, ct);
                    setting.AcceptChanges();
                    saved++;
                }
                catch (Exception ex)
                {
                    refused.Add($"${setting.Id} ({ex.Message})");
                }

                continue;
            }

            if (!TryValue(setting, out double value, out string numWhy))
            {
                refused.Add($"${setting.Id} {numWhy}");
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
            ? Format("Settings_Status_Saved", "Saved {0} setting(s) to the controller.", saved)
            : Format("Settings_Status_SavedPartial", "Saved {0} of {1}; not written: {2}.",
                saved, changed.Count, string.Join(", ", refused));
    }

    /// <summary>
    /// The number to write for <paramref name="setting"/>, or why it cannot be written.
    /// </summary>
    /// <remarks>
    /// The range is the controller's own (<c>$ES</c>): a setting it named none for carries
    /// <see cref="double.NaN"/> and is not range-checked, where reading a missing range as zero would
    /// refuse every value.
    /// </remarks>
    private bool TryValue(ControllerSetting setting, out double value, out string why)
    {
        why = string.Empty;

        if (!double.TryParse(setting.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            why = Text("Settings_Error_NotANumber", "is not a number");
            return false;
        }

        GrblSettingValueKind kind = GrblSettingCatalog.GetValueKind(setting.Id, setting.DataType);
        if (kind == GrblSettingValueKind.Integer &&
            Math.Abs(value - Math.Truncate(value)) > 1e-9)
        {
            why = Text("Settings_Error_NotAnInteger", "must be an integer");
            return false;
        }

        if (!double.IsNaN(setting.Min) && value < setting.Min)
        {
            why = Format("Settings_Error_BelowMin",
                "is below the controller's minimum of {0}",
                setting.Min.ToString(CultureInfo.InvariantCulture));
            return false;
        }

        if (!double.IsNaN(setting.Max) && value > setting.Max)
        {
            why = Format("Settings_Error_AboveMax",
                "is above the controller's maximum of {0}",
                setting.Max.ToString(CultureInfo.InvariantCulture));
            return false;
        }

        return true;
    }

    private bool TryTextValue(ControllerSetting setting, out string value, out string why)
    {
        why = string.Empty;
        value = setting.Value?.Trim() ?? string.Empty;

        if (value.Length == 0)
        {
            why = Text("Settings_Error_EmptyText", "cannot be empty");
            return false;
        }

        if (value.IndexOfAny(['\r', '\n']) >= 0)
        {
            why = Text("Settings_Error_InvalidText", "cannot contain line breaks");
            return false;
        }

        if (setting.Id == 300)
        {
            if (value.Length > 63)
            {
                why = Text("Settings_Error_ControllerNameTooLong", "must be 63 characters or fewer");
                return false;
            }

            if (!IsValidControllerName(value))
            {
                why = Text(
                    "Settings_Error_InvalidControllerName",
                    "can only contain letters, digits, and hyphens (-)");
                return false;
            }
        }

        return true;
    }

    private static bool IsValidControllerName(string value)
    {
        foreach (char ch in value)
        {
            if (!char.IsAsciiLetterOrDigit(ch) && ch != '-')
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
        StatusMessage = Text("Settings_Status_Restored", "Settings restored from controller.");
    }

    /// <inheritdoc />
    public async Task<bool> SaveBeforeCloseAsync()
    {
        await SaveAllAsync(CancellationToken.None);
        return !HasUnsavedChanges;
    }

    /// <inheritdoc />
    public void DiscardChanges()
    {
        foreach (ControllerSettingRowViewModel rowVm in _rowViewModels.Values)
            rowVm.Revert();

        // In case a setting was added via import without a baseline value, drop those pending rows.
        for (int i = Settings.Count - 1; i >= 0; i--)
        {
            ControllerSetting setting = Settings[i];
            if (setting.IsDirty)
            {
                setting.PropertyChanged -= OnSettingChanged;
                _rowViewModels.Remove(setting.Id);
                Settings.RemoveAt(i);
            }
        }

        RefreshChangedState();
        RebuildAxisTabs();
        RebuildCategoryTree();
        UpdateDependentRowStates();
        ApplyView();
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
            StatusMessage = Text("Settings_Status_ExportCancelled", "Export cancelled.");
            return;
        }

        try
        {
            File.WriteAllText(path, text);
            StatusMessage = Format("Settings_Status_Exported",
                "Exported {0} settings to {1}.",
                Settings.Count, Path.GetFileName(path));
        }
        catch (Exception ex)
        {
            StatusMessage = Format("Settings_Status_ExportFailed", "Export failed: {0}", ex.Message);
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
            StatusMessage = Text("Settings_Status_ImportCancelled", "Import cancelled.");
            return;
        }

        string data;

        try
        {
            data = File.ReadAllText(path);
        }
        catch (Exception ex)
        {
            StatusMessage = Format("Settings_Status_ImportFailed", "Import failed: {0}", ex.Message);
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
            StatusMessage = Format("Settings_Status_ImportEmpty", "{0} held no settings.", source);
            return;
        }

        int added = 0;

        foreach (ControllerSetting incoming in imported)
        {
            ControllerSetting? row = Settings.FirstOrDefault(setting => setting.Id == incoming.Id);

            if (row is null)
            {
                row = incoming.Clone();
                LocalizeRow(row);
                row.MarkForWrite();
                AddRow(row);
                added++;
            }
            else
            {
                row.Value = incoming.Value;
            }
        }

        RebuildAxisTabs();
        RebuildCategoryTree();
        UpdateDependentRowStates();
        ApplyView();
        RefreshChangedState();

        StatusMessage = added == 0
            ? Format("Settings_Status_Imported", "Imported {0} settings from {1}. Save to apply.",
                imported.Count, source)
            : Format("Settings_Status_ImportedAdded",
                "Imported {0} settings from {1} ({2} the controller did not list). Save to apply.",
                imported.Count, source, added);
    }

    /// <summary>The file filter the head's dialog shows, in the framework's own syntax.</summary>
    private string FileFilter() =>
        Text("Settings_FileFilter", "Settings file (*.txt)|*.txt|All files (*.*)|*.*");

    private string Text(string key, string fallback) =>
        _localization?.GetString(key, fallback) ?? fallback;

    private string Format(string key, string fallbackFormat, params object[] args) =>
        string.Format(CultureInfo.CurrentUICulture, Text(key, fallbackFormat), args);
}
