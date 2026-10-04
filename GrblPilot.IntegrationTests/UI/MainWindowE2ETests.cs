using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GrblPilot.Avalonia.App.Controls;
using GrblPilot.Avalonia.App.Extensions;
using GrblPilot.Avalonia.App.Features.Connection;
using GrblPilot.Avalonia.App.Features.Console;
using GrblPilot.Avalonia.App.Features.Job;
using GrblPilot.Avalonia.App.Features.Jog;
using GrblPilot.Core.Job;
using GrblPilot.Avalonia.App.Features.MachineStatus;
using GrblPilot.Avalonia.App.Features.Mdi;
using GrblPilot.Avalonia.App.Features.Offsets;
using GrblPilot.Avalonia.App.Features.Settings;
using GrblPilot.Avalonia.App.Features.Viewer;
using GrblPilot.Avalonia.App.Shell;
using GrblPilot.Core.Grbl;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Features.Console;
using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Features.Jog;
using GrblPilot.UI.Shell;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// End-to-end UI tests using Avalonia Headless XUnit.
/// Opens MainWindow with full DI and verifies the composition that MainWindow.axaml
/// actually declares. The Grbl tab hosts its job/spindle/feed controls inline, keeps the
/// jog panel pinned at the bottom of the right column, and switches Macro/Goto/Outline/
/// MachinePos via MainViewModel.QuickPanel — so tests inspect the logical tree and drive
/// the quick-panel state directly.
/// </summary>
public class MainWindowE2ETests : IDisposable
{
    private readonly IHost _host;
    private readonly MainViewModel _vm;

