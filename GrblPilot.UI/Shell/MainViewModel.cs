/*
 * MainViewModel.cs - part of ioSender UI library
 *
 * App-level ViewModel: theme, current view, window title.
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

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Features.Console;
using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Features.Jog;
using GrblPilot.UI.Features.Lathe;
using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Features.Macros;
using GrblPilot.UI.Features.Mdi;
using GrblPilot.UI.Features.Milling;
using GrblPilot.UI.Features.Offsets;
using GrblPilot.UI.Features.Probing;
using GrblPilot.UI.Features.Settings;
using GrblPilot.UI.Features.Tools;
using GrblPilot.UI.Features.Viewer;
using GrblPilot.UI.Features.Workspace;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Shell;

/// <summary>
/// App-top ViewModel. Owns window chrome, view routing, and theme.
/// Exposes sub-ViewModels for XAML data binding via child DataContext.
/// </summary>
public partial class MainViewModel : ObservableObject
{
    /// <summary>
    /// Composes the feature ViewModels the shell binds. Each feature registers its own ViewModel
    /// (see <c>IFeatureModule</c>), so the shell asks for the ones it needs instead of enumerating
    /// twenty constructor parameters — see <see cref="IShellFeatures"/>.
    /// </summary>
    public MainViewModel(
        IShellFeatures features,
        IModalState modalState,
        IShellNavigation navigation,
        IDiagnosticsService? diagnostics = null,
        IUiDispatcher? dispatcher = null,
        IAppConfigService? config = null)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(modalState);
        ArgumentNullException.ThrowIfNull(navigation);

        _modalState = modalState;
        _config = config;

#if !DEBUG
        _programSplitRatio = Math.Clamp(
            _config?.GetDouble(LayoutConfigSection, ProgramSplitRatioKey, DefaultProgramSplitRatio) ?? DefaultProgramSplitRatio,
            MinProgramSplitRatio, MaxProgramSplitRatio);

        double savedSideWidth = _config?.GetDouble(LayoutConfigSection, SidePanelWidthKey, double.NaN) ?? double.NaN;
        _sidePanelWidth = !double.IsNaN(savedSideWidth) && savedSideWidth > 0 ? savedSideWidth : double.NaN;

        double savedWindowWidth = _config?.GetDouble(LayoutConfigSection, WindowWidthKey, DefaultWindowWidth) ?? DefaultWindowWidth;
        double savedWindowHeight = _config?.GetDouble(LayoutConfigSection, WindowHeightKey, DefaultWindowHeight) ?? DefaultWindowHeight;
        _windowWidth = savedWindowWidth > 0 ? savedWindowWidth : DefaultWindowWidth;
        _windowHeight = savedWindowHeight > 0 ? savedWindowHeight : DefaultWindowHeight;
        _windowIsMaximized = _config?.GetBool(LayoutConfigSection, WindowIsMaximizedKey, false) ?? false;
#else
        // Debug builds ignore persisted layout/window values and always keep FHD design defaults.
        _programSplitRatio = DefaultProgramSplitRatio;
        _sidePanelWidth = double.NaN;
        _windowWidth = DefaultWindowWidth;
        _windowHeight = DefaultWindowHeight;
        _windowIsMaximized = false;
#endif

        // A feature that hands the operator something to run — a wizard that just loaded a program —
        // asks for the main screen, and the shell is what answers. The request is the feature's, the
        // tab is the shell's: that is what keeps the two from having to know each other.
        navigation.MainScreenRequested += (_, _) => MainTabIndex = MainScreenTabIndex;

        // Features the chrome and the tab strip cannot work without.
        Connection = features.Require<ConnectionViewModel>();
        Status = features.Require<StatusViewModel>();
        Job = features.Require<JobViewModel>();
        Jog = features.Require<JogViewModel>();
        MDI = features.Require<MDIViewModel>();
        Console = features.Require<ConsoleViewModel>();
        Settings = features.Require<SettingsViewModel>();
        Probing = features.Require<ProbingViewModel>();
        Lathe = features.Require<LatheViewModel>();
        Milling = features.Require<MillingViewModel>();

        // Optional features: an absent one leaves its panel empty rather than failing the shell.
        Offsets = features.Optional<OffsetViewModel>();
        Tools = features.Optional<ToolViewModel>();
        AppConfig = features.Optional<AppConfigViewModel>();
        GCodeList = features.Optional<GCodeListViewModel>();
        MacroExecute = features.Optional<MacroExecuteViewModel>();
        THCMonitor = features.Optional<THCMonitorViewModel>();
        Language = features.Optional<LanguageViewModel>();
        GCodeViewer = features.Optional<GCodeViewerViewModel>();
        Workspace = features.Optional<WorkspaceHostViewModel>();
        ToolWindows = features.Optional<ToolWindowsViewModel>();

        // The jog panel's probing button asks the shell for the probing dialog: the button is the jog
        // feature's, the dialog is the probing feature's, and this is where the two are joined. With no
        // tool windows the button is a no-op rather than a dead binding.
        Jog.ProbingRequested = () => ToolWindows?.OpenProbingCommand.Execute(null);

        // ... and the other way round: the dialog carries the jog panel, because a modal blocks the
        // shell's one and positioning before a probe is the same setup step. Same join, same reason.
        Probing.Jog = Jog;

        // The main window blurs itself while any modal/overlay/history popup is up, and raises
        // the separate grey veil for modals that don't draw their own dimmed backdrop.
        IsModalOpen = modalState.IsModalOpen;
        IsModalVeilVisible = modalState.IsModalVeilVisible;
        modalState.Changed += (_, _) =>
        {
            IsModalOpen = modalState.IsModalOpen;
            IsModalVeilVisible = modalState.IsModalVeilVisible;
        };
        MDI.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MDIViewModel.IsHistoryOpen))
                OnPropertyChanged(nameof(IsBackgroundBlurred));
        };

        FollowTheMachineLine();
        FollowJobSeek();
        FollowOverridesForEta();
        FollowJogDefaults();
        FollowJobLock();
        ShowTheLinkInTheTitle();
        FollowMachineStateForAuroraUi();
    }

    private void FollowJobLock()
    {
        if (Workspace is null)
            return;

        Workspace.SetJobRunning(!Job.IsNotRunning);
        Job.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(JobViewModel.IsNotRunning))
                Workspace.SetJobRunning(!Job.IsNotRunning);
        };
    }

    /// <summary>
    /// Applies the application settings' jog defaults to the jog panel and keeps them in step while
    /// the settings dialog changes them. The settings screen is optional, so a shell without it keeps
    /// the panel's own defaults.
    /// </summary>
    /// <remarks>
    /// The mapping between the two indices lives in <see cref="JogViewModel.ApplyDefaults"/>: the
    /// settings screen lists five presets from zero, while the panel lists continuous first. The shell
    /// is the place that knows both features; neither ViewModel has to depend on the other.
    /// </remarks>
    private void FollowJogDefaults()
    {
        if (AppConfig is null)
            return;

        Jog.CustomStepCommitted = value => AppConfig.UpdateDefaultJogCustomStep(value);
        Jog.CustomFeedCommitted = value => AppConfig.UpdateDefaultJogCustomFeed(value);
        ApplyJogDefaults();

        AppConfig.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(AppConfigViewModel.DefaultJogCustomStep):
                    Jog.CustomStepText = AppConfig.DefaultJogCustomStep;
                    break;
                case nameof(AppConfigViewModel.DefaultJogCustomFeed):
                    Jog.CustomFeedText = AppConfig.DefaultJogCustomFeed;
                    break;
                case nameof(AppConfigViewModel.JogStepSlot1):
                case nameof(AppConfigViewModel.JogStepSlot2):
                case nameof(AppConfigViewModel.JogStepSlot3):
                case nameof(AppConfigViewModel.JogStepSlot4):
                    Jog.ApplyStepSlots([
                        AppConfig.JogStepSlot1,
                        AppConfig.JogStepSlot2,
                        AppConfig.JogStepSlot3,
                        AppConfig.JogStepSlot4,
                    ]);
                    break;
                case nameof(AppConfigViewModel.JogFeedSlot1):
                case nameof(AppConfigViewModel.JogFeedSlot2):
                case nameof(AppConfigViewModel.JogFeedSlot3):
                case nameof(AppConfigViewModel.JogFeedSlot4):
                    Jog.ApplyFeedSlots([
                        AppConfig.JogFeedSlot1,
                        AppConfig.JogFeedSlot2,
                        AppConfig.JogFeedSlot3,
                        AppConfig.JogFeedSlot4,
                    ]);
                    break;
                case nameof(AppConfigViewModel.DefaultJogStepIndex):
                case nameof(AppConfigViewModel.DefaultJogFeedRate):
                case nameof(AppConfigViewModel.DefaultJogFeedIndex):
                case nameof(AppConfigViewModel.IsJogStepMode):
                    ApplyJogDefaults();
                    break;
            }
        };
    }

    private void ApplyJogDefaults() =>
        Jog.ApplyDefaults(
            AppConfig!.DefaultJogStepIndex,
            AppConfig.DefaultJogFeedRate,
            AppConfig.IsJogStepMode,
            AppConfig.DefaultJogCustomStep,
            AppConfig.DefaultJogCustomFeed,
            AppConfig.DefaultJogFeedIndex,
            [
                AppConfig.JogStepSlot1,
                AppConfig.JogStepSlot2,
                AppConfig.JogStepSlot3,
                AppConfig.JogStepSlot4,
            ],
            [
                AppConfig.JogFeedSlot1,
                AppConfig.JogFeedSlot2,
                AppConfig.JogFeedSlot3,
                AppConfig.JogFeedSlot4,
            ]);

    /// <summary>
    /// Puts the link in the window title while a controller is connected — <c>COM3</c> for a serial
    /// port, <c>host:port</c> for telnet / raw TCP, <c>ws://host:port</c> for a WebSocket — so the
    /// operator can tell at a glance which machine the app is talking to. Disconnected, the title is
    /// just the app name.
    /// </summary>
    /// <remarks>
    /// The link is the connection ViewModel's one <c>ConnectionString</c>; the title is the shell's, so
    /// the shell listens instead of the connection ViewModel reaching into the window chrome.
    /// </remarks>
    private void ShowTheLinkInTheTitle()
    {
        Connection.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ConnectionViewModel.IsConnected)
                or nameof(ConnectionViewModel.ConnectionString))
            {
                WindowTitle = TitleFor(Connection);
                ConnectedMachineName = MachineNameFor(Connection);
            }
        };

        WindowTitle = TitleFor(Connection);
        ConnectedMachineName = MachineNameFor(Connection);
    }

    private static string MachineNameFor(ConnectionViewModel connection)
    {
        string link = connection.ConnectionString;
        if (connection.IsConnected && !string.IsNullOrWhiteSpace(link))
            return link;
        return AppName;
    }

    /// <summary>
    /// Tracks controller state changes to auto-switch the bottom right control card
    /// (Idle -> Spindle, Run/Hold -> Override) and keep the alarm overlay in sync.
    /// </summary>
    private void FollowMachineStateForAuroraUi()
    {
        SyncAlarmOverlay();
        Status.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(StatusViewModel.State)
                or nameof(StatusViewModel.ActiveAlarmCode)
                or nameof(StatusViewModel.IsEStop)
                or nameof(StatusViewModel.IsSafetyDoor))
            {
                SyncAlarmOverlay();
            }

            if (e.PropertyName is nameof(StatusViewModel.CanChangeWcs)
                or nameof(StatusViewModel.CanHome)
                or nameof(StatusViewModel.CanSoftReset))
            {
                if (!Status.CanChangeWcs && IsWcsPopupOpen)
                    IsWcsPopupOpen = false;
                ToggleWcsPopupCommand.NotifyCanExecuteChanged();
                SelectWcsCommand.NotifyCanExecuteChanged();
                RequestHomeConfirmCommand.NotifyCanExecuteChanged();
                RequestSoftResetConfirmCommand.NotifyCanExecuteChanged();
            }

            if (e.PropertyName == nameof(StatusViewModel.State))
            {
                if (Status.State == ControllerStatus.Idle)
                    ControlCardTabIndex = 0; // 스핀들
                else if (Status.State is ControllerStatus.Run or ControllerStatus.Hold)
                    ControlCardTabIndex = 1; // 오버라이드
            }
        };
    }

    private void SyncAlarmOverlay()
    {
        var spec = GrblAlarmPolicy.GetSpec(Status.ActiveAlarmCode);
        AlarmTitle = spec.Title;
        AlarmDescription = spec.Description;
        ShowAlarmSoftReset = spec.ShowSoftReset;
        ShowAlarmUnlock = spec.ShowUnlock;
        ShowAlarmHome = spec.ShowHome;
        IsAlarmSoftResetPrimary = spec.PrimaryAction == AlarmRecoveryAction.SoftReset;
        IsAlarmUnlockPrimary = spec.PrimaryAction == AlarmRecoveryAction.Unlock;
        IsAlarmHomePrimary = spec.PrimaryAction == AlarmRecoveryAction.Home;
        IsAlarmEStopLocked = spec.RequiresEStopRelease && Status.IsEStop;
        AlarmUnlockLabel = IsAlarmEStopLocked ? "비상 정지 해제 대기 중" : "잠금해제 ($X)";
        IsAlarmOverlayOpen = Status.IsAlarmActive;
    }

    /// <summary>The window title for a connection state: the app name, plus the link while it is open.</summary>
    private static string TitleFor(ConnectionViewModel connection)
    {
        string link = connection.ConnectionString;

        return connection.IsConnected && !string.IsNullOrWhiteSpace(link)
            ? $"{AppName} — {link}"
            : AppName;
    }

    /// <summary>
    /// Show the machine's line in every view of the program that follows it — the main screen's listing
    /// and the lathe console's script and program panes. They all read the one line the viewer works
    /// out, so they cannot disagree about where the machine is.
    /// </summary>
    /// <remarks>
    /// The viewer is what knows it: it holds the toolpath and turns the controller's reported
    /// coordinates into "how far along the path the machine has got", which is a line. The listing
    /// must not colour itself by the lines this app has had acknowledged — those lead the axes by a
    /// planner buffer, so it would show progress the machine has not made. Neither feature knows about
    /// the other; the shell is where they meet.
    /// </remarks>
    private void FollowTheMachineLine()
    {
        if (GCodeViewer is not { } viewer)
            return;

        ShowMachineLine(viewer.MachineLine);

        viewer.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GCodeViewerViewModel.MachineLine))
                ShowMachineLine(viewer.MachineLine);
        };

        // And the other way: a line the operator asks for in the viewer moves the listing to it. The shell
        // owns neither end of that — the viewer says which line is under the pointer, the listing knows how
        // to select one — so the subscription lives here, beside the one that carries the machine's line
        // the other way.
        viewer.Measure.LinePicked += (_, line) => GCodeList?.SelectLine(line);

        // And back again: the move of the line the listing has selected is drawn emphasized on the path, so
        // a line found by reading the program can be seen on the part (and the line the viewer itself asked
        // for comes back this way, which is what leaves it highlighted).
        if (GCodeList is { } listing)
        {
            listing.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(GCodeListViewModel.SelectedBlock))
                    viewer.Measure.HighlightedLine = listing.SelectedBlock?.LineNum ?? 0u;
            };
        }
    }

    /// <summary>
    /// Keeps the job progress slider and the NC code listing synchronized like a music player seek bar
    /// whenever the job is not running.
    /// </summary>
    private void FollowJobSeek()
    {
        if (GCodeList is not { } listing)
            return;

        Job.SeekRequested += (_, line) => listing.SelectLine((uint)line);

        listing.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GCodeListViewModel.SelectedBlock) && Job.IsNotRunning)
            {
                if (listing.SelectedBlock is { } block)
                    Job.SyncLineFromEditor((int)block.LineNum);
            }
        };
    }

    /// <summary>
    /// Mirrors feed and rapid override percentages into the job ETA model so remaining time scales
    /// immediately (O(1)) without re-parsing the NC program.
    /// </summary>
    private void FollowOverridesForEta()
    {
        Job.Eta.SetOverrides(Status.Overrides.FeedOverride, Status.Overrides.RapidOverride);
        Status.Overrides.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(OverrideViewModel.FeedOverride)
                or nameof(OverrideViewModel.RapidOverride))
            {
                Job.Eta.SetOverrides(Status.Overrides.FeedOverride, Status.Overrides.RapidOverride);
            }
        };
    }

    /// <summary>Hands the machine's line to every view of the program and to the runner (one-way).</summary>
    private void ShowMachineLine(int line)
    {
        GCodeList?.ShowMachineLine(line);
        Lathe.ShowMachineLine(line);
        if (line > 0)
            Job.NotifyExecutingLine(line);
    }

    // ── Feature ViewModels (exposed for XAML binding) ───────

    public ConnectionViewModel Connection { get; }
    public StatusViewModel Status { get; }
    public JobViewModel Job { get; }
    public JogViewModel Jog { get; }
    public MDIViewModel MDI { get; }
    public ConsoleViewModel Console { get; }
    public SettingsViewModel Settings { get; }
    public ProbingViewModel Probing { get; }
    public LatheViewModel Lathe { get; }
    public MillingViewModel Milling { get; }
    public OffsetViewModel? Offsets { get; }
    public ToolViewModel? Tools { get; }
    public AppConfigViewModel? AppConfig { get; }

    // Shell-hosted feature ViewModels
    public GCodeListViewModel? GCodeList { get; }
    public MacroExecuteViewModel? MacroExecute { get; }
    public THCMonitorViewModel? THCMonitor { get; }

    // ── Macro flyout drawer (right edge of the main tab body) ──

    /// <summary>
    /// Whether the collapsible macro flyout on the right edge of the main tab body is open.
    /// Defaults to false so the macro panel does not consume a permanent column.
    /// </summary>
    [ObservableProperty]
    private bool _isMacrosOpen;

    /// <summary>Toggle the macro flyout open or closed.</summary>
    [RelayCommand]
    private void ToggleMacros() => IsMacrosOpen = !IsMacrosOpen;

    /// <summary>Close the macro flyout.</summary>
    [RelayCommand]
    private void CloseMacros() => IsMacrosOpen = false;

    public LanguageViewModel? Language { get; }

    // GCode Viewer
    public GCodeViewerViewModel? GCodeViewer { get; }

    // Docking workspace (optional)
    public WorkspaceHostViewModel? Workspace { get; }

    // Auxiliary windows (About / errors / connection settings / language)
    public ToolWindowsViewModel? ToolWindows { get; }

    // ── GCode area sub-tabs (program / console) ────────

    /// <summary>
    /// Selected sub-tab of the GCode area. The program tab is the toolpath alone (the listing is in the
    /// widgets column), which leaves 0 = program, 1 = console.
    /// </summary>
    [ObservableProperty]
    private int _gcodeAreaTabIndex;

    /// <summary>Index of the console sub-tab in <c>GrblTabView.axaml</c>.</summary>
    private const int ConsoleAreaTabIndex = 1;

    /// <summary>Select the console sub-tab.</summary>
    [RelayCommand]
    private void OpenConsole() => GcodeAreaTabIndex = ConsoleAreaTabIndex;

    /// <summary>Select the GCode program (toolpath) sub-tab.</summary>
    [RelayCommand]
    private void OpenProgram() => GcodeAreaTabIndex = 0;

    // ── Main tab selection (Main / Lathe / Milling / Offsets / Tools) ──

    /// <summary>Index of the shell's main operating screen — the rail's first tab (job, DRO, program).</summary>
    private const int MainScreenTabIndex = 0;

    /// <summary>Index of the selected main tab declared by <c>MainWindow.xaml</c>.</summary>
    /// <remarks>
    /// The rail holds the screens an operator drives the machine with. The settings screens are not
    /// tabs any more — they open as modal dialogs from the "설정" menu (<c>ToolWindowsViewModel</c>),
    /// so there is no settings index to keep in step with the strip.
    /// </remarks>
    [ObservableProperty]
    private int _mainTabIndex;

    // ── Modal dimming ───────────────────────────────────

    /// <summary>
    /// Whether any modal window is open (including self-dimming Aurora overlays). Contributes to
    /// <see cref="IsBackgroundBlurred"/>.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBackgroundBlurred))]
    private bool _isModalOpen;

    /// <summary>
    /// Whether a modal window needing the shell's separate grey dimming veil is open.
    /// False for self-dimming Aurora overlays so two dark layers do not stack.
    /// </summary>
    [ObservableProperty]
    private bool _isModalVeilVisible;

    /// <summary>
    /// Single shared flag driving the shell's background blur whenever any modal window,
    /// overlay dialog, or the MDI history popup is open.
    /// </summary>
    public bool IsBackgroundBlurred =>
        IsModalOpen || IsConfirmOverlayOpen || IsAlarmOverlayOpen || MDI.IsHistoryOpen;

    private readonly IModalState _modalState;
    private readonly IAppConfigService? _config;

    // ── Classic-mode window & splitter persistence (Release only; Debug keeps FHD defaults) ──

    private const string LayoutConfigSection = "Layout";
    private const string ProgramSplitRatioKey = "ProgramSplitRatio";
    private const string SidePanelWidthKey = "SidePanelWidth";
    private const string WindowWidthKey = "WindowWidth";
    private const string WindowHeightKey = "WindowHeight";
    private const string WindowIsMaximizedKey = "WindowIsMaximized";

    private const double MinProgramSplitRatio = 0.15;
    private const double MaxProgramSplitRatio = 0.85;
    private const double DefaultProgramSplitRatio = 0.52;
    private const double DefaultWindowWidth = 1920;
    private const double DefaultWindowHeight = 1080;

    [ObservableProperty]
    private double _programSplitRatio = DefaultProgramSplitRatio;

    [ObservableProperty]
    private double _sidePanelWidth = double.NaN;

    [ObservableProperty]
    private double _windowWidth = DefaultWindowWidth;

    [ObservableProperty]
    private double _windowHeight = DefaultWindowHeight;

    [ObservableProperty]
    private bool _windowIsMaximized;

    partial void OnProgramSplitRatioChanged(double value)
    {
#if !DEBUG
        if (_config is null || double.IsNaN(value) || value <= 0 || value >= 1)
            return;

        double clamped = Math.Clamp(value, MinProgramSplitRatio, MaxProgramSplitRatio);
        _config.SetDouble(LayoutConfigSection, ProgramSplitRatioKey, clamped);
        _config.Save();
#endif
    }

    partial void OnSidePanelWidthChanged(double value)
    {
#if !DEBUG
        if (_config is null || double.IsNaN(value) || value <= 0)
            return;

        _config.SetDouble(LayoutConfigSection, SidePanelWidthKey, Math.Round(value, 1));
        _config.Save();
#endif
    }

    /// <summary>
    /// Persists the main window size and maximized state in Release builds.
    /// In Debug builds this is a no-op so FHD defaults are preserved.
    /// </summary>
    public void SaveWindowPlacement(double width, double height, bool isMaximized)
    {
#if !DEBUG
        if (_config is null || double.IsNaN(width) || double.IsNaN(height) || width <= 0 || height <= 0)
            return;

        double roundedW = Math.Round(width, 0);
        double roundedH = Math.Round(height, 0);
        WindowWidth = roundedW;
        WindowHeight = roundedH;
        WindowIsMaximized = isMaximized;

        _config.SetDouble(LayoutConfigSection, WindowWidthKey, roundedW);
        _config.SetDouble(LayoutConfigSection, WindowHeightKey, roundedH);
        _config.SetBool(LayoutConfigSection, WindowIsMaximizedKey, isMaximized);
        _config.Save();
#endif
    }

    // ── Window chrome ───────────────────────────────────

    /// <summary>The product name the window title starts from.</summary>
    private const string AppName = "GrblPilot";

    [ObservableProperty]
    private string _windowTitle = AppName;

    /// <summary>Connected machine name shown in the Aurora Focus header bar.</summary>
    [ObservableProperty]
    private string _connectedMachineName = AppName;

    // ── Header WCS popover (G54 ~ G59) ──────────────────

    private IDisposable? _wcsModalToken;

    [ObservableProperty]
    private bool _isWcsPopupOpen;

    partial void OnIsWcsPopupOpenChanged(bool value)
    {
        if (value)
        {
            _wcsModalToken ??= _modalState.Begin();
        }
        else
        {
            _wcsModalToken?.Dispose();
            _wcsModalToken = null;
        }
    }

    private bool CanChangeWcs => Status.CanChangeWcs;
    private bool CanRequestHome => Status.CanHome;
    private bool CanRequestSoftReset => Status.CanSoftReset;

    [RelayCommand(CanExecute = nameof(CanChangeWcs))]
    private void ToggleWcsPopup() => IsWcsPopupOpen = !IsWcsPopupOpen;

    [RelayCommand(CanExecute = nameof(CanChangeWcs))]
    private async Task SelectWcsAsync(string? wcs)
    {
        IsWcsPopupOpen = false;
        if (!string.IsNullOrWhiteSpace(wcs))
            await Status.SetWcsCommand.ExecuteAsync(wcs);
    }

    // ── Right bottom contextual card (0 = 스핀들, 1 = 오버라이드) ──

    [ObservableProperty]
    private int _controlCardTabIndex;

    [RelayCommand]
    private void SelectSpindleTab() => ControlCardTabIndex = 0;

    [RelayCommand]
    private void SelectOverrideTab() => ControlCardTabIndex = 1;

    // ── Confirm overlay (호밍 / 소프트 리셋 / 종료) ──────

    private Action? _pendingConfirmAction;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBackgroundBlurred))]
    private bool _isConfirmOverlayOpen;

    [ObservableProperty]
    private string _confirmTitle = string.Empty;

    [ObservableProperty]
    private string _confirmDescription = string.Empty;

    [ObservableProperty]
    private string _confirmPrimaryText = "확인";

    [ObservableProperty]
    private string _confirmCancelText = "취소";

    /// <summary>Accent tone for confirm ring: "aurora", "amber", or "danger".</summary>
    [ObservableProperty]
    private string _confirmRingTone = "aurora";

    [RelayCommand(CanExecute = nameof(CanRequestHome))]
    private void RequestHomeConfirm()
    {
        if (!Status.CanHome) return;
        OpenConfirm("호밍 실행", "모든 축이 원점 스위치 방향으로 이동합니다.\n주변에 간섭물이 없는지 확인하세요.", "호밍 실행", "aurora",
            () => Status.HomeCommand.Execute(null));
    }

    [RelayCommand(CanExecute = nameof(CanRequestSoftReset))]
    private void RequestSoftResetConfirm()
    {
        if (!Status.CanSoftReset) return;
        OpenConfirm("소프트 리셋", "현재 동작과 대기 중인 명령을 즉시 중단합니다.\n위치 재확인이 필요할 수 있습니다.", "리셋 실행", "amber",
            () => Status.SoftResetCommand.Execute(null));
    }

    [RelayCommand]
    private void RequestStopJobConfirm()
    {
        if (!Job.CanStop) return;
        OpenConfirm("가공 종료", "진행 중인 가공 프로그램을 종료합니다.\n다시 시작하면 처음 또는 지정 줄부터 실행됩니다.", "종료", "danger",
            () => Job.StopJobCommand.Execute(null));
    }

    [RelayCommand]
    private void RequestCancelEditConfirm()
    {
        if (GCodeList is not { IsEditing: true } gcodeList) return;
        if (!gcodeList.HasUnsavedChanges)
        {
            gcodeList.CancelEditCommand.Execute(null);
            return;
        }

        OpenConfirm(
            "편집 취소",
            "저장하지 않은 변경사항이 있습니다.\n저장하지 않고 읽기 모드로 돌아가시겠습니까?",
            "버리고 돌아가기",
            "amber",
            () => gcodeList.CancelEditCommand.Execute(null));
    }

    private void OpenConfirm(string title, string description, string primaryText, string tone, Action action)
    {
        ConfirmTitle = title;
        ConfirmDescription = description;
        ConfirmPrimaryText = primaryText;
        ConfirmCancelText = "취소";
        ConfirmRingTone = tone;
        _pendingConfirmAction = action;
        IsConfirmOverlayOpen = true;
    }

    [RelayCommand]
    private void ExecuteConfirm()
    {
        var action = _pendingConfirmAction;
        _pendingConfirmAction = null;
        IsConfirmOverlayOpen = false;
        action?.Invoke();
    }

    [RelayCommand]
    private void CancelConfirm()
    {
        _pendingConfirmAction = null;
        IsConfirmOverlayOpen = false;
    }

    // ── Alarm overlay (cannot be dismissed with ×) ──────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBackgroundBlurred))]
    private bool _isAlarmOverlayOpen;

    [ObservableProperty]
    private string _alarmTitle = "알 수 없는 알람";

    [ObservableProperty]
    private string _alarmDescription = string.Empty;

    [ObservableProperty]
    private bool _showAlarmSoftReset = true;

    [ObservableProperty]
    private bool _showAlarmUnlock = true;

    [ObservableProperty]
    private bool _showAlarmHome = true;

    [ObservableProperty]
    private bool _isAlarmSoftResetPrimary;

    [ObservableProperty]
    private bool _isAlarmUnlockPrimary;

    [ObservableProperty]
    private bool _isAlarmHomePrimary;

    [ObservableProperty]
    private bool _isAlarmEStopLocked;

    [ObservableProperty]
    private string _alarmUnlockLabel = "잠금해제 ($X)";
}
