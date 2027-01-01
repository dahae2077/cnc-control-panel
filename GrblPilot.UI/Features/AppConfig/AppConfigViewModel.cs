/*
 * AppConfigViewModel.cs - part of ioSender UI library
 *
 * Application configuration ViewModel: language, theme, default connection type.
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

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Communication;
using GrblPilot.UI.Services;

using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Features.Updates;
using GrblPilot.UI.Features.Workspace;

namespace GrblPilot.UI.Features.AppConfig;

/// <summary>
/// Manages application-level user preferences: language, theme, and default
/// connection stream type.  Settings are persisted through
/// <see cref="IAppConfigService"/>.
/// </summary>
public partial class AppConfigViewModel : ObservableObject, IConfirmClose
{
    private readonly IAppConfigService _config;
    private readonly IThemeService? _theme;
    private readonly ILocalizationService? _localization;
    private ConfigSnapshot? _savedSnapshot;
    private bool _suppressDirtyTracking;

    private sealed record ConfigSnapshot(
        int SelectedLanguageIndex,
        bool IsDarkTheme,
        bool StartMaximized,
        int DroDecimalPlaces,
        StreamType DefaultStreamType,
        string DefaultPort,
        int DefaultBaudRate,
        double DefaultJogFeedRate,
        int DefaultJogFeedIndex,
        string DefaultJogCustomFeed,
        int DefaultJogStepIndex,
        string DefaultJogCustomStep,
        bool IsJogStepMode,
        string JogStepSlot1,
        string JogStepSlot2,
        string JogStepSlot3,
        string JogStepSlot4,
        string JogFeedSlot1,
        string JogFeedSlot2,
        string JogFeedSlot3,
        string JogFeedSlot4);

    /// <summary>Portable GitHub updater and rollback ViewModel, when registered.</summary>
    public UpdatesViewModel? Updates { get; }

    /// <summary>Fail-safe STM32H743 firmware OTA updater ViewModel, when registered.</summary>
    public FirmwareUpdatesViewModel? FirmwareUpdates { get; }

    /// <summary>Docking workspace layout ViewModel, when registered.</summary>
    public WorkspaceHostViewModel? Workspace { get; }

    /// <summary>True when the updates module is registered.</summary>
    public bool HasUpdates => Updates is not null;

    /// <summary>True when the firmware updates module is registered.</summary>
    public bool HasFirmwareUpdates => FirmwareUpdates is not null;

    /// <summary>True when the docking workspace module is registered.</summary>
    public bool HasWorkspace => Workspace is not null;

    /// <summary>Cultures used when no localisation service is available.</summary>
    private static readonly string[] DefaultCultures = ["ko-KR", "en-US"];

    private readonly IReadOnlyList<LanguageOption> _languages;

    /// <summary>
    /// Languages the UI can actually display. Driven by
    /// <see cref="ILocalizationService.SupportedCultures"/> so the settings screen cannot
    /// offer a language the app has no strings for, and so the option order always matches
    /// the culture that <see cref="SelectedLanguageIndex"/> applies.
    /// </summary>
    public IReadOnlyList<LanguageOption> Languages => _languages;

    public AppConfigViewModel(
        IAppConfigService config,
        IThemeService? theme = null,
        ILocalizationService? localization = null,
        UpdatesViewModel? updates = null,
        FirmwareUpdatesViewModel? firmwareUpdates = null,
        WorkspaceHostViewModel? workspace = null)
    {
        _config = config;
        _theme = theme;
        _localization = localization;
        Updates = updates;
        FirmwareUpdates = firmwareUpdates;
        Workspace = workspace;

        // Built before LoadConfig so the restored language index can be applied.
        _languages = LanguageOption.FromCultures(localization?.SupportedCultures ?? DefaultCultures);
        _suppressDirtyTracking = true;
        LoadConfig();
        _savedSnapshot = CaptureSnapshot();
        _suppressDirtyTracking = false;
        BuildCategoryTree();

        if (_localization is not null)
            _localization.CultureChanged += (_, _) => RefreshCategoryTitles();
    }

    // ── Category navigation tree ────────────────────────

    /// <summary>Two-level category tree displayed in the left pane.</summary>
    public ObservableCollection<AppConfigCategoryNode> CategoryTree { get; } = new();

    /// <summary>Key of the currently selected leaf page node.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAppearanceSelected))]
    [NotifyPropertyChangedFor(nameof(IsWidgetLayoutSelected))]
    [NotifyPropertyChangedFor(nameof(IsJogSelected))]
    [NotifyPropertyChangedFor(nameof(IsUpdatesSelected))]
    private string _selectedCategoryKey = "appearance";

    /// <summary>Breadcrumb title displayed at the top of the right pane.</summary>
    [ObservableProperty]
    private string _selectedCategoryTitle = string.Empty;

    public bool IsAppearanceSelected => SelectedCategoryKey == "appearance";
    public bool IsWidgetLayoutSelected => SelectedCategoryKey == "widgetLayout";
    public bool IsJogSelected => SelectedCategoryKey == "jog";
    public bool IsUpdatesSelected => SelectedCategoryKey == "updates";

    private string Loc(string key, string fallback) =>
        _localization?.GetString(key, fallback) ?? fallback;

    private void BuildCategoryTree()
    {
        CategoryTree.Clear();

        var general = new AppConfigCategoryNode("general", isTopLevel: true);
        general.Children.Add(new AppConfigCategoryNode("appearance", isTopLevel: false, OnCategorySelected));
        general.Children.Add(new AppConfigCategoryNode("widgetLayout", isTopLevel: false, OnCategorySelected));
        CategoryTree.Add(general);

        var operation = new AppConfigCategoryNode("operation", isTopLevel: true);
        operation.Children.Add(new AppConfigCategoryNode("jog", isTopLevel: false, OnCategorySelected));
        CategoryTree.Add(operation);

        if (HasUpdates)
        {
            var system = new AppConfigCategoryNode("system", isTopLevel: true);
            system.Children.Add(new AppConfigCategoryNode("updates", isTopLevel: false, OnCategorySelected));
            CategoryTree.Add(system);
        }

        RefreshCategoryTitles();

        var initial = FindNodeByKey(SelectedCategoryKey) ?? general.Children[0];
        initial.IsSelected = true;
        SelectedCategoryKey = initial.Key;
        SelectedCategoryTitle = initial.Breadcrumb;
    }

    private void RefreshCategoryTitles()
    {
        foreach (var top in CategoryTree)
        {
            top.Title = top.Key switch
            {
                "general" => Loc("App_Cat_General", "일반"),
                "operation" => Loc("App_Cat_Operation", "조작"),
                "system" => Loc("App_Cat_System", "시스템"),
                _ => top.Key
            };

            foreach (var child in top.Children)
            {
                child.ParentTitle = top.Title;
                child.Title = child.Key switch
                {
                    "appearance" => Loc("App_AppearanceSection", "화면 및 언어"),
                    "widgetLayout" => Loc("Menu_Layout", "레이아웃"),
                    "jog" => Loc("App_JogSettings", "조그 설정"),
                    "updates" => Loc("App_UpdatesSection", "업데이트 및 롤백"),
                    _ => child.Key
                };

                if (child.Key == SelectedCategoryKey)
                    SelectedCategoryTitle = child.Breadcrumb;
            }
        }
    }

    private void OnCategorySelected(AppConfigCategoryNode node)
    {
        SelectedCategoryKey = node.Key;
        SelectedCategoryTitle = node.Breadcrumb;
    }

    private AppConfigCategoryNode? FindNodeByKey(string key)
    {
        foreach (var top in CategoryTree)
        {
            foreach (var child in top.Children)
            {
                if (child.Key == key)
                    return child;
            }
        }
        return null;
    }

    // ── Bindable properties ─────────────────────────────

    /// <summary>Index into <see cref="Languages"/>.</summary>
    [ObservableProperty]
    private int _selectedLanguageIndex;

    /// <summary>True when the dark (or dark-variant) theme is active.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLightTheme))]
    private bool _isDarkTheme;

    /// <summary>True when the light theme is active. Inverse of <see cref="IsDarkTheme"/>.</summary>
    public bool IsLightTheme
    {
        get => !IsDarkTheme;
        set => IsDarkTheme = !value;
    }

    /// <summary>True when the main window should open maximized instead of FHD-sized.</summary>
    [ObservableProperty]
    private bool _startMaximized;

    /// <summary>
    /// Decimal places of the DRO coordinates. It is also the index into <see cref="DroDecimalChoices"/>.
    /// </summary>
    [ObservableProperty]
    private int _droDecimalPlaces = DroCoordinateFormat.DefaultDecimalPlaces;

    /// <summary>The choices as the DRO would draw them: <c>0</c>, <c>0.0</c>, … one per decimal place.</summary>
    public IReadOnlyList<string> DroDecimalChoices { get; } = DroCoordinateFormat.Samples;

    /// <summary>Default connection stream type for new connections.</summary>
    [ObservableProperty]
    private StreamType _defaultStreamType = StreamType.Serial;

    /// <summary>Default serial port name offered on the connection screen.</summary>
    [ObservableProperty]
    private string _defaultPort = "COM1";

    /// <summary>Selectable baud rates for the default serial connection.</summary>
    public IReadOnlyList<int> AvailableBaudRates { get; } =
        new[] { 9600, 19200, 38400, 57600, 115200, 230400, 460800, 921600 };

    /// <summary>Default baud rate for new serial connections.</summary>
    [ObservableProperty]
    private int _defaultBaudRate = 115200;

    /// <summary>Default jog feed rate presets matching the jog panel (mm/min).</summary>
    public IReadOnlyList<double> JogFeedPresets { get; } =
        new[] { 100.0, 500.0, 1000.0, 2000.0 };

    /// <summary>Index into <see cref="JogFeedPresets"/>, or <c>JogFeedPresets.Count</c> for custom feed.</summary>
    [ObservableProperty]
    private int _defaultJogFeedIndex;

    /// <summary>Default custom jog feed rate (mm/min) used for the 5th (custom) jog strip button.</summary>
    [ObservableProperty]
    private string _defaultJogCustomFeed = "1500";

    /// <summary>Configured value for jog strip feed button 1 (mm/min).</summary>
    [ObservableProperty]
    private string _jogFeedSlot1 = "100";

    /// <summary>Configured value for jog strip feed button 2 (mm/min).</summary>
    [ObservableProperty]
    private string _jogFeedSlot2 = "500";

    /// <summary>Configured value for jog strip feed button 3 (mm/min).</summary>
    [ObservableProperty]
    private string _jogFeedSlot3 = "1000";

    /// <summary>Configured value for jog strip feed button 4 (mm/min).</summary>
    [ObservableProperty]
    private string _jogFeedSlot4 = "2000";

    /// <summary>Quick choices offered for the 4 configurable jog strip feed buttons.</summary>
    public IReadOnlyList<string> JogFeedSlotChoices { get; } =
        new[] { "100", "300", "500", "1000", "1500", "2000", "3000", "5000" };

    /// <summary>Default jog feed rate in mm/min.</summary>
    [ObservableProperty]
    private double _defaultJogFeedRate = 100;

    /// <summary>Jog step presets offered by the configuration screen (mm).</summary>
    public IReadOnlyList<double> JogStepPresets { get; } =
        new[] { 0.001, 0.01, 0.1, 1.0, 10.0 };

    /// <summary>Index into <see cref="JogStepPresets"/> for the default jog step, or <c>JogStepPresets.Count</c> for custom.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedJogStepOptionIndex))]
    [NotifyPropertyChangedFor(nameof(IsDefaultJogStepCustom))]
    private int _defaultJogStepIndex = 1;

    /// <summary>Default custom jog step distance (mm) used for the 5th (custom) jog strip button.</summary>
    [ObservableProperty]
    private string _defaultJogCustomStep = "0.001";

    /// <summary>Configured value for jog strip step button 1 ("continuous" or positive mm).</summary>
    [ObservableProperty]
    private string _jogStepSlot1 = "continuous";

    /// <summary>Configured value for jog strip step button 2 ("continuous" or positive mm).</summary>
    [ObservableProperty]
    private string _jogStepSlot2 = "0.01";

    /// <summary>Configured value for jog strip step button 3 ("continuous" or positive mm).</summary>
    [ObservableProperty]
    private string _jogStepSlot3 = "0.1";

    /// <summary>Configured value for jog strip step button 4 ("continuous" or positive mm).</summary>
    [ObservableProperty]
    private string _jogStepSlot4 = "1";

    /// <summary>Quick choices offered for the 4 configurable jog strip step buttons.</summary>
    public IReadOnlyList<string> JogStepSlotChoices { get; } =
        new[] { "연속", "0.001", "0.01", "0.1", "1", "10" };

    /// <summary>True when jogging moves a fixed step per click (default: continuous mode).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsJogContinuousMode))]
    [NotifyPropertyChangedFor(nameof(SelectedJogStepOptionIndex))]
    [NotifyPropertyChangedFor(nameof(IsDefaultJogStepCustom))]
    private bool _isJogStepMode;

    /// <summary>True when the default jog step is the custom typed distance.</summary>
    public bool IsDefaultJogStepCustom => IsJogStepMode && DefaultJogStepIndex == JogStepPresets.Count;

    /// <summary>True when jogging runs continuously while the button is held.</summary>
    public bool IsJogContinuousMode
    {
        get => !IsJogStepMode;
        set => IsJogStepMode = !value;
    }

    /// <summary>
    /// Combined selector index for the default jog step dropdown:
    /// 0 = continuous mode, 1..5 = <see cref="JogStepPresets"/>[index - 1], 6 = custom step.
    /// </summary>
    public int SelectedJogStepOptionIndex
    {
        get => IsJogStepMode
            ? Math.Clamp(DefaultJogStepIndex, 0, JogStepPresets.Count) + 1
            : 0;
        set
        {
            if (value <= 0)
            {
                IsJogStepMode = false;
            }
            else
            {
                IsJogStepMode = true;
                DefaultJogStepIndex = Math.Clamp(value - 1, 0, JogStepPresets.Count);
            }
        }
    }

    // ── Commands ─────────────────────────────────────────

    /// <summary>True when at least one setting differs from the last saved snapshot.</summary>
    [ObservableProperty]
    private bool _hasUnsavedChanges;

    private ConfigSnapshot CaptureSnapshot() => new(
        SelectedLanguageIndex,
        IsDarkTheme,
        StartMaximized,
        DroDecimalPlaces,
        DefaultStreamType,
        DefaultPort,
        DefaultBaudRate,
        DefaultJogFeedRate,
        DefaultJogFeedIndex,
        DefaultJogCustomFeed,
        DefaultJogStepIndex,
        DefaultJogCustomStep,
        IsJogStepMode,
        JogStepSlot1,
        JogStepSlot2,
        JogStepSlot3,
        JogStepSlot4,
        JogFeedSlot1,
        JogFeedSlot2,
        JogFeedSlot3,
        JogFeedSlot4);

    private void UpdateDirtyState()
    {
        if (_suppressDirtyTracking || _savedSnapshot is null)
            return;

        HasUnsavedChanges = CaptureSnapshot() != _savedSnapshot;
    }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        if (e.PropertyName is not nameof(HasUnsavedChanges)
            and not nameof(SelectedCategoryKey)
            and not nameof(SelectedCategoryTitle)
            and not nameof(IsAppearanceSelected)
            and not nameof(IsWidgetLayoutSelected)
            and not nameof(IsJogSelected)
            and not nameof(IsUpdatesSelected))
        {
            UpdateDirtyState();
        }
    }

    /// <summary>
    /// Persist the current selections to configuration storage immediately.
    /// </summary>
    [RelayCommand]
    private void SaveConfig()
    {
        _config.SetInt("AppConfig", "SelectedLanguageIndex", SelectedLanguageIndex);
        _config.SetBool("AppConfig", "IsDarkTheme", IsDarkTheme);
        _config.SetBool("AppConfig", "StartMaximized", StartMaximized);
        _config.SetInt("AppConfig", "DroDecimalPlaces", DroDecimalPlaces);
        _config.SetString("AppConfig", "DefaultStreamType", DefaultStreamType.ToString());
        _config.SetString("AppConfig", "DefaultPort", DefaultPort);
        _config.SetInt("AppConfig", "DefaultBaudRate", DefaultBaudRate);
        _config.SetInt("AppConfig", "DefaultJogFeedRate", (int)DefaultJogFeedRate);
        _config.SetInt("AppConfig", "DefaultJogFeedIndex", DefaultJogFeedIndex);
        _config.SetString("AppConfig", "DefaultJogCustomFeed", DefaultJogCustomFeed);
        _config.SetInt("AppConfig", "DefaultJogStepIndex", DefaultJogStepIndex);
        _config.SetString("AppConfig", "DefaultJogCustomStep", DefaultJogCustomStep);
        _config.SetBool("AppConfig", "IsJogStepMode", IsJogStepMode);
        _config.SetString("AppConfig", "JogStepSlot1", JogStepSlot1);
        _config.SetString("AppConfig", "JogStepSlot2", JogStepSlot2);
        _config.SetString("AppConfig", "JogStepSlot3", JogStepSlot3);
        _config.SetString("AppConfig", "JogStepSlot4", JogStepSlot4);
        _config.SetString("AppConfig", "JogFeedSlot1", JogFeedSlot1);
        _config.SetString("AppConfig", "JogFeedSlot2", JogFeedSlot2);
        _config.SetString("AppConfig", "JogFeedSlot3", JogFeedSlot3);
        _config.SetString("AppConfig", "JogFeedSlot4", JogFeedSlot4);
        _config.Save();

        _savedSnapshot = CaptureSnapshot();
        HasUnsavedChanges = false;
    }

    /// <summary>
    /// Updates and immediately persists the custom jog step value (used when the operator edits the
    /// 5th step button inline on the main jog strip).
    /// </summary>
    public void UpdateDefaultJogCustomStep(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        string trimmed = value.Trim();
        if (string.Equals(DefaultJogCustomStep, trimmed, StringComparison.Ordinal))
            return;

        DefaultJogCustomStep = trimmed;
        _config.SetString("AppConfig", "DefaultJogCustomStep", DefaultJogCustomStep);
        _config.Save();
        _savedSnapshot = CaptureSnapshot();
        HasUnsavedChanges = false;
    }

    /// <summary>
    /// Updates and immediately persists the custom jog feed value (used when the operator edits the
    /// 5th feed button inline on the main jog strip).
    /// </summary>
    public void UpdateDefaultJogCustomFeed(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        string trimmed = value.Trim();
        if (string.Equals(DefaultJogCustomFeed, trimmed, StringComparison.Ordinal))
            return;

        DefaultJogCustomFeed = trimmed;
        _config.SetString("AppConfig", "DefaultJogCustomFeed", DefaultJogCustomFeed);
        _config.Save();
        _savedSnapshot = CaptureSnapshot();
        HasUnsavedChanges = false;
    }

    /// <summary>Saves pending configuration changes immediately.</summary>
    public void Save() => SaveConfig();

    /// <inheritdoc />
    public Task<bool> SaveBeforeCloseAsync()
    {
        SaveConfig();
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    public void DiscardChanges()
    {
        if (_savedSnapshot is null)
            return;

        _suppressDirtyTracking = true;
        try
        {
            SelectedLanguageIndex = _savedSnapshot.SelectedLanguageIndex;
            IsDarkTheme = _savedSnapshot.IsDarkTheme;
            StartMaximized = _savedSnapshot.StartMaximized;
            DroDecimalPlaces = _savedSnapshot.DroDecimalPlaces;
            DefaultStreamType = _savedSnapshot.DefaultStreamType;
            DefaultPort = _savedSnapshot.DefaultPort;
            DefaultBaudRate = _savedSnapshot.DefaultBaudRate;
            DefaultJogFeedRate = _savedSnapshot.DefaultJogFeedRate;
            DefaultJogFeedIndex = _savedSnapshot.DefaultJogFeedIndex;
            DefaultJogCustomFeed = _savedSnapshot.DefaultJogCustomFeed;
            DefaultJogStepIndex = _savedSnapshot.DefaultJogStepIndex;
            DefaultJogCustomStep = _savedSnapshot.DefaultJogCustomStep;
            IsJogStepMode = _savedSnapshot.IsJogStepMode;
            JogStepSlot1 = _savedSnapshot.JogStepSlot1;
            JogStepSlot2 = _savedSnapshot.JogStepSlot2;
            JogStepSlot3 = _savedSnapshot.JogStepSlot3;
            JogStepSlot4 = _savedSnapshot.JogStepSlot4;
            JogFeedSlot1 = _savedSnapshot.JogFeedSlot1;
            JogFeedSlot2 = _savedSnapshot.JogFeedSlot2;
            JogFeedSlot3 = _savedSnapshot.JogFeedSlot3;
            JogFeedSlot4 = _savedSnapshot.JogFeedSlot4;
        }
        finally
        {
            _suppressDirtyTracking = false;
        }

        HasUnsavedChanges = false;
    }

    // ── Internal load / change handlers ─────────────────

    /// <summary>
    /// Populate properties from persisted configuration on startup.
    /// </summary>
    private void LoadConfig()
    {
        SelectedLanguageIndex = _config.GetInt("AppConfig", "SelectedLanguageIndex", 0);
        IsDarkTheme = _config.GetBool("AppConfig", "IsDarkTheme", true);
        StartMaximized = _config.GetBool("AppConfig", "StartMaximized", false);
        DroDecimalPlaces = DroCoordinateFormat.ClampDecimalPlaces(
            _config.GetInt("AppConfig", "DroDecimalPlaces", DroCoordinateFormat.DefaultDecimalPlaces));

        string streamTypeStr = _config.GetString("AppConfig", "DefaultStreamType",
            nameof(StreamType.Serial));
        if (Enum.TryParse<StreamType>(streamTypeStr, out var parsed))
            DefaultStreamType = parsed;

        DefaultPort = _config.GetString("AppConfig", "DefaultPort", "COM1");
        DefaultBaudRate = _config.GetInt("AppConfig", "DefaultBaudRate", 115200);
        DefaultJogFeedRate = _config.GetInt("AppConfig", "DefaultJogFeedRate", 100);
        int inferredFeedIndex = FeedIndexForRate(DefaultJogFeedRate);
        string customFeedFallback = inferredFeedIndex == JogFeedPresets.Count
            ? DefaultJogFeedRate.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : "1500";
        DefaultJogCustomFeed = _config.GetString("AppConfig", "DefaultJogCustomFeed", customFeedFallback);
        DefaultJogFeedIndex = _config.GetInt("AppConfig", "DefaultJogFeedIndex", inferredFeedIndex);
        DefaultJogStepIndex = _config.GetInt("AppConfig", "DefaultJogStepIndex", 1);
        DefaultJogCustomStep = _config.GetString("AppConfig", "DefaultJogCustomStep", "0.001");
        IsJogStepMode = _config.GetBool("AppConfig", "IsJogStepMode", false);
        JogStepSlot1 = _config.GetString("AppConfig", "JogStepSlot1", "continuous");
        JogStepSlot2 = _config.GetString("AppConfig", "JogStepSlot2", "0.01");
        JogStepSlot3 = _config.GetString("AppConfig", "JogStepSlot3", "0.1");
        JogStepSlot4 = _config.GetString("AppConfig", "JogStepSlot4", "1");
        JogFeedSlot1 = _config.GetString("AppConfig", "JogFeedSlot1", "100");
        JogFeedSlot2 = _config.GetString("AppConfig", "JogFeedSlot2", "500");
        JogFeedSlot3 = _config.GetString("AppConfig", "JogFeedSlot3", "1000");
        JogFeedSlot4 = _config.GetString("AppConfig", "JogFeedSlot4", "2000");
    }

    /// <summary>
    /// React to language index changes by switching the UI culture immediately.
    /// </summary>
    partial void OnSelectedLanguageIndexChanged(int value)
    {
        if (value >= 0 && value < _languages.Count)
            _localization?.Apply(_languages[value].Code);
    }

    /// <summary>
    /// React to theme changes (e.g. toggle application-wide theme).
    /// </summary>
    partial void OnIsDarkThemeChanged(bool value)
    {
        _theme?.Apply(value);
    }

    /// <summary>
    /// The theme radios are display only: clicking one runs this instead of writing back through the
    /// binding.
    /// </summary>
    /// <remarks>
    /// Measured defect (D1): with a two-way <c>IsChecked</c> binding, WPF's radio-group housekeeping —
    /// unchecking the other radio in the group — travelled back through the binding and undid the
    /// setting. The stack was
    /// <c>RadioButton.UpdateRadioButtonGroup → BindingExpression.UpdateSource → set_IsDarkTheme(false)</c>,
    /// so a view being realised could switch the theme (and the jog-mode pair had the same shape).
    /// </remarks>
    [RelayCommand]
    private void UseDarkTheme()
    {
        IsDarkTheme = true;
        _theme?.Apply(true);
        SaveConfig();
    }

    /// <summary>Applies the light theme (see <see cref="UseDarkTheme"/>).</summary>
    [RelayCommand]
    private void UseLightTheme()
    {
        IsDarkTheme = false;
        _theme?.Apply(false);
        SaveConfig();
    }

    /// <summary>Applies the step jog mode (see <see cref="UseDarkTheme"/>).</summary>
    [RelayCommand]
    private void UseJogStepMode() => IsJogStepMode = true;

    /// <summary>Applies the continuous jog mode (see <see cref="UseDarkTheme"/>).</summary>
    [RelayCommand]
    private void UseJogContinuousMode() => IsJogStepMode = false;

    partial void OnDefaultJogFeedIndexChanged(int value)
    {
        if (value >= 0 && value < JogFeedPresets.Count)
            DefaultJogFeedRate = JogFeedPresets[value];
        else if (value == JogFeedPresets.Count && double.TryParse(DefaultJogCustomFeed, out double custom) && custom > 0)
            DefaultJogFeedRate = custom;
    }

    partial void OnDefaultJogCustomFeedChanged(string value)
    {
        if (DefaultJogFeedIndex == JogFeedPresets.Count && double.TryParse(value, out double custom) && custom > 0)
            DefaultJogFeedRate = custom;
    }

    private int FeedIndexForRate(double rate)
    {
        for (int i = 0; i < JogFeedPresets.Count; i++)
        {
            if (Math.Abs(JogFeedPresets[i] - rate) < 0.001)
                return i;
        }
        return JogFeedPresets.Count;
    }

    /// <summary>
    /// React to default stream type changes.
    /// </summary>
    partial void OnDefaultStreamTypeChanged(StreamType value)
    {
        // Hook point: notify ConnectionViewModel of the new default.
    }
}

// ── Configuration service abstraction ───────────────────

/// <summary>
/// Minimal abstraction over application-configuration persistence.
/// Implement with <see cref="Microsoft.Extensions.Configuration.IConfiguration"/>,
/// a JSON / XML file, or the Windows registry as needed.
/// </summary>
public interface IAppConfigService
{
    /// <summary>Read a string value, returning <paramref name="defaultValue"/> when
    /// the key is missing.</summary>
    string GetString(string section, string key, string defaultValue = "");

    /// <summary>Read a 32-bit integer value.</summary>
    int GetInt(string section, string key, int defaultValue = 0);

    /// <summary>Read a boolean value.</summary>
    bool GetBool(string section, string key, bool defaultValue = false);

    /// <summary>Write a string value.</summary>
    void SetString(string section, string key, string value);

    /// <summary>Write a 32-bit integer value.</summary>
    void SetInt(string section, string key, int value);

    /// <summary>Write a boolean value.</summary>
    void SetBool(string section, string key, bool value);

    /// <summary>Read a floating point value. Stored with the invariant culture, so a
    /// configuration file moves between locales unchanged.</summary>
    double GetDouble(string section, string key, double defaultValue = 0d);

    /// <summary>Write a floating point value.</summary>
    void SetDouble(string section, string key, double value);

    /// <summary>Read an unsigned 32-bit value (colours are stored as ARGB).</summary>
    uint GetUInt(string section, string key, uint defaultValue = 0u);

    /// <summary>Write an unsigned 32-bit value.</summary>
    void SetUInt(string section, string key, uint value);

    /// <summary>Persist all pending changes to backing storage.</summary>
    void Save();
}
