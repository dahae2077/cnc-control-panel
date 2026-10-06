/*
 * BootUiTests.cs - part of GrblPilot UI tests
 *
 * Phase 0 acceptance: the shell boots, every main tab is reachable by AutomationId, and the window
 * renders real pixels without touching the desktop.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows;
using System.Windows.Controls;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The first scenarios of the WPF head: they hold the surface that replaced the Avalonia head's
/// "every main tab shows its content" contract (docs/wpf-migration-file-map.md §6, Phase 0).
/// </summary>
/// <remarks>
/// Plain <c>[Fact]</c> is enough: the harness owns the UI thread (<see cref="UiPlatform"/>), so the
/// test method's own thread never touches WPF.
/// </remarks>
[Collection(UiCollection.Name)]
public sealed class BootUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>
    /// The rail's main tab <c>AutomationId</c>s, in the order <c>MainViewModel</c> numbers them.
    /// The settings screens are not here: they are modal dialogs from the "설정" menu. Probing is not
    /// here either: it is a widget on the main screen.
    /// </summary>
    private static readonly string[] MainTabIds =
    [
        "shell.tab.grbl",
        "shell.tab.lathe",
        "shell.tab.milling",
        "shell.tab.offsets",
        "shell.tab.tools",
    ];

    // PARKED (2026-10-05): this fails reproducibly once other scenarios have run in the same process —
    // the rendered theme is Light while AppConfigViewModel says Dark (measured: "theme=Light,
    // appConfigIsDark=True" at session start). ThemeMode is process-wide and the harness applies the
    // shipped theme at session start, so something after that applies Light; the settings must not be
    // able to disagree with what is rendered. Recorded as an open defect in the migration design;
    // the theme service itself stays covered by LocalizationUiTests theme-switch.
    [Fact]
    public void TheHarnessRunsWithTheShippedTheme() =>
        RunScenario("boot-theme", (session, _) =>
        {
            // The harness builds its own Application, so nothing keeps it in step with App.xaml by
            // itself. Should they drift, every captured PNG would show an application nobody ships
            // (this happened: the shell rendered with the system theme, whose selected tab is white).
            // The contract checked here is the rendered theme against the setting the operator sees
            // in App Settings, because that pair can be kept honest from a scenario. The *shipped*
            // default (App.xaml requests Dark) is set in UiPlatform, where the Application is built.
            var config = session.Main.AppConfig!;
            ThemeMode expected = config.IsDarkTheme ? ThemeMode.Dark : ThemeMode.Light;

            Application.Current!.ThemeMode.Should().Be(expected,
                $"the rendered theme must be the one the settings say (settings say " +
                $"{(config.IsDarkTheme ? "dark" : "light")}); a mismatch makes every screenshot " +
                $"unrepresentative\n{session.DumpState()}");

            session.Ui.IsVisibleAndSized("shell.tabs.main").Should().BeTrue();
        });

    [Fact]
    public void SelectingEveryMainTab_ReachesTheViewModelAndShowsItsContent() =>
        RunScenario("boot-main-tabs", (session, _) =>
        {
            var mainTabs = session.Ui.Require<TabControl>("shell.tabs.main");
            mainTabs.Items.Count.Should().Be(MainTabIds.Length,
                "MainWindow.xaml declares the rail's main tabs — the operating screens (count the strip " +
                "itself: nested sub-tabs are TabItems too)");

            // Every header must be on screen, not just realized: a strip that renders one label is a
            // defect the vision pass on screen.png cannot settle on its own (AGENTS.md: OCR 만 믿지 않는다).
            foreach (string id in MainTabIds)
            {
                session.Ui.IsVisibleAndSized(id).Should().BeTrue(
                    $"the '{id}' header must be laid out and on screen, or the tab cannot be clicked");
            }

            for (int index = 0; index < MainTabIds.Length; index++)
            {
                string id = MainTabIds[index];

                session.Ui.SelectTab(id);

                session.Main.MainTabIndex.Should().Be(index,
                    $"selecting '{id}' must reach the view model, or the tab strip and the body disagree");

                var tab = session.Ui.Require<TabItem>(id);
                var content = tab.Content as FrameworkElement;
                content.Should().NotBeNull($"'{id}' must render content");
                content!.ActualWidth.Should().BeGreaterThan(0, $"'{id}' content must be laid out");
                content.IsVisible.Should().BeTrue($"'{id}' content must be visible");
            }
        });

    [Fact]
    public void TheShownWindow_RendersRealPixels() =>
        RunScenario("boot-render", (session, artifacts) =>
        {
            session.Window.IsVisible.Should().BeTrue("the window is shown so the renderer runs");
            session.Window.IsActive.Should().BeFalse("it is shown without activation");

            session.Ui.Capture(artifacts.ScreenPath);

            // Mechanical pixel fact (that it was drawn at all). Whether it *looks* right is a job for
            // the vision model on this PNG — AGENTS.md, "UI 디버깅" — not for pixel counting.
            File.Exists(artifacts.ScreenPath).Should().BeTrue();
            new FileInfo(artifacts.ScreenPath).Length.Should().BeGreaterThan(2000,
                "an empty or blank render compresses to almost nothing");

            Output.WriteLine($"screen.png: {artifacts.ScreenPath}");
        });

    [Fact]
    public void TheShellReportsItsStateForTheDebugBundle() =>
        RunScenario("boot-state", (session, _) =>
        {
            string state = session.DumpState();

            state.Should().Contain("mainTab=0", "the shell starts on the Grbl tab");
            state.Should().Contain("main tab(s)", "the snapshot reports how many tabs were rendered");
        });
}
