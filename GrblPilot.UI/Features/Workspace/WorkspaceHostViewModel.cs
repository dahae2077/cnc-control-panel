using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Workspace;

/// <summary>Selectable preset entry exposed to menus and layout pickers.</summary>
public sealed partial class WorkspacePresetItemViewModel : ObservableObject
{
    private readonly Action<string> _apply;

    public WorkspacePresetItemViewModel(string presetId, string displayName, bool isBuiltIn, bool isActive, Action<string> apply)
    {
        PresetId = presetId;
        DisplayName = displayName;
        IsBuiltIn = isBuiltIn;
        _isActive = isActive;
        _apply = apply;
    }

    public string PresetId { get; }
    public string DisplayName { get; }
    public bool IsBuiltIn { get; }

    [ObservableProperty]
    private bool _isActive;

    [RelayCommand]
    private void Select() => _apply(PresetId);
}

/// <summary>Checkable menu/list item controlling visibility of a widget instance.</summary>
public sealed partial class WidgetVisibilityItemViewModel : ObservableObject
{
    private readonly Action<string, bool> _toggle;

    public WidgetVisibilityItemViewModel(string instanceId, string displayName, bool isVisible, bool canToggle, Action<string, bool> toggle)
    {
        InstanceId = instanceId;
        DisplayName = displayName;
        _isVisible = isVisible;
        CanToggle = canToggle;
        _toggle = toggle;
    }

    public string InstanceId { get; }
    public string DisplayName { get; }
    public bool CanToggle { get; }

    [ObservableProperty]
    private bool _isVisible;

    [RelayCommand]
    private void Toggle() => _toggle(InstanceId, !IsVisible);
}

/// <summary>
/// ViewModel bridging <see cref="IWorkspaceLayoutService"/> to the shell menus and dock host.
/// </summary>
public sealed partial class WorkspaceHostViewModel : ObservableObject
{
    private const string ConfigSection = "Workspace";
    private const string KeyDockEnabled = "IsDockWorkspaceEnabled";
    private const string KeyAutoLockDuringJob = "AutoLockDuringJob";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly IAppConfigService? _appConfig;
    private readonly IFileDialogService? _fileDialog;

    public IWorkspaceLayoutService LayoutService { get; }
    public IWidgetRegistry Registry { get; }

    public ObservableCollection<WorkspacePresetItemViewModel> Presets { get; } = [];
    public ObservableCollection<WidgetVisibilityItemViewModel> Widgets { get; } = [];

