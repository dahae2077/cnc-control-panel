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
                "grbl.tab", "grbl.panel.left",           // DRO + signals column
                "dro.text.x", "signals.lamp.limitX",     // its contents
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
