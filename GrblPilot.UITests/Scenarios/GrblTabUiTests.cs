/*
 * GrblTabUiTests.cs - part of GrblPilot UI tests
 *
 * Phase 3 acceptance: the shell's main tab is assembled — panels, quick tabs, machine control bar and
 * the program / console sub-tabs — and the console really logs the protocol.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;
using GrblPilot.Wpf.App.Features.Console;
using GrblPilot.Wpf.App.Features.Goto;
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
                "grbl.tab", "dro.view", "signals.view",  // readouts, bare in the right column
                "dro.text.x", "signals.lamp.limitX",     // their contents
                "jog.view", "mdi.view",                  // always-on manual controls
                "grbl.button.home", "grbl.button.unlock", "grbl.button.reset",
                "job.button.cycleStart", "job.button.feedHold", "job.button.stop",
                "job.button.rewind", "job.progress",
                "grbl.subtabs", "grbl.subtab.program", "grbl.subtab.console",
            })
            {
                session.Ui.IsVisibleAndSized(id).Should().BeTrue($"'{id}' must be on screen");
            }

            // No program is loaded, so the cycle-start button must be dead — a live button that does
            // nothing is exactly the defect the surface scenarios exist for.
            session.Ui.Require<Button>("job.button.cycleStart").IsEnabled.Should().BeFalse();
            session.Ui.IsVisibleAndSized("job.text.toolChangePrompt").Should().BeFalse(
                "the tool-change prompt is hidden until the controller asks for one");

            session.Ui.Capture(artifacts.ScreenPath);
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
                "shell.tab.grbl", "shell.tab.probing", "shell.tab.lathe", "shell.tab.offsets",
                "shell.tab.tools", "shell.tab.settings", "shell.tab.appSettings",
                "jog.button.x.minus", "jog.button.x.plus",
                "jog.button.y.minus", "jog.button.y.plus",
                "jog.button.z.minus", "jog.button.z.plus",
                "jog.button.a.minus", "jog.button.a.plus", "jog.button.cancel",
                "jog.button.b.minus", "jog.button.b.plus",
                "jog.button.c.minus", "jog.button.c.plus",
                "dro.button.zero.x", "dro.button.zero.y", "dro.button.zero.z", "dro.button.zeroAll",
            ];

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
    /// The rotary pairs belong to axes the controller has not named yet, so they are laid out but
    /// disabled — and a disabled button is exactly what the surface-wired audit skips, which is why
    /// their wiring is pinned here. A jog button with no press/release pair would look live the
    /// moment a four-axis machine connects.
    /// </summary>
    [Fact]
    public void TheRotaryAxisButtons_AreLaidOutDisabledAndWired() =>
        RunScenario("grbl-rotary-wired", (session, _) =>
        {
            foreach (string id in new[]
            {
                "jog.button.a.minus", "jog.button.a.plus",
                "jog.button.b.minus", "jog.button.b.plus",
                "jog.button.c.minus", "jog.button.c.plus",
            })
            {
                Wpf.App.Controls.JogButton button = session.Ui.Require<Wpf.App.Controls.JogButton>(id);

                button.PressCommand.Should().NotBeNull($"'{id}' must start a jog");
                button.ReleaseCommand.Should().NotBeNull($"'{id}' must stop the jog it started");

                // Laid out and taking its space — the panel must not resize when an axis turns out
                // to exist — but not pressable until the controller has said which axes it has.
                button.IsVisible.Should().BeTrue($"'{id}' keeps its place until an axis is ruled out");
                button.IsEnabled.Should().BeFalse($"'{id}' must wait for the controller to name its axes");
            }
        });

    /// <summary>
    /// The whole path, controller to layout: the simulator answers the handshake with three axes
    /// ("[AXS:3:XYZ]"), so the rotary pairs must go hidden — and hidden, never collapsed, so the
    /// panel keeps its shape.
    /// </summary>
    [Fact]
    public void AThreeAxisController_HidesTheRotaryPairs() =>
        RunScenario("grbl-rotary-hidden", (session, _) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            var jog = session.Main.Jog;
            session.Ui.WaitFor(() => jog.AxesKnown, TimeSpan.FromSeconds(10))
                .Should().BeTrue($"the handshake must name the axes\n{session.DumpState()}");

            jog.ReportedAxes.Should().Be("XYZ", "the simulator answers [AXS:3:XYZ]");

            foreach (string id in new[]
            {
                "jog.button.a.minus", "jog.button.a.plus",
                "jog.button.b.minus", "jog.button.c.plus",
            })
            {
                session.Ui.Require<Wpf.App.Controls.JogButton>(id).IsVisible
                    .Should().BeFalse($"'{id}' belongs to an axis this machine does not have");
            }

            // Hidden, not Collapsed: the button is gone from view but still measured, which is what
            // keeps the panel from resizing when an axis appears or disappears.
            session.Ui.Require<Wpf.App.Controls.JogButton>("jog.button.a.minus").ActualWidth
                .Should().BeGreaterThan(0d, "a hidden pair still takes its place");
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

    [Fact]
    public void TheQuickTabs_SwitchWhichControlPanelIsShown() =>
        RunScenario("grbl-quick-tabs", (session, _) =>
        {
            // The main panel is the default.
            session.Ui.IsVisibleAndSized("grbl.quick.panel.main").Should().BeTrue();

            session.Ui.Invoke("grbl.quick.toggle.goto");

            session.Main.QuickPanel.Should().Be("Goto", "the click must reach the view model");
            session.Ui.Require<GotoView>("goto.view").Should().NotBeNull();
            session.Ui.IsVisibleAndSized("grbl.quick.panel.goto").Should().BeTrue("the Goto panel is shown");
            session.Ui.IsVisibleAndSized("grbl.quick.panel.main").Should().BeFalse("and the main panel is not");

            // Clicking the same quick tab again goes back to the main panel (MainViewModel's rule).
            session.Ui.Invoke("grbl.quick.toggle.goto");

            session.Main.QuickPanel.Should().Be("Main");
            session.Ui.IsVisibleAndSized("grbl.quick.panel.main").Should().BeTrue();

            // The macro panel carries the real view now, not a placeholder.
            session.Ui.Invoke("grbl.quick.toggle.macro");

            session.Main.QuickPanel.Should().Be("Macro");
            session.Ui.IsVisibleAndSized("grbl.quick.panel.macro").Should().BeTrue();
            session.Ui.IsVisibleAndSized("macro.view").Should().BeTrue("the macro grid is inside the panel");
        });

    [Fact]
    public void EveryShellTabWithAView_ShowsIt() =>
        RunScenario("grbl-shell-tabs", (session, _) =>
        {
            var tabs = new[]
            {
                ("shell.tab.offsets", "offset.view"),
                ("shell.tab.tools", "tool.view"),
                ("shell.tab.settings", "settings.view"),
                ("shell.tab.appSettings", "appconfig.view"),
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

            // The language combo lists the cultures the app can actually display (not a hardcoded set)
            // and the theme choice is what the shell applies.
            session.Ui.SelectTab("shell.tab.appSettings");
            var languages = session.Ui.Require<ComboBox>("appconfig.combo.language");
            languages.Items.Count.Should().Be(session.Main.AppConfig!.Languages.Count);
            languages.Items.Count.Should().BeGreaterThan(1, "the app ships more than one culture");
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
            UiViewHost.OnInactiveWindow(session, new Wpf.App.Features.Mdi.MDIView(), session.MDI, ui =>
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