    [ObservableProperty]
    private bool _isDockWorkspaceEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEffectiveLocked))]
    private bool _isLayoutLocked;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEffectiveLocked))]
    private bool _autoLockDuringJob = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEffectiveLocked))]
    private bool _isJobRunning;

    /// <summary>
    /// True when layout editing must be blocked (either manually locked or auto-locked during a job).
    /// </summary>
    public bool IsEffectiveLocked => IsLayoutLocked || (AutoLockDuringJob && IsJobRunning);

    public WorkspaceHostViewModel(
        IWorkspaceLayoutService layoutService,
        IWidgetRegistry registry,
        IAppConfigService? appConfig = null,
        IFileDialogService? fileDialog = null)
    {
        LayoutService = layoutService ?? throw new ArgumentNullException(nameof(layoutService));
        Registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _appConfig = appConfig;
        _fileDialog = fileDialog;

        if (_appConfig is not null)
        {
            _isDockWorkspaceEnabled = _appConfig.GetBool(ConfigSection, KeyDockEnabled, false);
            _autoLockDuringJob = _appConfig.GetBool(ConfigSection, KeyAutoLockDuringJob, true);
        }

        SyncFromService();
        LayoutService.LayoutChanged += (_, _) => SyncFromService();
    }

    public void SetJobRunning(bool isRunning) => IsJobRunning = isRunning;

    partial void OnIsDockWorkspaceEnabledChanged(bool value)
    {
        if (_appConfig is null)
            return;

        _appConfig.SetBool(ConfigSection, KeyDockEnabled, value);
        _appConfig.Save();
    }

    partial void OnAutoLockDuringJobChanged(bool value)
    {
        if (_appConfig is null)
            return;

        _appConfig.SetBool(ConfigSection, KeyAutoLockDuringJob, value);
        _appConfig.Save();
    }

    [RelayCommand]
    private void ToggleDockWorkspace() => IsDockWorkspaceEnabled = !IsDockWorkspaceEnabled;

    [RelayCommand]
    private void ToggleLayoutLock()
    {
        LayoutService.SetLayoutLocked(!LayoutService.Current.IsLayoutLocked);
        LayoutService.Save();
    }

    [RelayCommand]
    private void ToggleAutoLockDuringJob() => AutoLockDuringJob = !AutoLockDuringJob;

    [RelayCommand]
    private void ResetLayout()
    {
        LayoutService.ResetToDefault();
        LayoutService.Save();
    }

    [RelayCommand]
    private void ApplyPreset(string presetId)
    {
        if (string.IsNullOrWhiteSpace(presetId))
            return;

        if (LayoutService.ApplyPreset(presetId))
            LayoutService.Save();
    }

    [RelayCommand]
    private void SaveCurrentAsPreset()
    {
        int userCount = LayoutService.GetPresets().Count(p => !p.IsBuiltIn) + 1;
        string name = $"사용자 레이아웃 {userCount}";
        LayoutService.SaveCurrentAsPreset(name);
        LayoutService.Save();
    }

    [RelayCommand]
    private void ExportLayout()
    {
        if (_fileDialog is null)
            return;

        string? path = _fileDialog.SaveFile(
            "레이아웃 내보내기",
            "JSON 파일 (*.json)|*.json",
            "grblpilot-layout.json");
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            string json = JsonSerializer.Serialize(LayoutService.Current, JsonOptions);
            File.WriteAllText(path, json);
        }
        catch
        {
            // Keep UI responsive; file errors are handled outside this ViewModel.
        }
    }

    [RelayCommand]
    private void ImportLayout()
    {
        if (_fileDialog is null)
            return;

        string? path = _fileDialog.OpenFile(
            "레이아웃 가져오기",
            "JSON 파일 (*.json)|*.json");
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return;

        try
        {
            string json = File.ReadAllText(path);
            WorkspaceLayout? imported = JsonSerializer.Deserialize<WorkspaceLayout>(json, JsonOptions);
            if (imported is null)
                return;

            string presetId = $"import.{Guid.NewGuid():N}";
            var preset = new WorkspacePreset
            {
                PresetId = presetId,
                DisplayName = Path.GetFileNameWithoutExtension(path),
                IsBuiltIn = false,
                Layout = imported,
            };
            if (LayoutService.ImportPreset(preset))
                LayoutService.Save();
        }
        catch
        {
            // Ignore malformed external file.
        }
    }

    public void SetWidgetVisibility(string instanceId, bool isVisible)
    {
        if (LayoutService.SetWidgetVisibility(instanceId, isVisible))
            LayoutService.Save();
    }

    public void SaveSetting(string instanceId, string key, JsonElement value)
    {
        if (LayoutService.SetWidgetSetting(instanceId, key, value))
            LayoutService.Save();
    }

    private void SyncFromService()
    {
        IsLayoutLocked = LayoutService.Current.IsLayoutLocked;
        string activeId = LayoutService.Current.ActivePresetId;

        Presets.Clear();
        foreach (WorkspacePreset preset in LayoutService.GetPresets())
        {
            Presets.Add(new WorkspacePresetItemViewModel(
                preset.PresetId,
                preset.DisplayName,
                preset.IsBuiltIn,
                string.Equals(preset.PresetId, activeId, StringComparison.Ordinal),
                ApplyPreset));
        }

        Widgets.Clear();
        foreach (WidgetInstanceState state in LayoutService.Current.Widgets.Values.OrderBy(w => w.InstanceId, StringComparer.Ordinal))
        {
            WidgetDescriptor? descriptor = Registry.Find(state.WidgetId);
            bool canToggle = descriptor is null || (descriptor.CanClose && !descriptor.IsSafetyPinned);
            string label = !string.IsNullOrWhiteSpace(state.CustomTitle)
                ? state.CustomTitle
                : GetFallbackLabel(state.WidgetId);

            Widgets.Add(new WidgetVisibilityItemViewModel(
                state.InstanceId,
                label,
                state.IsVisible,
                canToggle,
                SetWidgetVisibility));
        }
    }

    private static string GetFallbackLabel(string widgetId) => widgetId switch
    {
        BuiltInWorkspace.Widgets.ToolpathViewer => "3D 뷰어",
        BuiltInWorkspace.Widgets.GCodeList => "G코드 목록",
        BuiltInWorkspace.Widgets.Console => "콘솔",
        BuiltInWorkspace.Widgets.DroJog => "DRO / 조그",
        BuiltInWorkspace.Widgets.Coolant => "냉각수",
        BuiltInWorkspace.Widgets.Spindle => "스핀들",
        BuiltInWorkspace.Widgets.Overrides => "오버라이드",
        BuiltInWorkspace.Widgets.Mdi => "MDI",
        BuiltInWorkspace.Widgets.Macros => "매크로",
        BuiltInWorkspace.Widgets.ThcMonitor => "THC 모니터",
        _ => widgetId,
    };
}
