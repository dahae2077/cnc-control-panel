/*
 * ShellChromeUiTests.cs - part of GrblPilot UI tests
 *
 * Phase 5 acceptance: the menu bar and the icon toolbar are the way the operator reaches the dialogs,
 * the settings tab and the connection — so every one of them has to do what it says.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Controls;
using GrblPilot.UI.Shell;
using GrblPilot.Wpf.App.Features.ToolWindows;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The shell's chrome: the menu, the toolbar and the two commands the operator presses first.
/// </summary>
/// <remarks>
/// A menu item only exists once its submenu is open, and it then lives in a popup visual tree of its
/// own — <see cref="Ui"/> searches every presentation source for that reason.
/// </remarks>
[Collection(UiCollection.Name)]
public sealed class ShellChromeUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void TheMenuAndToolbar_AreWired() =>
        RunScenario("shell-chrome", (session, artifacts) =>
        {
            var ids = new[]
            {
                // Menu bar (the top-level items themselves are always there)
                "shell.menu", "shell.menu.file", "shell.menu.connect", "shell.menu.camera",
                "shell.menu.tuning", "shell.menu.help", "shell.menu.language",
                // Icon toolbar
                "shell.toolbar.openFile", "shell.toolbar.refresh", "shell.toolbar.camera",
                "shell.toolbar.settings", "shell.toolbar.connect", "shell.toolbar.disconnect",
            };

            foreach (string id in ids)
                session.Ui.IsVisibleAndSized(id).Should().BeTrue($"'{id}' must be on screen");

            // A submenu's items only exist while it is open, so each one is opened, inspected and closed
            // again — the way an operator finds out what is in it.
            AssertMenu(session, "shell.menu.file",
                "shell.menu.file.open", "shell.menu.file.close", "shell.menu.file.dryRun",
                "shell.menu.file.console", "shell.menu.file.exit");
            AssertMenu(session, "shell.menu.connect",
                "shell.menu.connect.connect", "shell.menu.connect.disconnect",
                "shell.menu.connect.settings");
            AssertMenu(session, "shell.menu.camera",
                "shell.menu.camera.open", "shell.menu.camera.capture");
            AssertMenu(session, "shell.menu.tuning", "shell.menu.tuning.stepperCalibration");
            AssertMenu(session, "shell.menu.help",
                "shell.menu.help.wiki", "shell.menu.help.errors", "shell.menu.help.about");
            AssertMenu(session, "shell.menu.language", "shell.menu.language.settings");

            // Nothing is connected, so Connect is available and Disconnect is not — the state the
            // operator reads before pressing anything.
            session.Ui.Require<Button>("shell.toolbar.connect").IsEnabled.Should().BeTrue();
            session.Ui.Require<Button>("shell.toolbar.disconnect").IsEnabled.Should().BeFalse();

            // The chrome itself, for the vision pass: the menu labels and the toolbar glyphs are the
            // parts a scenario can only measure as "present" (design §6.5). Captured before the menu
            // items are opened — opening and closing one leaves it highlighted, which is a harness
            // artifact that would end up in the frame.
            session.Ui.Capture(artifacts.ScreenPath);

            // The camera has no view in this head, so its items stay disabled rather than opening
            // nothing (docs/project-status.md §3.2).
            session.Ui.Invoke("shell.menu.camera");
            session.Ui.Require<MenuItem>("shell.menu.camera.open").IsEnabled.Should().BeFalse();
            session.Ui.Invoke("shell.menu.camera");
        });

    /// <summary>
    /// Opens a submenu, checks its items are on screen, and closes it again. The items do not exist
    /// until it is open, so this is also how the harness can see them at all.
    /// </summary>
    private static void AssertMenu(UiSession session, string menuId, params string[] itemIds)
    {
        session.Ui.Invoke(menuId);
        session.Ui.Require<MenuItem>(menuId).IsSubmenuOpen.Should().BeTrue($"'{menuId}' must open");

        foreach (string id in itemIds)
            session.Ui.IsVisibleAndSized(id).Should().BeTrue(
                $"'{id}' must be in the opened menu — {session.Ui.Describe(id)}");

        session.Ui.Invoke(menuId);
    }

    [Fact]
    public void TheToolbarSettingsButton_SelectsTheAppSettingsTab() =>
        RunScenario("shell-toolbar-settings", (session, _) =>
        {
            session.Ui.Invoke("shell.toolbar.settings");

            session.Main.MainTabIndex.Should().Be(MainViewModel.AppSettingsTabIndex,
                "the toolbar's settings button must land on the application settings tab");
            session.Ui.IsVisibleAndSized("appconfig.view").Should().BeTrue();
        });

    [Fact]
    public void TheHelpMenu_OpensTheAboutDialog() =>
        RunScenario("shell-menu-about", (session, _) =>
        {
            Window? dialog = session.Ui.RunModal(
                () =>
                {
                    // A submenu has to be opened before its items exist at all.
                    session.Ui.Invoke("shell.menu.help");
                    session.Ui.Invoke("shell.menu.help.about");
                },
                window => new Ui(window).IsVisibleAndSized("dialog.close")
                    .Should().BeTrue("the About dialog must be laid out"));

            dialog.Should().NotBeNull("Help → About must open the About dialog");
            Ui.RequireView<AboutView>(dialog!).Should().BeOfType<AboutView>();
        });

    [Fact]
    public void TheTuningMenu_OpensTheStepperCalibrationWizard() =>
        RunScenario("shell-menu-stepper", (session, _) =>
        {
            Window? dialog = session.Ui.RunModal(
                () =>
                {
                    session.Ui.Invoke("shell.menu.tuning");
                    session.Ui.Invoke("shell.menu.tuning.stepperCalibration");
                },
                window => new Ui(window).IsVisibleAndSized("stepper.button.read")
                    .Should().BeTrue("the wizard must be laid out"));

            dialog.Should().NotBeNull();
            Ui.RequireView<StepperCalibrationView>(dialog!).Should().BeOfType<StepperCalibrationView>();
        });

    [Fact]
    public void TheConnectionMenu_OpensTheConnectionSettingsDialog() =>
        RunScenario("shell-menu-connection", (session, _) =>
        {
            Window? dialog = session.Ui.RunModal(
                () =>
                {
                    session.Ui.Invoke("shell.menu.connect");
                    session.Ui.Invoke("shell.menu.connect.settings");
                },
                window => new Ui(window).IsVisibleAndSized("connection.button.connect")
                    .Should().BeTrue("the connection bar must be laid out"));

            dialog.Should().NotBeNull();
            Ui.RequireView<Wpf.App.Features.Connection.ConnectionView>(dialog!).Should()
                .BeOfType<Wpf.App.Features.Connection.ConnectionView>();

            Output.WriteLine($"connection dialog title='{dialog!.Title}'");
        });
}
