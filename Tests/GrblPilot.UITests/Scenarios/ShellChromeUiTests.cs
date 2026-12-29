/*
 * ShellChromeUiTests.cs - part of GrblPilot UI tests
 *
 * Contract: the menu bar is how the operator reaches the dialogs (the settings screens
 * included, which moved off the rail), so every one of them has to do what it says.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows;
using System.Windows.Controls;
using GrblPilot.UI.Shell;
using GrblPilot.App.Features.ToolWindows;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The shell's chrome: the menu and the commands the operator presses first.
/// </summary>
/// <remarks>
/// <para>
/// A menu item only exists once its submenu is open, and it then lives in a popup visual tree of its
/// own — <see cref="Ui"/> searches every presentation source for that reason.
/// </para>
/// <para>
/// The icon toolbar (open / refresh / camera / gear / connect / disconnect, <c>shell.toolbar.*</c>)
/// that used to sit above the tabs is gone (MainWindow.xaml, 2026-10-06): each of its buttons either
/// repeated a menu item or a rail tab. Nothing here replaces it — the menu assertions below and the
/// rail tabs are the paths that remain, which is why they are the ones this file pins.
/// </para>
/// </remarks>
[Collection(UiCollection.Name)]
public sealed class ShellChromeUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void TheMenu_IsWired() =>
        RunScenario("shell-chrome", (session, artifacts) =>
        {
            var ids = new[]
            {
                // Menu bar (the top-level items themselves are always there)
                "shell.menu", "shell.menu.file", "shell.menu.connect", "shell.menu.camera",
                "shell.menu.settings", "shell.menu.help",
            };

            foreach (string id in ids)
                session.Ui.IsVisibleAndSized(id).Should().BeTrue($"'{id}' must be on screen");

            // A submenu's items only exist while it is open, so each one is opened, inspected and closed
            // again — the way an operator finds out what is in it.
            AssertMenu(session, "shell.menu.file",
                "shell.menu.file.open", "shell.menu.file.close", "shell.menu.file.dryRun",
                "shell.menu.file.exit");
            AssertMenu(session, "shell.menu.connect",
                "shell.menu.connect.connect", "shell.menu.connect.disconnect");
            AssertMenu(session, "shell.menu.camera",
                "shell.menu.camera.open", "shell.menu.camera.capture");
            AssertMenu(session, "shell.menu.settings",
                "shell.menu.settings.app", "shell.menu.settings.controller");
            AssertMenu(session, "shell.menu.help",
                "shell.menu.help.wiki", "shell.menu.help.about");

            // Theme, Language, and Layout were moved into the Application Options dialog.
            var settingsMenu = session.Ui.Require<MenuItem>("shell.menu.settings");
            settingsMenu.Items.Count.Should().Be(2);
            (settingsMenu.Items[0] as MenuItem)?.GetValue(System.Windows.Automation.AutomationProperties.AutomationIdProperty)
                .Should().Be("shell.menu.settings.app");

            // Language switching lives in the Application Options dialog now.
            session.Ui.RunModal(
                () =>
                {
                    session.Ui.Invoke("shell.menu.settings");
                    session.Ui.Invoke("shell.menu.settings.app");
                },
                window =>
                {
                    session.Ui.Pump();
                    var dialogUi = new Ui(window);
                    var combo = dialogUi.Require<ComboBox>("appconfig.combo.language");
                    combo.SelectedIndex.Should().Be(0);

                    combo.SelectedIndex = 1;
                    session.Ui.Pump();
                    session.Main.AppConfig!.SelectedLanguageIndex.Should().Be(1);

                    // Restore default language before capturing the chrome.
                    combo.SelectedIndex = 0;
                    session.Ui.Pump();
                });

            // The chrome itself, for the vision pass: what is left above the tabs. Captured before the
            // menu items are opened — opening and closing one leaves it highlighted, which is a harness
            // artifact that would end up in the frame.
            session.Ui.Capture(artifacts.ScreenPath);

            // The camera has no view in this head, so its items stay disabled rather than opening
            // nothing.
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

    /// <summary>
    /// The settings screens are configuration, not operation, so they open from the "설정" menu as modal
    /// dialogs rather than taking a rail tab — and the main window dims for as long as one is up.
    /// </summary>
    /// <remarks>
    /// WPF blocks the owner's input by itself while a modal is shown; the veil is the visual half
    /// (<c>shell.modalOverlay</c>), and it has to be up <b>only</b> while a modal is, or a touch
    /// operator is told the panel is blocked when it is not. The capture is for the vision pass — the
    /// modal window itself is a separate presentation source and cannot appear in the frame, so the
    /// picture shows the dimmed shell behind it.
    /// </remarks>
    [Fact]
    public void TheSettingsMenu_OpensTheDialogAndDimsTheMainWindow() =>
        RunScenario("shell-menu-settings", (session, artifacts) =>
        {
            session.Ui.IsVisibleAndSized("shell.modalOverlay").Should().BeFalse(
                "the main window is dimmed only while a modal is up");

            Window? dialog = session.Ui.RunModal(
                () =>
                {
                    session.Ui.Invoke("shell.menu.settings");
                    session.Ui.Invoke("shell.menu.settings.controller");
                },
                window =>
                {
                    session.Ui.Pump();

                    new Ui(window).IsVisibleAndSized("settings.view").Should().BeTrue(
                        "the controller settings dialog must be laid out");

                    session.Ui.IsVisibleAndSized("shell.modalOverlay").Should().BeTrue(
                        "the main window must be dimmed while the settings modal is up");

                    session.Ui.Capture(Path.Combine(artifacts.Root, "main-dimmed.png"));
                });

            dialog.Should().NotBeNull("설정 → 컨트롤러 must open the controller settings dialog");
            dialog!.Title.Should().Be("컨트롤러 설정",
                "the dialog title must resolve from the string dictionary (Settings_Title)");

            session.Ui.Pump();
            session.Ui.IsVisibleAndSized("shell.modalOverlay").Should().BeFalse(
                "the dim must come down when the modal closes");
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
    public void TheConnectionMenu_OpensTheConnectionSettingsDialog() =>
        RunScenario("shell-menu-connection", (session, _) =>
        {
            Window? dialog = session.Ui.RunModal(
                () =>
                {
                    session.Ui.Invoke("shell.menu.connect");
                    session.Ui.Invoke("shell.menu.connect.connect");
                },
                window => new Ui(window).IsVisibleAndSized("connection.button.connect")
                    .Should().BeTrue("the connection bar must be laid out"));

            dialog.Should().NotBeNull();
            Ui.RequireView<App.Features.Connection.ConnectionView>(dialog!).Should()
                .BeOfType<App.Features.Connection.ConnectionView>();

            Output.WriteLine($"connection dialog title='{dialog!.Title}'");
        });

    [Fact]
    public void TheConnectionMenu_TogglesEnabledStateWithConnection() =>
        RunScenario("shell-menu-connection-enabled", (session, _) =>
        {
            // Disconnected: Connect is enabled, Disconnect is disabled.
            session.Ui.Invoke("shell.menu.connect");
            session.Ui.Require<MenuItem>("shell.menu.connect.connect").IsEnabled.Should().BeTrue();
            session.Ui.Require<MenuItem>("shell.menu.connect.disconnect").IsEnabled.Should().BeFalse();
            session.Ui.Require<MenuItem>("shell.menu.connect").IsSubmenuOpen = false;
            session.Ui.Pump();

            // Connected: Connect is disabled, Disconnect is enabled.
            session.Main.Connection.IsConnected = true;
            session.Ui.Pump();

            session.Ui.Invoke("shell.menu.connect");
            session.Ui.Require<MenuItem>("shell.menu.connect.connect").IsEnabled.Should().BeFalse();
            session.Ui.Require<MenuItem>("shell.menu.connect.disconnect").IsEnabled.Should().BeTrue();
            session.Ui.Require<MenuItem>("shell.menu.connect").IsSubmenuOpen = false;
            session.Ui.Pump();

            // Disconnected again: reverts cleanly.
            session.Main.Connection.IsConnected = false;
            session.Ui.Pump();

            session.Ui.Invoke("shell.menu.connect");
            session.Ui.Require<MenuItem>("shell.menu.connect.connect").IsEnabled.Should().BeTrue();
            session.Ui.Require<MenuItem>("shell.menu.connect.disconnect").IsEnabled.Should().BeFalse();
            session.Ui.Require<MenuItem>("shell.menu.connect").IsSubmenuOpen = false;
        });
}
