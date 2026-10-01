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

namespace ioSender.UI.ViewModels;

/// <summary>
/// App-top ViewModel. Owns window chrome, view routing, and theme.
/// Exposes sub-ViewModels for XAML data binding via child DataContext.
/// </summary>
public partial class MainViewModel : ObservableObject
{
    public MainViewModel(
        ConnectionViewModel connection,
        StatusViewModel status,
        JobViewModel job,
        JogViewModel jog,
        MDIViewModel mdi,
        ConsoleViewModel console,
        SettingsViewModel settings,
        OffsetViewModel? offsets = null,
        ToolViewModel? tools = null,
        AppConfigViewModel? appConfig = null,
        GCodeListViewModel? gcodeList = null,
        MacroExecuteViewModel? macroExecute = null,
        GotoViewModel? gotoView = null,
        WorkParametersViewModel? workParameters = null,
        OutlineViewModel? outline = null,
        MachinePositionViewModel? machinePosition = null,
        THCMonitorViewModel? thcMonitor = null,
        LanguageViewModel? language = null,
        GCodeViewerViewModel? gcodeViewer = null,
        ToolWindowsViewModel? toolWindows = null)
    {
        Connection = connection;
        Status = status;
        Job = job;
        Jog = jog;
        MDI = mdi;
        Console = console;
        Settings = settings;
        Offsets = offsets;
        Tools = tools;
        AppConfig = appConfig;
        GCodeList = gcodeList;
        MacroExecute = macroExecute;
        Goto = gotoView;
        WorkParameters = workParameters;
        Outline = outline;
        MachinePosition = machinePosition;
        THCMonitor = thcMonitor;
        Language = language;
        GCodeViewer = gcodeViewer;
        ToolWindows = toolWindows;
    }

    // ── Sub-ViewModels (exposed for XAML binding) ───────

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

    /// <summary>Selected sub-tab of the GCode area. 2 = console.</summary>
    [ObservableProperty]
    private int _gcodeAreaTabIndex;

    /// <summary>Select the console sub-tab.</summary>
    [RelayCommand]
    private void OpenConsole() => GcodeAreaTabIndex = 2;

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
    private string _windowTitle = "ioSender";

    [ObservableProperty]
    private string _currentView = "GRBL";


    // ── Quick panel switching (right side) ─────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsQuickPanelMain))]
    [NotifyPropertyChangedFor(nameof(IsQuickPanelJog))]
    [NotifyPropertyChangedFor(nameof(IsQuickPanelMacro))]
    [NotifyPropertyChangedFor(nameof(IsQuickPanelGoto))]
    [NotifyPropertyChangedFor(nameof(IsQuickPanelOutline))]
    [NotifyPropertyChangedFor(nameof(IsQuickPanelMachinePos))]
    private string _quickPanel = "Main";

    public bool IsQuickPanelMain => QuickPanel == "Main";
    public bool IsQuickPanelJog => QuickPanel == "Jog";
    public bool IsQuickPanelMacro => QuickPanel == "Macro";
    public bool IsQuickPanelGoto => QuickPanel == "Goto";
    public bool IsQuickPanelOutline => QuickPanel == "Outline";
    public bool IsQuickPanelMachinePos => QuickPanel == "MachinePos";

    /// <summary>우측 퀵 패널 전환 (Main/Jog/Macro/Goto/Outline/MachinePos)</summary>
    [RelayCommand]
    private void SwitchQuickPanel(string panel)
    {
        QuickPanel = panel == QuickPanel ? "Main" : panel;
    }

    /// <summary>
    /// Switch the active tool view by name (e.g. "GRBL", "Probing", "Settings").
    /// </summary>
    [RelayCommand]
    private void SwitchView(string viewName)
    {
        if (!string.IsNullOrWhiteSpace(viewName))
            CurrentView = viewName;
    }

}