    public MainWindowE2ETests()
    {
        // Same composition root as the production app: the headless tests exercise the
        // real WindowService/ThemeService/UrlService, not test doubles.
        _host = Host.CreateDefaultBuilder([])
            .ConfigureServices((_, services) => services.AddGrblPilotAvaloniaApp())
            .ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.None))
            .Build();

        _host.Start();
        _vm = _host.Services.GetRequiredService<MainViewModel>();
    }

    // -- Window / layout tests --------------------------

    [AvaloniaFact]
    public void MainWindow_Opens_WithCorrectTitle()
    {
        var window = CreateWindow();
        window.Title.Should().Be("GrblPilot");
    }

    [AvaloniaFact]
    public void MainWindow_Contains_TabControl()
    {
        var window = CreateWindow();
        var tabControl = FindVisualDescendant<TabControl>(window);
        tabControl.Should().NotBeNull("MainWindow must contain a TabControl");
        tabControl!.ItemCount.Should().Be(7,
            "Grbl, Probing, Lathe, Offsets, Tools, Grbl settings, App settings");
    }

    [AvaloniaFact]
    public void TabControl_FirstTab_IsGrbl()
    {
        var window = CreateWindow();
        var tabControl = FindVisualDescendant<TabControl>(window)!;
        var firstTab = (TabItem)tabControl.Items[0]!;
        firstTab.Header.Should().Be("Grbl");
    }

    [AvaloniaFact]
    public void GrblTab_Contains_DROControl()
    {
        var window = CreateWindow();
        FindVisualDescendant<DROControl>(window).Should().NotBeNull("Grbl tab must have DROControl");
    }

    [AvaloniaFact]
    public void GrblTab_Contains_SignalsControl()
    {
        var window = CreateWindow();
        FindVisualDescendant<SignalsControl>(window).Should().NotBeNull("Grbl tab must have SignalsControl (left panel)");
    }

    [AvaloniaFact]
    public void GrblTab_Contains_MDIView_WithRealTimeControls()
    {
        var window = CreateWindow();

        var mdi = FindVisualDescendant<MDIView>(window);
        mdi.Should().NotBeNull("Grbl tab must host MDIView");

        var texts = mdi!.GetLogicalDescendants()
            .OfType<Button>()
            .Select(b => b.Content as string)
            .OfType<string>()
            .ToList();

        texts.Should().Contain("Cycle Start", "MDIView must expose cycle start");
        texts.Should().Contain("Feed Hold", "MDIView must expose feed hold");
    }

    [AvaloniaFact]
    public void StatusBar_Has_BufferLevels()
    {
        var window = CreateWindow();

        var texts = TextOf(window);

        texts.Should().Contain("Rx:", "status bar must show the RX buffer level");
        texts.Should().Contain("Plan:", "status bar must show the planner buffer level");
    }

    [AvaloniaFact]
    public void StatusBar_Has_WorkCoordinateSystem()
    {
        var window = CreateWindow();

        TextOf(window).Should().Contain("WCS:",
            "status bar must show the active work coordinate system");
    }
    [AvaloniaFact]
    public void GrblTab_JobButtons_StartPauseStop()
    {
        var window = CreateWindow();

        var buttonTexts = window.GetLogicalDescendants()
            .OfType<Button>()
            .Select(b => b.Content as string)
            .OfType<string>()
            .ToList();

        buttonTexts.Should().Contain(t => t.StartsWith("\u25B6"), "cycle start button");
        buttonTexts.Should().Contain(t => t.StartsWith("\u23F8"), "feed hold button");
        buttonTexts.Should().Contain(t => t.StartsWith("\u23F9"), "stop button");
    }

    /// <summary>
    /// The job panel's cycle-start button must become clickable once a program is loaded. Its
    /// IsEnabled is bound to <see cref="JobViewModel.CanStart"/>, which depends on FilePath — and
    /// FilePath raised no change notification, so the button stayed greyed out for the whole
    /// session and a loaded job could not be started from the job panel. Spotted by running the
    /// Avalonia app against the GrblSimulator (a 126-line program was loaded and the machine was
    /// Idle, yet the button reported IsEnabled = false).
    /// </summary>
    [AvaloniaFact]
    public async Task GrblTab_CycleStartButton_EnablesAfterFileLoad()
    {
        var window = CreateWindow();

        // Distinct(): Avalonia yields a templated control twice from GetLogicalDescendants.
        var start = window.GetLogicalDescendants()
            .OfType<Button>()
            .Distinct()
            .Single(b => (b.Content as string)?.StartsWith("\u25B6") == true);

        start.IsEnabled.Should().BeFalse("nothing is loaded yet");

        string path = Path.Combine(Path.GetTempPath(), $"grblpilot-canstart-ui-{Guid.NewGuid():N}.nc");
        await File.WriteAllLinesAsync(path, ["G21", "G0 X0 Y0", "M2"]);

        try
        {
            await _vm.Job.LoadFileCommand.ExecuteAsync(path);

            start.IsEnabled.Should().BeTrue(
                "a loaded program must make the cycle-start button clickable");
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// While the controller holds the program — an operator's feed hold, the safety door, or a
    /// pending manual tool change — cycle start is the way to carry on. The button was gated on
    /// "can start", so in that state it went dead: the program stood still and the operator could
    /// not continue it from the main control.
    /// </summary>
    [AvaloniaFact]
    public async Task GrblTab_CycleStartButton_StaysUsable_WhileTheControllerHoldsTheJob()
    {
        var window = CreateWindow();

        var start = window.GetLogicalDescendants()
            .OfType<Button>()
            .Distinct()
            .Single(b => (b.Content as string)?.StartsWith("\u25B6") == true);

        string path = Path.Combine(Path.GetTempPath(), $"grblpilot-held-ui-{Guid.NewGuid():N}.nc");
        await File.WriteAllLinesAsync(path, ["G21", "G0 X0 Y0", "M2"]);

        try
        {
            await _vm.Job.LoadFileCommand.ExecuteAsync(path);

            _vm.Job.State = JobState.Paused;
            Dispatcher.UIThread.RunJobs();

            start.IsEnabled.Should().BeTrue(
                "cycle start resumes a held job — it must not go dead");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaFact]
    public void GrblTab_Has_SpindleSection()
    {
        var window = CreateWindow();
        TextOf(window).Should().Contain("\uC8FC\uCD95 (Spindle)", "Grbl tab must expose the spindle section");
    }

    [AvaloniaFact]
    public void GrblTab_Has_FeedOverrideSection()
    {
        var window = CreateWindow();
        TextOf(window).Should().Contain("\uC774\uC1A1 \uC18D\uB3C4 (Feed)", "Grbl tab must expose the feed override section");
    }

    [AvaloniaFact]
    public void GrblTab_Has_CoolantSection()
    {
        var window = CreateWindow();
        TextOf(window).Should().Contain("\uC808\uC0AD\uC720 (Coolant)", "Grbl tab must expose the coolant section");
    }

    // -- Quick panel tests ------------------------------

    /// <summary>
    /// Jogging is the shortest path from "a click" to "the machine moved", so the panel is
    /// pinned at the bottom of the right column: it must be reachable without selecting a
    /// quick panel first.
    /// </summary>
    [AvaloniaFact]
    public void JogPanel_IsVisible_Without_Selecting_AQuickPanel()
    {
        var window = CreateWindow();

        var jog = FindLogicalDescendant<JogView>(window);
        jog.Should().NotBeNull("the right column must host JogView");
        jog!.IsVisible.Should().BeTrue(
            "the jog panel must be visible without switching a quick panel");

        _vm.QuickPanel.Should().Be("Main", "the switchable area still opens on Main");
    }

    /// <summary>The jog panel is pinned, so it must not stay in the quick-panel toggle strip.</summary>
    [AvaloniaFact]
    public void QuickToggleStrip_Keeps_Only_TheSwitchablePanels()
    {
        var window = CreateWindow();

        var toggles = window.GetLogicalDescendants()
            .OfType<ToggleButton>()
            .Select(t => t.Content as string)
            .OfType<string>()
            .ToList();

        toggles.Should().NotContain("J", "jog lives in the pinned panel, not behind a toggle");
        toggles.Should().Contain(["M", "G", "O", "MP"], "the other quick panels keep their toggles");
    }

    [AvaloniaFact]
    public void QuickPanel_Switching_Toggles_Back_To_Main()
    {
        CreateWindow();

        _vm.SwitchQuickPanelCommand.Execute("Macro");
        _vm.IsQuickPanelMacro.Should().BeTrue();

        _vm.SwitchQuickPanelCommand.Execute("Macro");
        _vm.IsQuickPanelMain.Should().BeTrue("re-selecting the active panel returns to Main");
    }

    /// <summary>
    /// "Jog" is no longer a switchable panel. A stale caller passing it must not leave the
    /// column showing no panel at all.
    /// </summary>
    [AvaloniaFact]
    public void SwitchQuickPanel_Unknown_Panel_FallsBack_To_Main()
    {
        CreateWindow();

        _vm.SwitchQuickPanelCommand.Execute("Jog");

        _vm.IsQuickPanelMain.Should().BeTrue("an unknown panel name must fall back to Main");
    }

    // -- Status bar -------------------------------------

    /// <summary>
    /// The status bar has to span the bottom of the window. A DockPanel fills with its last
    /// child, so a docked child declared after the tab control never got its edge: the tab stuck
    /// to the left and the status bar was pushed off the right side as a narrow column — which is
    /// also why the machine state looked like it sat in a column of its own.
    /// </summary>
    [AvaloniaFact]
    public void StatusBar_IsLaidOut_AcrossTheBottom()
    {
        var window = CreateWindow();

        var statusBar = FindLogicalDescendant<StatusBarView>(window)!;

        statusBar.Bounds.Width.Should().BeGreaterThan(window.Bounds.Width * 0.9,
            "the status bar spans the window");
        statusBar.Bounds.Height.Should().BeInRange(16, 60, "it is a bar, not a column");
        (statusBar.Bounds.Y + statusBar.Bounds.Height).Should().BeApproximately(window.Bounds.Height, 1.0,
            "and it sits along the bottom edge");
    }

    [AvaloniaFact]
    public void StatusBar_Has_GrblStateText()
    {
        var window = CreateWindow();
        // Status bar uses inline {Binding Status.GrblState}, not a StatusView control
        TextOf(window).Should().Contain(
            t => t.Contains("Unknown") || t.Contains("Idle"),
            "Status bar must display Grbl state");
    }

    /// <summary>
    /// The machine state is shown in the status bar, by a lamp that follows it — the left column
    /// used to carry its own box for the same state, which was a second home for one value.
    /// </summary>
    [AvaloniaFact]
    public void StatusBar_StateLamp_FollowsTheMachineState()
    {
        var window = CreateWindow();

        var lamp = window.GetLogicalDescendants()
            .OfType<Border>()
            .Single(b => b.Name == "StateLamp");

        Color before = ((ISolidColorBrush)lamp.Background!).Color;

        _vm.Status.OnStatusReportReceived(new GrblStateReport { State = GrblStates.Run });
        Dispatcher.UIThread.RunJobs();
        ((ISolidColorBrush)lamp.Background!).Color.Should().Be(Color.Parse("#2196F3"));

        _vm.Status.OnStatusReportReceived(new GrblStateReport { State = GrblStates.Alarm });
        Dispatcher.UIThread.RunJobs();
        ((ISolidColorBrush)lamp.Background!).Color.Should().Be(Color.Parse("#F44336"),
            "an alarm must be visible on the lamp, not only in the console");

        _vm.Status.OnStatusReportReceived(new GrblStateReport { State = GrblStates.Idle });
        Dispatcher.UIThread.RunJobs();
        ((ISolidColorBrush)lamp.Background!).Color.Should().Be(Color.Parse("#4CAF50"))
            .And.NotBe(before);
    }

    /// <summary>
    /// The status bar used to show a fixed "Jog step: 0.010" that no code ever updated, so it
    /// disagreed with the panel as soon as the step was changed.
    /// </summary>
    [AvaloniaFact]
    public void StatusBar_Shows_TheJogStepFromThePanel()
    {
        var window = CreateWindow();

        _vm.Jog.JogStepIndex = 4; // 1.0mm
        TextOf(window).Should().Contain("1 mm", "the status bar must follow the jog step selector");

        _vm.Jog.JogStepIndex = JogViewModel.ContinuousIndex;
        _vm.Jog.IsContinuous.Should().BeTrue();
        TextOf(window).Should().Contain("연속", "continuous mode must be named, not shown as a distance");
    }

    // -- Jog panel wiring -------------------------------

    /// <summary>
    /// Every axis button must separate press from release: a plain Button only fires Click on
    /// release, which is what made "hold to jog" impossible.
    /// </summary>
    [AvaloniaFact]
    public void JogPanel_AxisButtons_DrivePressAndReleaseCommands()
    {
        var window = CreateWindow();

        var buttons = FindLogicalDescendant<JogView>(window)!
            .GetLogicalDescendants()
            .OfType<JogButton>()
            .ToList();

        buttons.Should().HaveCount(8, "X, Y, Z and A need a minus and a plus button");
        buttons.Should().OnlyContain(b => b.PressCommand != null && b.ReleaseCommand != null,
            "both edges of the press must be wired to the ViewModel");
        buttons.Should().Contain(b => ReferenceEquals(b.PressCommand, _vm.Jog.JogXPlusCommand));
        buttons.Should().Contain(b => ReferenceEquals(b.PressCommand, _vm.Jog.JogAMinusCommand));
        buttons.Should().OnlyContain(b => ReferenceEquals(b.ReleaseCommand, _vm.Jog.JogStopCommand));
    }

    /// <summary>
    /// The MDI box belongs at the bottom of the right column, with the jog panel above it: both
    /// are docked in declaration order, so the first Bottom child ends up lowest.
    /// </summary>
    [AvaloniaFact]
    public void MdiPanel_SitsBelowTheJogPanel()
    {
        var window = CreateWindow();

        var jog = FindLogicalDescendant<JogView>(window)!;
        var mdi = FindLogicalDescendant<MDIView>(window)!;

        mdi.Bounds.Y.Should().BeGreaterThan(jog.Bounds.Y,
            "the MDI box is the bottom-most panel of the right column");
        jog.Bounds.Height.Should().BeGreaterThan(0, "and the jog panel is still there, above it");
    }

    /// <summary>
    /// The jog panel owns the keyboard: it is focusable, the input behaviour is attached to the
    /// panel itself (not to the window), and its border shows the focus state — which is what
    /// tells the operator that the arrow keys will jog.
    /// </summary>
    [AvaloniaFact]
    public void JogPanel_TakesKeyboardFocus_AndShowsItOnTheBorder()
    {
        var window = CreateWindow();
        var jog = FindLogicalDescendant<JogView>(window)!;
        var frame = jog.GetLogicalDescendants().OfType<Border>().Single(b => b.Name == "JogFrame");

        jog.Focusable.Should().BeTrue("clicking the panel has to be able to focus it");
        JogPanelInput.GetTarget(jog).Should().BeSameAs(_vm.Jog,
            "the keyboard jog is attached to the panel, not to the window");

        Color unfocused = ((ISolidColorBrush)frame.BorderBrush!).Color;

        jog.Focus();
        Dispatcher.UIThread.RunJobs();

        jog.IsFocused.Should().BeTrue();
        ((ISolidColorBrush)frame.BorderBrush!).Color.Should().NotBe(unfocused,
            "the border must show that the panel has the keyboard");

        window.FocusManager?.ClearFocus();
        Dispatcher.UIThread.RunJobs();

        ((ISolidColorBrush)frame.BorderBrush!).Color.Should().Be(unfocused,
            "the border must go back once the panel loses the keyboard");
    }

    /// <summary>
    /// The typed step: the entry after the presets owns a value box of its own, and the jog
    /// buttons go with it — an empty box must not look ready to move the machine.
    /// </summary>
    [AvaloniaFact]
    public void JogPanel_CustomStep_TakesItsValueFromItsOwnBox()
    {
        var window = CreateWindow();
        var jog = FindLogicalDescendant<JogView>(window)!;
        var combo = jog.GetLogicalDescendants().OfType<ComboBox>().Single();
        var valueBox = jog.GetLogicalDescendants().OfType<TextBox>().Single(b => b.Name == "CustomStepBox");

        combo.ItemCount.Should().Be(7, "continuous, the five presets, and the typed step");

        valueBox.IsVisible.Should().BeFalse("a preset carries its own value");

        combo.SelectedIndex = JogViewModel.CustomStepIndex;
        Dispatcher.UIThread.RunJobs();

        _vm.Jog.IsCustomStep.Should().BeTrue("the last entry is the typed step");
        valueBox.IsVisible.Should().BeTrue();

        combo.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();

        valueBox.IsVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public void JogPanel_AxisButtons_AreDisabled_WhileTheTypedStepCannotMove()
    {
        var window = CreateWindow();

        var buttons = FindLogicalDescendant<JogView>(window)!
            .GetLogicalDescendants()
            .OfType<JogButton>()
            .Distinct()
            .ToList();

        _vm.Jog.JogStepIndex = JogViewModel.CustomStepIndex;
        _vm.Jog.CustomStepText = "";
        Dispatcher.UIThread.RunJobs();

        buttons.Should().OnlyContain(b => !b.IsEnabled,
            "a step the machine cannot use must not look ready to move it");

        _vm.Jog.CustomStepText = "0.25";
        Dispatcher.UIThread.RunJobs();

        buttons.Should().OnlyContain(b => b.IsEnabled, "a usable step re-enables the buttons");
    }

    /// <summary>
    /// The axis buttons have to be real button-sized targets. A Button subclass without
    /// <c>StyleKeyOverride</c> is themed as an unknown type and collapses to a bare text-sized
    /// box — 12 px high and unstyled — which is what the jog panel first rendered as.
    /// </summary>
    [AvaloniaFact]
    public void JogPanel_AxisButtons_AreButtonSized()
    {
        var window = CreateWindow();

        var buttons = FindLogicalDescendant<JogView>(window)!
            .GetLogicalDescendants()
            .OfType<JogButton>()
            .Distinct()
            .ToList();

        buttons.Should().HaveCount(8);
        buttons.Should().OnlyContain(b => b.Bounds.Height >= 24,
            "a jog button must be a usable click target, not a text-sized box");
        buttons.Select(b => b.Bounds.Height).Distinct().Should().HaveCount(1,
            "every jog button must come out the same size");
    }

    /// <summary>
    /// The pinned panel keeps its natural height: a short window scrolls it rather than
    /// squashing the buttons into unusable slivers.
    /// </summary>
    [AvaloniaFact]
    public void JogPanel_KeepsItsHeight_WhenTheWindowIsShort()
    {
        var window = CreateWindow();
        window.Height = window.MinHeight;
        Dispatcher.UIThread.RunJobs();

        var jog = FindLogicalDescendant<JogView>(window)!;

        jog.Bounds.Height.Should().BeGreaterOrEqualTo(jog.DesiredSize.Height,
            "the panel must be laid out at its natural height, never squeezed");
    }

    // -- Standalone views -------------------------------

    [AvaloniaFact]
    public void ConnectionView_HasStreamTypeComboBox_WithThreeOptions()
    {
        var view = new ConnectionView { DataContext = _host.Services.GetRequiredService<ConnectionViewModel>() };
        var host = new Window { Content = view, Width = 400, Height = 300 };
        host.Show();

        var itemCounts = host.GetLogicalDescendants().OfType<ComboBox>().Select(c => c.ItemCount).ToList();

        itemCounts.Should().Contain(3, "Serial, Telnet, TCP stream types");
    }

    [AvaloniaFact]
    public void JogView_HasAxisButtons()
    {
        var view = new JogView { DataContext = _host.Services.GetRequiredService<JogViewModel>() };
        var host = new Window { Content = view, Width = 400, Height = 400 };
        host.Show();

        var buttons = host.GetLogicalDescendants().OfType<Button>().ToList();

        // X+/X-, Y+/Y-, Z+/Z-, A+/A- and a Cancel button
        buttons.Count.Should().BeGreaterOrEqualTo(9, "8 axis buttons + Cancel");
    }

    [AvaloniaFact]
    public void SubTabs_ProgramAndConsole_ResolveAgainstMainViewModel()
    {
        var window = CreateWindow();

        // The Grbl tab hosts an inner 2-item TabControl: program (the split pane) / console.
        var inner = window.GetLogicalDescendants()
            .OfType<TabControl>()
            .FirstOrDefault(t => t.ItemCount == 2);
        inner.Should().NotBeNull("Grbl tab must host the GCode sub-tab control");

        inner!.SelectedIndex = 0; // program
        var gcodeList = FindLogicalDescendant<GCodeListView>(window);
        gcodeList.Should().NotBeNull("program sub-tab must host GCodeListView");
        gcodeList!.DataContext.Should().BeOfType<GCodeListViewModel>(
            "GCodeListView must bind to MainViewModel.GCodeList, not to JobViewModel");

        inner.SelectedIndex = MainViewModel.ConsoleAreaTabIndex;
        var console = FindLogicalDescendant<ConsoleView>(window);
        console.Should().NotBeNull("console sub-tab must host ConsoleView");
        console!.DataContext.Should().BeOfType<ConsoleViewModel>(
            "ConsoleView must bind to MainViewModel.Console");
    }

    /// <summary>
    /// The program listing and the 3D view are one split pane: both are on screen together, with a
    /// divider the operator can drag — watching the toolpath while scrolling the program is the
    /// point of putting them side by side.
    /// </summary>
    [AvaloniaFact]
    public void ProgramTab_SplitsTheListingAndThe3DView()
    {
        var window = CreateWindow();
        var listing = FindLogicalDescendant<GCodeListView>(window)!;

        var viewer = window.GetLogicalDescendants()
            .OfType<ToolpathView>()
            .Distinct()
            .SingleOrDefault(v => v.Name == "Viewer3DPane");
        viewer.Should().NotBeNull("the 3D view must be on screen next to the program");
        viewer!.IsVisible.Should().BeTrue();

        var canvas = viewer.GetLogicalDescendants()
            .OfType<ToolpathCanvas>()
            .FirstOrDefault();
        canvas.Should().NotBeNull("and the toolpath canvas must be what fills it");

        var splitter = window.GetLogicalDescendants()
            .OfType<GridSplitter>()
            .Distinct()
            .SingleOrDefault(s => s.Name == "ProgramSplitter");
        splitter.Should().NotBeNull("and a divider must separate them");
        splitter!.ResizeDirection.Should().Be(GridResizeDirection.Columns,
            "the panes are side by side, so the divider moves horizontally");

        listing.Bounds.Width.Should().BeGreaterThan(0, "both panes get a share of the width");
        viewer.Bounds.Width.Should().BeGreaterThan(0);
        listing.Bounds.X.Should().BeLessThan(splitter.Bounds.X,
            "the listing sits left of the divider");
        viewer.Bounds.X.Should().BeGreaterThan(splitter.Bounds.X,
            "and the 3D view sits right of it");
    }
    [AvaloniaFact]
    public void HelpAndConnectionMenus_AreWiredToDialogCommands()
    {
        var window = CreateWindow();

        var menuItems = window.GetLogicalDescendants().OfType<MenuItem>().ToList();

        menuItems.Should().Contain(
            m => (m.Header as string) == "\uC815\uBCF4(_A)" && m.Command != null,
            "About menu must open the About dialog");
        menuItems.Should().Contain(
            m => (m.Header as string) == "\uC5D0\uB7EC/\uC54C\uB78C \uCF54\uB4DC(_E)" && m.Command != null,
            "Error/alarm menu must open the reference dialog");
        menuItems.Should().Contain(
            m => (m.Header as string) == "\uC5B8\uC5B4 \uC124\uC815...(_S)" && m.Command != null,
            "Language menu must open the language dialog");
        menuItems.Should().Contain(
            m => (m.Header as string) == "\uC5F0\uACB0 \uC124\uC815...(_S)" && m.Command != null,
            "Connection settings menu must open the connection dialog");
        menuItems.Should().Contain(
            m => (m.Header as string) == "\uCF58\uC194 \uC5F4\uAE30(_O)" && m.Command != null,
            "Open console menu must select the console sub-tab");
        menuItems.Should().Contain(
            m => (m.Header as string) == "\uC704\uD0A4(_W)" && m.Command != null,
            "Wiki menu must open the project wiki");
        menuItems.Should().Contain(
            m => (m.Header as string) == "\uC885\uB8CC(_E)" && m.Command != null,
            "Exit menu must request application shutdown");
    }

    [AvaloniaFact]
    public void OpenConsoleCommand_SelectsConsoleSubTab()
    {
        var window = CreateWindow();
        var inner = window.GetLogicalDescendants().OfType<TabControl>().First(t => t.ItemCount == 2);

        _vm.OpenConsoleCommand.Execute(null);

        _vm.GcodeAreaTabIndex.Should().Be(MainViewModel.ConsoleAreaTabIndex);
        inner.SelectedIndex.Should().Be(MainViewModel.ConsoleAreaTabIndex,
            "the console sub-tab must be selected");

        _vm.OpenProgramCommand.Execute(null);
        _vm.GcodeAreaTabIndex.Should().Be(0);
    }

    [AvaloniaFact]
    public void MainViewModel_Exposes_ToolWindows()
    {
        CreateWindow();

        _vm.ToolWindows.Should().NotBeNull("MainViewModel must expose the auxiliary-window commands");
    }

    // -- Toolbar ----------------------------------------

    /// <summary>
    /// The gear button used to have no Command at all, so clicking it did nothing and the
    /// application settings tab was unreachable from the toolbar
    /// (docs/avalonia-app-review.md, finding B-2).
    /// </summary>
    [AvaloniaFact]
    public void ToolbarSettingsButton_Selects_TheAppSettingsTab()
    {
        var window = CreateWindow();
        var mainTabs = window.GetLogicalDescendants()
            .OfType<TabControl>()
            .First(t => t.ItemCount == 7);

        var gear = window.GetLogicalDescendants()
            .OfType<Button>()
            .Single(b => (b.Content as string) == "\u2699");

        gear.Command.Should().NotBeNull("the settings button must be wired to a command");
        mainTabs.SelectedIndex.Should().Be(0);

        _vm.OpenAppSettingsCommand.Execute(null);

        _vm.MainTabIndex.Should().Be(MainViewModel.AppSettingsTabIndex);
        mainTabs.SelectedIndex.Should().Be(MainViewModel.AppSettingsTabIndex,
            "the settings tab must become the selected main tab");
    }

    // -- Interaction tests ------------------------------

    [AvaloniaFact]
    public void TabSwitch_GrblToSettings_ShowsSettingsView()
    {
        var window = CreateWindow();
        var tabControl = FindVisualDescendant<TabControl>(window)!;

        tabControl.SelectedIndex = 5; // Settings: Grbl (0 Grbl … 5 Grbl settings, 6 App settings)

        FindVisualDescendant<SettingsView>(window).Should().NotBeNull("Settings tab must have SettingsView");
    }

    [AvaloniaFact]
    public void TabSwitch_GrblToOffsets_ShowsOffsetView()
    {
        var window = CreateWindow();
        var tabControl = FindVisualDescendant<TabControl>(window)!;

        tabControl.SelectedIndex = 3; // Offsets

        FindVisualDescendant<OffsetView>(window).Should().NotBeNull("Offsets tab must have OffsetView");
    }

    // -- Helpers ----------------------------------------

    private MainWindow CreateWindow()
    {
        var mainWindow = _host.Services.GetRequiredService<MainWindow>();
        mainWindow.DataContext = _vm;
        mainWindow.Show();
        return mainWindow;
    }

    /// <summary>All TextBlock texts declared in the window logical tree.</summary>
    private static List<string> TextOf(Window window) =>
        window.GetLogicalDescendants()
            .OfType<TextBlock>()
            .Select(t => t.Text)
            .OfType<string>()
            .ToList();

    private static T? FindVisualDescendant<T>(Control root) where T : Control
    {
        if (root is T match)
            return match;

        foreach (var child in root.GetVisualDescendants())
        {
            if (child is T t)
                return t;
        }
        return default;
    }

    private static T? FindLogicalDescendant<T>(ILogical root) where T : class
    {
        if (root is T match)
            return match;

        foreach (var child in root.GetLogicalDescendants())
        {
            if (child is T t)
                return t;
        }
        return default;
    }

    public void Dispose()
    {
        _host.StopAsync().GetAwaiter().GetResult();
        _host.Dispose();
    }
}
