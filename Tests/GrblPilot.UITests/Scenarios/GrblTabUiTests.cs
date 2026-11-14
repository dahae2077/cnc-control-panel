/*
 * GrblTabUiTests.cs - part of GrblPilot UI tests
 *
 * Contract: the shell's main tab is assembled — panels, quick tabs, machine control bar and
 * the program / console sub-tabs — and the console really logs the protocol.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GrblPilot.App.Controls;
using GrblPilot.App.Features.Console;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// Holds the assembly: the screens the operator reaches from the Grbl tab, and the console, which is
/// the one place a real conversation with a controller is visible line by line.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class GrblTabUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void TheGrblTab_ShowsTheReadoutsAndTheControlBar() =>
        RunScenario("grbl-tab-surface", (session, artifacts) =>
        {
            foreach (string id in new[]
            {
                "grbl.tab", "dro.view",                  // readouts, bare in the right column
                "dro.text.x", "dro.button.zero.x",       // their contents
                "jog.view", "mdi.view",                  // always-on manual controls
                "jog.combo.step", "jog.button.center",   // the step selector and the work-origin press
                "grbl.button.home", "grbl.button.unlock", "grbl.button.reset",
                "job.button.cycleStart", "job.button.feedHold", "job.button.stop",
                "job.button.rewind", "job.progress",
                "grbl.subtabs", "grbl.subtab.program", "grbl.subtab.console",
            })
            {
                session.Ui.IsVisibleAndSized(id).Should().BeTrue($"'{id}' must be on screen");
            }

            // No link is open in this scenario, so the controller controls read dead: the two new
            // ones (cycle start / feed hold) and the bar's Home / Unlock / Reset. Pressing them with
            // no link would be a button that does nothing — the defect this suite exists for. That
            // they come alive and reach the controller *with* a link is pinned in JobUiTests.
            session.Ui.Require<Button>("job.button.cycleStart").IsEnabled.Should().BeFalse(
                "cycle start needs a link: with none there is nothing to start or resume");
            session.Ui.Require<Button>("job.button.feedHold").IsEnabled.Should().BeFalse(
                "a feed hold could not reach the controller");
            session.Ui.Require<Button>("grbl.button.home").IsEnabled.Should().BeFalse(
                "Home needs a link");
            session.Ui.Require<Button>("grbl.button.unlock").IsEnabled.Should().BeFalse(
                "Unlock needs a link");
            session.Ui.Require<Button>("grbl.button.reset").IsEnabled.Should().BeFalse(
                "Reset needs a link");
            session.Ui.Require<Button>("jog.button.center").IsEnabled.Should().BeFalse(
                "the center press moves the machine, so it needs a link");

            // The MDI panel carried a second Cycle Start / Feed Hold pair. They sent the same realtime
            // bytes as this bar, with no job state behind them, so they were duplicates — gone.
            session.Ui.Find("mdi.button.cycleStart").Should().BeNull(
                "the MDI duplicate of cycle start is gone; the job bar owns it");
            session.Ui.Find("mdi.button.feedHold").Should().BeNull(
                "the MDI duplicate of feed hold is gone; the job bar owns it");

            session.Ui.IsVisibleAndSized("job.text.toolChangePrompt").Should().BeFalse(
                "the tool-change prompt is hidden until the controller asks for one");

            session.Ui.Capture(artifacts.ScreenPath);
        });

    /// <summary>
    /// The spindle speed slider: the number beside it follows the drag, and the controller only hears
    /// about the speed when the operator lets go. A drag itself needs mouse input, which this harness
    /// must not inject, so the movement is made by moving the slider's value and the drop goes through
    /// the control's own <c>Commit()</c> — the same shape as <c>JogButton.Press/Release</c>.
    /// </summary>
    [Fact]
    public void TheSpindleSlider_TalksToTheControllerOnlyWhenItIsLetGo() =>
        RunScenario("spindle-slider-commit", (session, _) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            // The range is the controller's own ($30), so the dial is live once it has been read.
            session.Ui.WaitFor(() => session.Status.HasSpindleRange, TimeSpan.FromSeconds(10))
                .Should().BeTrue($"the spindle range must arrive on connect\n{session.DumpState()}");

            var slider = session.Ui.Require<CommitSlider>("spindle.slider.rpm");
            slider.IsEnabled.Should().BeTrue("the range is known, so the dial is live");

            // Dragging: the value passes through speeds the operator never meant to stop at.
            slider.Value = 3000d;
            slider.Value = 6000d;
            session.Ui.Pump();

            session.Ui.Text("spindle.text.rpm").Should().Be("6000",
                "the number beside the slider follows the drag");
            session.Log.Lines.Should().NotContain(line => line.Contains("S3000"),
                "a speed the operator passed through must not reach the controller");
            session.Log.Lines.Should().NotContain(line => line.Contains("S6000"),
                "nor the one they have not let go of yet");

            // Letting go.
            slider.Commit();

            session.Ui.WaitFor(() => session.Log.Lines.Any(line => line.Contains("S6000")),
                    TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the drop must tell the controller\n{session.DumpState()}");
        });

    /// <summary>
    /// The shell ships to an FHD touch panel, so the controls an operator drives without a keyboard —
    /// the main tab strip down the left edge, the jog buttons and the DRO zero buttons — have to be
    /// finger-sized. 44px is the smallest comfortable target; the 32px buttons these replaced were
    /// pointer-sized, and a miss next to a value box is what the touch layout exists to prevent.
    /// </summary>
    [Fact]
    public void TheTouchTargets_AreFingerSized() =>
        RunScenario("grbl-touch-targets", (session, _) =>
        {
            string[] ids =
            [
                "shell.tab.grbl", "shell.tab.lathe", "shell.tab.milling", "shell.tab.offsets",
                "shell.tab.tools",
                "jog.button.x.minus", "jog.button.x.plus",
                "jog.button.y.minus", "jog.button.y.plus",
                "jog.button.z.minus", "jog.button.z.plus",
                "jog.button.a.minus", "jog.button.a.plus", "jog.button.cancel",
                "jog.button.b.minus", "jog.button.b.plus",
                "jog.button.c.minus", "jog.button.c.plus",
                "dro.button.zero.x", "dro.button.zero.y", "dro.button.zero.z",
                "dro.button.zero.a", "dro.button.zero.b", "dro.button.zero.c",
                "coolant.toggle.flood", "coolant.toggle.mist",
            ];

            // The rotary rows only exist on a machine that reports those axes — an axis the
            // controller does not have reserves no room. Tell the panel it has them, so the audit
            // covers the buttons that appear when it does.
            session.Main.Status.ReportedAxes = "XYZABC";
            session.Ui.Pump();

            foreach (string id in ids)
            {
                Control control = session.Ui.Require<Control>(id);

                control.ActualWidth.Should().BeGreaterThanOrEqualTo(44d,
                    $"'{id}' is a finger target on the touch panel ({control.ActualWidth:F0}x{control.ActualHeight:F0})");
                control.ActualHeight.Should().BeGreaterThanOrEqualTo(44d,
                    $"'{id}' is a finger target on the touch panel ({control.ActualWidth:F0}x{control.ActualHeight:F0})");
            }
        });

    /// <summary>
    /// The jog buttons wear the shell's themed button look.
    /// </summary>
    /// <remarks>
    /// They are <see cref="JogButton"/>s — a <c>Button</c> subclass — and WPF looks an implicit style
    /// up by the control's <b>own</b> type, so a subclass does not pick up the theme's implicit
    /// <c>Button</c> style on its own. Without the style the pad fell back to the classic light chrome
    /// (measured: #DDDDDD fill with black text, beside the themed #393939/white buttons in the same
    /// column). The label's colour is the cheap witness — the fill lives in the template.
    /// </remarks>
    [Fact]
    public void TheJogButtons_WearTheThemedButtonLook() =>
        RunScenario("grbl-jog-themed", (session, _) =>
        {
            var jog = session.Ui.Require<JogButton>("jog.button.y.plus");

            var foreground = jog.Foreground as SolidColorBrush;
            foreground.Should().NotBeNull("a themed button states its foreground");
            Contrast.Luminance(foreground!.Color).Should().BeGreaterThan(0.5,
                "the jog label is light on the dark panel, not the light chrome's black text " +
                $"(measured {foreground.Color})");
        });

    /// <summary>
    /// The jog pad's shape: X and Y are squares, and Z keeps their width stretched down the cross's
    /// height. It is the pad the probing widget uses — the two are read the same way, so they are laid
    /// out the same way.
    /// </summary>
    [Fact]
    public void TheJogPad_IsSquareXyAndAStretchedZ() =>
        RunScenario("grbl-jog-shape", (session, _) =>
        {
            foreach (string id in new[] { "jog.button.x.minus", "jog.button.x.plus",
                                          "jog.button.y.minus", "jog.button.y.plus" })
            {
                var square = session.Ui.Require<JogButton>(id);
                square.ActualWidth.Should().BeApproximately(square.ActualHeight, 0.5,
                    $"'{id}' must be square ({square.ActualWidth:F0}x{square.ActualHeight:F0})");
            }

            foreach (string id in new[] { "jog.button.z.minus", "jog.button.z.plus" })
            {
                var vertical = session.Ui.Require<JogButton>(id);
                vertical.ActualHeight.Should().BeGreaterThan(vertical.ActualWidth,
                    $"'{id}' must be stretched vertically " +
                    $"({vertical.ActualWidth:F0}x{vertical.ActualHeight:F0})");
            }
        });
    [Fact]
    public void TheRotaryAxisButtons_AreWiredEvenWhileTheyAreNotShown() =>
        RunScenario("grbl-rotary-wired", (session, _) =>
        {
            foreach (string id in new[]
            {
                "jog.button.a.minus", "jog.button.a.plus",
                "jog.button.b.minus", "jog.button.b.plus",
                "jog.button.c.minus", "jog.button.c.plus",
            })
            {
                App.Controls.JogButton button = session.Ui.Require<App.Controls.JogButton>(id);

                button.PressCommand.Should().NotBeNull($"'{id}' must start a jog");
                button.ReleaseCommand.Should().NotBeNull($"'{id}' must stop the jog it started");

                // Nobody has named the axes yet, so nothing is reserved for them either.
                button.IsVisible.Should().BeFalse($"'{id}' waits until the controller names its axes");
            }

            // The rows take room only once the machine says it has the axes — that is the whole point
            // of collapsing rather than hiding them.
            var panel = session.Ui.Require<Control>("jog.view");
            double withoutRotary = panel.ActualHeight;

            session.Main.Status.ReportedAxes = "XYZABC";
            session.Ui.Pump();

            panel.ActualHeight.Should().BeGreaterThan(withoutRotary,
                "the rotary rows take their room only when the axes exist");
            session.Ui.Require<App.Controls.JogButton>("jog.button.a.minus").IsVisible
                .Should().BeTrue("the machine has the axis now");
        });

    /// <summary>
    /// The whole path, controller to layout: the simulator answers the handshake with three axes
    /// ("[AXS:3:XYZ]"), so the rotary pairs must go — and go completely, because a machine without
    /// an axis should not reserve a gap for it either.
    /// </summary>
    [Fact]
    public void AThreeAxisController_DropsTheRotaryPairs() =>
        RunScenario("grbl-rotary-hidden", (session, _) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            var status = session.Main.Status;
            session.Ui.WaitFor(() => status.ReportedAxes.Length > 0, TimeSpan.FromSeconds(10))
                .Should().BeTrue($"the handshake must name the axes\n{session.DumpState()}");

            status.ReportedAxes.Should().Be("XYZ", "the simulator answers [AXS:3:XYZ]");
            status.HasAxisA.Should().BeFalse();

            foreach (string id in new[]
            {
                "jog.button.a.minus", "jog.button.a.plus",
                "jog.button.b.minus", "jog.button.c.plus",
            })
            {
                session.Ui.Require<App.Controls.JogButton>(id).IsVisible
                    .Should().BeFalse($"'{id}' belongs to an axis this machine does not have");
            }

            // Collapsed, not merely hidden: the row gives up its room too, so a machine without the
            // axis carries no gap where it would have been. The button's own ActualWidth keeps
            // whatever the last arrange gave it, so the row is the thing that has to be measured.
            var row = (System.Windows.FrameworkElement)System.Windows.Media.VisualTreeHelper
                .GetParent(session.Ui.Require<App.Controls.JogButton>("jog.button.a.minus"));

            row.ActualHeight.Should().Be(0d, "a collapsed pair takes no room at all");
        });

    /// <summary>
    /// DRO 의 0 은 工件원점을 쓰고 기계는 그대로 둔다. 셋 중 하나라도 어긋나면 화면에 엉뚱한 값이
    /// 뜬다 — 실제로 그랬다: 상태보고의 WCO 부호가 뒤집혀 있어서 0 을 누르면 DRO 에 MPos 의 두 배가
    /// 떴다.
    /// </summary>
    [Fact]
    public void TheDroZero_SetsTheWorkOriginAndLeavesTheMachineWhereItIs() =>
        RunScenario("dro-zero", (session, _) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            var status = session.Main.Status;

            // Move the machine off zero first, so a zero that misses would show up.
            session.Main.Jog.JogStepIndex = 5;   // 10 mm
            session.Main.Jog.JogXPlusCommand.Execute(null);

            session.Ui.WaitFor(() => status.MposX >= 9.9, TimeSpan.FromSeconds(20))
                .Should().BeTrue($"the machine must move\n{session.DumpState()}");

            double machineX = status.MposX;
            status.PosX.Should().BeApproximately(machineX, 0.05,
                "with no work origin set, the work position is the machine position");

            session.Ui.Invoke("dro.button.zero.x");

            session.Ui.WaitFor(() => Math.Abs(status.PosX) < 0.05, TimeSpan.FromSeconds(10))
                .Should().BeTrue($"the DRO must read zero\n{session.DumpState()}");

            status.PosX.Should().BeApproximately(0d, 0.05,
                "twice the machine position is what the wrong WCO sign looked like");
            status.MposX.Should().BeApproximately(machineX, 0.05,
                "zeroing the work origin must not move the machine");
        });

    /// <summary>
    /// The DRO's numbers are carried between two reports by the app, so what the operator reads has to
    /// agree with the controller: the drawn value may never be a position the machine has not reported
    /// yet (the numbers travel <b>to</b> a report, never past it), and once the machine stops they must
    /// be exactly the reported position — a readout that settles near it is not a DRO.
    /// </summary>
    [Fact]
    public void TheDrawnDro_FollowsTheReportsAndSettlesOnThem() =>
        RunScenario("dro-drawn-follows-the-machine", (session, _) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            var status = session.Main.Status;

            session.Main.Jog.JogStepIndex = 5;   // 10 mm
            session.Main.Jog.JogXPlusCommand.Execute(null);

            bool ranAhead = false;
            double drawn = 0d;

            // Sampled through the pump, so the text is read off the live window rather than a snapshot:
            // the value only moves while the dispatcher runs the frames.
            session.Ui.WaitFor(
                () =>
                {
                    if (double.TryParse(session.Ui.Text("dro.text.x"),
                            System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out double reading))
                        drawn = reading;

                    // Lagging a report is the design; leading one is a lie — the operator reads this
                    // panel to know where the tool is.
                    if (drawn > status.PosX + 0.001d)
                        ranAhead = true;

                    return status.MposX > 9.9d && Math.Abs(drawn - status.PosX) < 0.0005d;
                },
                TimeSpan.FromSeconds(20))
                .Should().BeTrue($"the drawn DRO must settle on the reported position\n{session.DumpState()}");

            ranAhead.Should().BeFalse("the DRO must not show a position the machine has not reached");
            drawn.Should().BeApproximately(status.PosX, 0.0005d,
                "the drawn text is the reported work position, to the three decimals it draws");
        });

    /// <summary>
    /// The step row: the selector takes the whole row while a preset step is chosen, F and its box
    /// stay pinned to the right edge, and picking the typed entry hands the middle to the box beside
    /// the selector. That box used to be a fixed 60px next to the words "Feed rate:", which on this
    /// panel left it too narrow to type into.
    /// </summary>
    [Fact]
    public void TheStepRow_ShrinksTheSelectorOnlyForATypedStep() =>
        RunScenario("grbl-jog-step-row", (session, artifacts) =>
        {
            var jog = session.Main.Jog;
            var selector = session.Ui.Require<ComboBox>("jog.combo.step");
            var typed = session.Ui.Require<TextBox>("jog.box.customStep");
            var feed = session.Ui.Require<TextBox>("jog.box.feed");
            Control panel = session.Ui.Require<Control>("jog.view");

            // A preset step: the selector has the row to itself.
            jog.JogStepIndex = 1;
            session.Ui.Pump();

            selector.ActualWidth.Should().BeGreaterThan(150d,
                $"a preset step leaves the selector the whole row (it is {selector.ActualWidth:F0} wide)");

            // The typed entry: the selector gives the middle back to the box.
            jog.JogStepIndex = UI.Features.Jog.JogViewModel.CustomStepIndex;
            session.Ui.Pump();

            typed.IsVisible.Should().BeTrue("the typed entry is the step the selector is on");
            typed.ActualWidth.Should().BeGreaterThan(60d,
                "the box it replaced was a fixed, cramped 60px");
            selector.ActualWidth.Should().BeLessThan(120d,
                $"the selector drops back to its usual width (it is {selector.ActualWidth:F0} wide)");

            double feedRight = feed.TranslatePoint(
                new System.Windows.Point(feed.ActualWidth, 0d), panel).X;
            feedRight.Should().BeGreaterThan(panel.ActualWidth - 40d,
                $"F belongs under the thumb (the feed box ends at {feedRight:F0} of {panel.ActualWidth:F0})");

            session.Ui.Capture(artifacts.ScreenPath);
        });

    /// <summary>
    /// The step selector must open on a usable step and follow the operator's choice. A selector that
    /// shows 10 mm while the ViewModel still holds 0.001 is the "dropdown does nothing" defect: the
    /// machine then moves a thousandth of a millimetre per press.
    /// </summary>
    [Fact]
    public void TheStepSelector_OpensOnAUsableStepAndFollowsTheOperator() =>
        RunScenario("grbl-jog-step-selector-binding", (session, _) =>
        {
            var jog = session.Main.Jog;
            var selector = session.Ui.Require<ComboBox>("jog.combo.step");

            // The shell applies the configured jog default at startup; the selector's first preset
            // (1) is the smallest fixed step and index 0 is continuous.
            int configured = (session.Main.AppConfig!.DefaultJogStepIndex) + 1;

            selector.Items.Count.Should().Be(7, "continuous, five presets, then the typed entry");
            selector.SelectedIndex.Should().Be(configured,
                "the panel opens on the configured step, not on continuous");
            jog.JogStepIndex.Should().Be(configured, "the selector and the ViewModel are one value");
            jog.CurrentStepDistance.Should().BeGreaterThan(0, "the opening step must be usable");

            selector.SelectedIndex = 5;   // 10 mm
            session.Ui.Pump();

            selector.SelectedIndex.Should().Be(5);
            jog.JogStepIndex.Should().Be(5, "picking a preset must reach the ViewModel");
            jog.CurrentStepDistance.Should().Be(10.0);
            jog.IsStepUsable.Should().BeTrue();

            selector.SelectedIndex = 0;   // continuous
            session.Ui.Pump();

            jog.IsContinuous.Should().BeTrue("the first entry is continuous jogging");
        });

    /// <summary>
    /// The application settings carry the jog defaults; changing them must reach the jog panel at
    /// once, not after a restart. The dialog's index is 0-based over the five presets, while the
    /// panel's is 1-based with continuous first — the mapping is part of the contract.
    /// </summary>
    [Fact]
    public void TheAppConfigJogDefaults_ReachTheJogPanel() =>
        RunScenario("grbl-appconfig-jog-defaults", (session, _) =>
        {
            var config = session.Main.AppConfig!;
            var jog = session.Main.Jog;

            config.DefaultJogStepIndex = 4;   // 10.0 mm in the dialog's list
            config.DefaultJogFeedRate = 2500;
            config.IsJogStepMode = true;
            session.Ui.Pump();

            jog.JogStepIndex.Should().Be(5, "dialog index 4 is the panel's 10 mm entry");
            jog.CurrentStepDistance.Should().Be(10.0);
            jog.JogFeedRate.Should().Be(2500);

            config.IsJogStepMode = false;
            session.Ui.Pump();

            jog.IsContinuous.Should().BeTrue("the dialog's continuous mode is the panel's first entry");
        });

    /// <summary>
    /// The two columns on the operator's side. The right one holds what is used *while the machine
    /// moves*, stacked in the order it is reached for: DRO, the machine widgets (coolant, spindle,
    /// overrides), the jog, the MDI. The widget column beside it holds what is set up between moves.
    /// </summary>
    /// <remarks>
    /// The order is pinned by on-screen position, not by the XAML declaration: moving a panel in the
    /// markup must not silently move it on screen.
    /// </remarks>
    [Fact]
    public void TheRightColumn_StacksTheMachineWidgetsBetweenTheDroAndTheJog() =>
        RunScenario("grbl-widget-column", (session, _) =>
        {
            var root = session.Ui.Require<FrameworkElement>("grbl.tab");

            double TopOf(string id) => session.Ui.Require<FrameworkElement>(id)
                .TransformToAncestor(root).Transform(new Point(0, 0)).Y;

            // The right column, top to bottom. Coolant and spindle share the row under the DRO:
            // stacked, the three widgets did not fit between it and the jog.
            string[] stack = ["dro.view", "coolant.view", "override.view", "jog.view"];

            foreach (string id in stack.Append("spindle.view"))
                session.Ui.IsVisibleAndSized(id).Should().BeTrue(
                    $"'{id}' must be on screen without switching to anything");

            for (int i = 1; i < stack.Length; i++)
                TopOf(stack[i - 1]).Should().BeLessThan(TopOf(stack[i]),
                    $"'{stack[i - 1]}' must sit above '{stack[i]}'");

            TopOf("spindle.view").Should().BeApproximately(TopOf("coolant.view"), 1d,
                "coolant and spindle share the row under the DRO");

            // The three widgets fit between the DRO and the jog without a scrollbar — the reason each
            // is one line of chrome. Measured, not assumed: ScrollableHeight is how far the column
            // would have to scroll.
            session.Ui.Pump();
            var column = session.Ui.Require<ScrollViewer>("grbl.column.right");
            column.ScrollableHeight.Should().Be(0,
                $"the right column must fit without a scrollbar " +
                $"(extent {column.ExtentHeight:F0}, viewport {column.ViewportHeight:F0})");

            // The widget column keeps what is set up between moves, and the program listing leads it:
            // the listing used to share the main screen's centre with the toolpath, which left the
            // shape the smaller half of the screen. The macros close the column.
            foreach (string id in new[] { "gcode.list", "macro.view" })
                session.Ui.IsVisibleAndSized(id).Should().BeTrue(
                    $"'{id}' must be in the widget column, visible without switching to it");

            TopOf("gcode.list").Should().BeLessThan(TopOf("macro.view"),
                "the listing leads the widget column and the macros close it");

            // The listing takes the height the widgets below it do not need: an unchosen program must
            // still be a full panel, not a strip of rows with a hole under it.
            var listing = session.Ui.Require<FrameworkElement>("gcode.list");
            (TopOf("gcode.list") + listing.ActualHeight).Should()
                .BeApproximately(TopOf("macro.view"), 8d,
                    "the listing fills the column down to the macros");

            // 기계 좌표 위젯은 DRO 가 축마다 M 값을 보여 주므로 없어졌다.
            session.Ui.Find("machinePos.view").Should().BeNull(
                "the machine position widget was folded into the DRO");

            // 작업 매개변수 위젯은 오프셋 탭과 중복이고(좌표계 값도 보여주지 않는다) 표시가 실제
            // 활성 좌표계·공구와 어긋나 제거했다 — 좌표계·공구는 오프셋 탭과 Job 흐름이 담당한다.
            session.Ui.Find("work.view").Should().BeNull(
                "the work parameters widget was folded into the offsets tab");
        });

    /// <summary>
    /// The program tab is the toolpath, edge to edge. The listing that used to share it moved to the
    /// widget column (2026-11-14): the shape is what the operator watches while the machine moves, and
    /// at half the centre it was the smaller of the two panes.
    /// </summary>
    [Fact]
    public void TheProgramTab_IsTheToolpathAlone() =>
        RunScenario("grbl-program-tab", (session, _) =>
        {
            session.Ui.SelectTab("grbl.subtab.program");

            var tab = session.Ui.Require<TabItem>("grbl.subtab.program");
            var content = (FrameworkElement)tab.Content;
            var pane = session.Ui.Require<FrameworkElement>("viewer.view");

            pane.ActualWidth.Should().BeGreaterThan(content.ActualWidth * 0.95,
                $"the toolpath must take the tab's width (pane {pane.ActualWidth:F0}, " +
                $"tab {content.ActualWidth:F0})");
            pane.ActualHeight.Should().BeGreaterThan(content.ActualHeight * 0.95,
                $"and its height (pane {pane.ActualHeight:F0}, tab {content.ActualHeight:F0})");

            // The listing is not in this tab any more — it is in the column right of the viewer.
            var root = session.Ui.Require<FrameworkElement>("grbl.tab");
            Point viewerOrigin = pane.TransformToAncestor(root).Transform(new Point(0, 0));
            var listing = session.Ui.Require<FrameworkElement>("gcode.list.view");
            Point listingOrigin = listing.TransformToAncestor(root).Transform(new Point(0, 0));

            listingOrigin.X.Should().BeGreaterThanOrEqualTo(viewerOrigin.X + pane.ActualWidth,
                "the listing sits beside the toolpath, in the widget column, not over it");
        });

    [Fact]
    public void EveryShellTabWithAView_ShowsIt() =>
        RunScenario("grbl-shell-tabs", (session, _) =>
        {
            var tabs = new[]
            {
                ("shell.tab.milling", "milling.view"),
                ("shell.tab.offsets", "offset.view"),
                ("shell.tab.tools", "tool.view"),
            };

            foreach ((string tabId, string? viewId) in tabs)
            {
                session.Ui.SelectTab(tabId);
                session.Main.MainTabIndex.Should().BeGreaterThanOrEqualTo(0);

                if (viewId is not null)
                {
                    session.Ui.IsVisibleAndSized(viewId).Should().BeTrue(
                        $"'{tabId}' must show '{viewId}'");
                }
            }

            // The application settings are a modal dialog now (menu → 설정 → 앱), not a rail tab.
            session.Ui.RunModal(
                    () =>
                    {
                        session.Ui.Invoke("shell.menu.settings");
                        session.Ui.Invoke("shell.menu.settings.app");
                    },
                    window =>
                    {
                        var ui = new Ui(window);
                        ui.IsVisibleAndSized("appconfig.view").Should().BeTrue(
                            "the application settings dialog must be laid out");

                        // The language combo lists the cultures the app can actually display (not a
                        // hardcoded set) and the theme choice is what the shell applies.
                        var languages = ui.Require<ComboBox>("appconfig.combo.language");
                        languages.Items.Count.Should().Be(session.Main.AppConfig!.Languages.Count);
                        languages.Items.Count.Should().BeGreaterThan(1,
                            "the app ships more than one culture");
                    })
                .Should().NotBeNull("설정 → 앱 must open the application settings dialog");
        });

    [Fact]
    public void TheConsole_LogsTheConversationAndClears() =>
        RunScenario("grbl-console-log", (session, _) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            session.Ui.SelectTab("grbl.subtab.console");
            session.Ui.IsVisibleAndSized("console.view").Should().BeTrue();

            // Send something from the MDI box so there is traffic to log.
            UiViewHost.OnInactiveWindow(session, new App.Features.Mdi.MDIView(), session.MDI, ui =>
            {
                ui.SetValue("mdi.box.command", "G0 X1");
                ui.Invoke("mdi.button.send");
            });

            var list = session.Ui.Require<ListBox>("console.list");
            session.Ui.WaitFor(() => list.Items.Count > 0, TimeSpan.FromSeconds(5))
                .Should().BeTrue("the console must show the commands and responses");

            int logged = list.Items.Count;
            logged.Should().BeGreaterThan(0);

            session.Ui.Invoke("console.button.clear");

            list.Items.Count.Should().Be(0, "Clear empties the log the operator is looking at");
            Output.WriteLine($"console logged {logged} line(s) before the clear");
        });

    [Fact]
    public void TheConsoleView_FollowsItsNewestLine() =>
        RunScenario("grbl-console-follow", (session, _) =>
        {
            var view = new ConsoleView { DataContext = session.Main.Console };
            UiViewHost.OnInactiveWindow(session, view, session.Main.Console, ui =>
            {
                var list = ui.Require<ListBox>("console.list");

                // The auto-scroll follows the tail, so the newest line is the one in view.
                for (int i = 0; i < 60; i++)
                    session.Main.Console.OutputLog.Add(new UI.Features.Console.ConsoleLine(i + 1, $"line {i}"));

                ui.WaitFor(() => list.Items.Count >= 60, TimeSpan.FromSeconds(5))
                    .Should().BeTrue("the added lines must be in the list");

                // The list builds its own ScrollViewer, so it carries no id of its own.
                ScrollViewer scroll = Ui.DescendantsOf<ScrollViewer>(list).First();
                ui.WaitFor(() => scroll.VerticalOffset >= scroll.ExtentHeight - scroll.ViewportHeight - 1,
                    TimeSpan.FromSeconds(5)).Should().BeTrue(
                    $"the log must follow its tail (offset {scroll.VerticalOffset:F0} of extent {scroll.ExtentHeight:F0})");
            });
        });
}
