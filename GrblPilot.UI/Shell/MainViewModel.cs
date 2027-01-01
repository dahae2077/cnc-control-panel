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

        _diagnostics = diagnostics;
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();
        _config = config;

        _rightPanelWidth = Math.Clamp(
            _config?.GetDouble(LayoutConfigSection, RightPanelWidthKey, DefaultRightPanelWidth) ?? DefaultRightPanelWidth,
            MinRightPanelWidth, MaxRightPanelWidth);
        _programSplitRatio = Math.Clamp(
            _config?.GetDouble(LayoutConfigSection, ProgramSplitRatioKey, DefaultProgramSplitRatio) ?? DefaultProgramSplitRatio,
            MinProgramSplitRatio, MaxProgramSplitRatio);

        if (_diagnostics is not null)
        {
            SyncDiagnosticsCounts();
            _diagnostics.CountsChanged += (_, _) => _dispatcher.Post(SyncDiagnosticsCounts);
        }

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

        // The main window dims itself while a modal is up — the "why did the panel stop answering"
        // cue. The state lives in a framework-agnostic service, so the shell mirrors it into a
        // bindable flag instead of asking a window.
        IsModalOpen = modalState.IsModalOpen;
        modalState.Changed += (_, _) => IsModalOpen = modalState.IsModalOpen;

        FollowTheMachineLine();
        FollowJogDefaults();
        FollowDroDecimalPlaces();
        FollowJobLock();
        ShowTheLinkInTheTitle();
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

    /// <summary>
    /// The DRO draws as many decimals as the application settings say, from the moment they change.
    /// </summary>
    private void FollowDroDecimalPlaces()
    {
        if (AppConfig is null)
            return;

        Status.Dro.DecimalPlaces = AppConfig.DroDecimalPlaces;
        AppConfig.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppConfigViewModel.DroDecimalPlaces))
                Status.Dro.DecimalPlaces = AppConfig.DroDecimalPlaces;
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
            }
        };

        WindowTitle = TitleFor(Connection);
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

    /// <summary>Hands the machine's line to every view of the program the shell holds.</summary>
    private void ShowMachineLine(int line)
    {
        GCodeList?.ShowMachineLine(line);
        Lathe.ShowMachineLine(line);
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
    /// Whether a modal window is open. The main window raises a grey veil while it is — a modal
    /// window's owner is blocked, and on a touch panel the operator needs to see that rather than
    /// press buttons that do nothing.
    /// </summary>
    [ObservableProperty]
    private bool _isModalOpen;

    // ── Diagnostics badge (surfaces silent binding/resource/runtime warnings) ──

    private readonly IDiagnosticsService? _diagnostics;
    private readonly IUiDispatcher _dispatcher;
    private readonly IAppConfigService? _config;

    // ── Classic-mode splitter persistence ────────────────

    private const string LayoutConfigSection = "Layout";
    private const string RightPanelWidthKey = "RightPanelWidth";
    private const string ProgramSplitRatioKey = "ProgramSplitRatio";

    private const double MinRightPanelWidth = 320;
    private const double MaxRightPanelWidth = 760;
    private const double DefaultRightPanelWidth = MaxRightPanelWidth;

    private const double MinProgramSplitRatio = 0.15;
    private const double MaxProgramSplitRatio = 0.85;
    private const double DefaultProgramSplitRatio = 0.5;

    [ObservableProperty]
    private double _rightPanelWidth = DefaultRightPanelWidth;

    [ObservableProperty]
    private double _programSplitRatio = DefaultProgramSplitRatio;

    partial void OnRightPanelWidthChanged(double value)
    {
        if (_config is null || double.IsNaN(value) || value <= 0)
            return;

        double clamped = Math.Clamp(value, MinRightPanelWidth, MaxRightPanelWidth);
        _config.SetDouble(LayoutConfigSection, RightPanelWidthKey, clamped);
        _config.Save();
    }

    partial void OnProgramSplitRatioChanged(double value)
    {
        if (_config is null || double.IsNaN(value) || value <= 0 || value >= 1)
            return;

        double clamped = Math.Clamp(value, MinProgramSplitRatio, MaxProgramSplitRatio);
        _config.SetDouble(LayoutConfigSection, ProgramSplitRatioKey, clamped);
        _config.Save();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DiagnosticIssueCount))]
    [NotifyPropertyChangedFor(nameof(HasDiagnosticIssues))]
    [NotifyPropertyChangedFor(nameof(DiagnosticBadgeText))]
    private int _diagnosticWarningCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DiagnosticIssueCount))]
    [NotifyPropertyChangedFor(nameof(HasDiagnosticIssues))]
    [NotifyPropertyChangedFor(nameof(HasDiagnosticErrors))]
    [NotifyPropertyChangedFor(nameof(DiagnosticBadgeText))]
    private int _diagnosticErrorCount;

    public int DiagnosticIssueCount => DiagnosticWarningCount + DiagnosticErrorCount;
    public bool HasDiagnosticIssues => DiagnosticIssueCount > 0;
    public bool HasDiagnosticErrors => DiagnosticErrorCount > 0;
    public string DiagnosticBadgeText => HasDiagnosticErrors
        ? $"✖ {DiagnosticErrorCount} / ⚠ {DiagnosticWarningCount}"
        : $"⚠ {DiagnosticWarningCount}";

    private void SyncDiagnosticsCounts()
    {
        if (_diagnostics is null)
            return;

        DiagnosticWarningCount = _diagnostics.WarningCount;
        DiagnosticErrorCount = _diagnostics.ErrorCount;
    }

    // ── Window chrome ───────────────────────────────────

    /// <summary>The product name the window title starts from.</summary>
    private const string AppName = "GrblPilot";

    [ObservableProperty]
    private string _windowTitle = AppName;
}
