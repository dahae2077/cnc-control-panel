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

using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Features.Console;
using GrblPilot.UI.Features.Goto;
using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Features.Jog;
using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Features.Macros;
using GrblPilot.UI.Features.Mdi;
using GrblPilot.UI.Features.Offsets;
using GrblPilot.UI.Features.Outline;
using GrblPilot.UI.Features.Settings;
using GrblPilot.UI.Features.Tools;
using GrblPilot.UI.Features.Viewer;
using GrblPilot.UI.Features.WorkParameters;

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
    public MainViewModel(IShellFeatures features)
    {
        ArgumentNullException.ThrowIfNull(features);

        // Features the chrome and the tab strip cannot work without.
        Connection = features.Require<ConnectionViewModel>();
        Status = features.Require<StatusViewModel>();
        Job = features.Require<JobViewModel>();
        Jog = features.Require<JogViewModel>();
        MDI = features.Require<MDIViewModel>();
        Console = features.Require<ConsoleViewModel>();
        Settings = features.Require<SettingsViewModel>();

        // Optional features: an absent one leaves its panel empty rather than failing the shell.
        Offsets = features.Optional<OffsetViewModel>();
        Tools = features.Optional<ToolViewModel>();
        AppConfig = features.Optional<AppConfigViewModel>();
        GCodeList = features.Optional<GCodeListViewModel>();
        MacroExecute = features.Optional<MacroExecuteViewModel>();
        Goto = features.Optional<GotoViewModel>();
        WorkParameters = features.Optional<WorkParametersViewModel>();
        Outline = features.Optional<OutlineViewModel>();
        MachinePosition = features.Optional<MachinePositionViewModel>();
        THCMonitor = features.Optional<THCMonitorViewModel>();
        Language = features.Optional<LanguageViewModel>();
        GCodeViewer = features.Optional<GCodeViewerViewModel>();
        ToolWindows = features.Optional<ToolWindowsViewModel>();

        FollowTheMachineLine();
    }

    /// <summary>
    /// Show the machine's line in the program listing.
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
        if (GCodeViewer is not { } viewer || GCodeList is not { } listing)
            return;

        listing.ShowMachineLine(viewer.MachineLine);

        viewer.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GCodeViewerViewModel.MachineLine))
                listing.ShowMachineLine(viewer.MachineLine);
        };
    }

    // ── Feature ViewModels (exposed for XAML binding) ───────

    public ConnectionViewModel Connection { get; }
    public StatusViewModel Status { get; }
    public JobViewModel Job { get; }
    public JogViewModel Jog { get; }
    public MDIViewModel MDI { get; }
    public ConsoleViewModel Console { get; }
    public SettingsViewModel Settings { get; }
    public OffsetViewModel? Offsets { get; }
    public ToolViewModel? Tools { get; }
    public AppConfigViewModel? AppConfig { get; }

    // Phase 1-2: New ViewModels for migrated controls
    public GCodeListViewModel? GCodeList { get; }
    public MacroExecuteViewModel? MacroExecute { get; }
    public GotoViewModel? Goto { get; }
    public WorkParametersViewModel? WorkParameters { get; }
    public OutlineViewModel? Outline { get; }
    public MachinePositionViewModel? MachinePosition { get; }
    public THCMonitorViewModel? THCMonitor { get; }

    public LanguageViewModel? Language { get; }

    // GCode Viewer
    public GCodeViewerViewModel? GCodeViewer { get; }

    // Auxiliary windows (About / errors / connection settings / language)
    public ToolWindowsViewModel? ToolWindows { get; }

    // ── GCode area sub-tabs (program / 3D view / console) ────────

    /// <summary>
    /// Selected sub-tab of the GCode area. The listing and the 3D view share one tab — they are a
    /// split pane, so both are on screen at once — which leaves 0 = program, 1 = console.
    /// </summary>
    [ObservableProperty]
    private int _gcodeAreaTabIndex;

    /// <summary>Index of the console sub-tab in <c>GrblTabView.axaml</c>.</summary>
    public const int ConsoleAreaTabIndex = 1;

    /// <summary>Select the console sub-tab.</summary>
    [RelayCommand]
    private void OpenConsole() => GcodeAreaTabIndex = ConsoleAreaTabIndex;

    /// <summary>Select the GCode program listing sub-tab.</summary>
    [RelayCommand]
    private void OpenProgram() => GcodeAreaTabIndex = 0;

    // ── Main tab selection (Grbl / Probing / SD / … / settings) ──

    /// <summary>Index of the selected main tab declared by <c>MainWindow.axaml</c>.</summary>
    [ObservableProperty]
    private int _mainTabIndex;

    /// <summary>
    /// Index of the "settings: app" tab. The main tab order in <c>MainWindow.axaml</c> is
    /// 0 Grbl, 1 Probing, 2 Lathe, 3 Offsets, 4 Tools, 5 Grbl settings, 6 App settings —
    /// adding or removing a tab means updating this constant.
    /// </summary>
    public const int AppSettingsTabIndex = 6;

    /// <summary>Select the application settings tab (toolbar gear button).</summary>
    [RelayCommand]
    private void OpenAppSettings() => MainTabIndex = AppSettingsTabIndex;

    // ── Window chrome ───────────────────────────────────

    [ObservableProperty]
    private string _windowTitle = "GrblPilot";

    // ── Quick panel switching (right side) ─────────────

    /// <remarks>
    /// 조그 패널은 전환 대상이 아니다 — <c>GrblTabView</c>가 우측 영역 하단에 상시
    /// 표시하므로 퀵 탭에 넣지 않는다.
    /// </remarks>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsQuickPanelMain))]
    [NotifyPropertyChangedFor(nameof(IsQuickPanelMacro))]
    [NotifyPropertyChangedFor(nameof(IsQuickPanelGoto))]
    [NotifyPropertyChangedFor(nameof(IsQuickPanelOutline))]
    [NotifyPropertyChangedFor(nameof(IsQuickPanelMachinePos))]
    private string _quickPanel = "Main";

    public bool IsQuickPanelMain => QuickPanel == "Main";
    public bool IsQuickPanelMacro => QuickPanel == "Macro";
    public bool IsQuickPanelGoto => QuickPanel == "Goto";
    public bool IsQuickPanelOutline => QuickPanel == "Outline";
    public bool IsQuickPanelMachinePos => QuickPanel == "MachinePos";

    /// <summary>우측 퀵 패널 전환 (Main/Macro/Goto/Outline/MachinePos)</summary>
    [RelayCommand]
    private void SwitchQuickPanel(string panel)
    {
        QuickPanel = panel == QuickPanel || !IsSwitchablePanel(panel) ? "Main" : panel;
    }

    /// <summary>
    /// 하단에 상시 표시되는 조그를 포함해 알 수 없는 이름은 걸러 낸다. 그대로 대입하면
    /// 어떤 패널도 보이지 않는 빈 영역만 남는다.
    /// </summary>
    private static bool IsSwitchablePanel(string panel) =>
        panel is "Macro" or "Goto" or "Outline" or "MachinePos";
}

