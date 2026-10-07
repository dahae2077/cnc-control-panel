/*
 * SurfaceAuditUiTests.cs - part of GrblPilot UI tests
 *
 * Phase 6 acceptance: the whole surface, not just the panels that happened to get a scenario. These
 * three audits are what catches a dead button or a nameless control on the tab nobody clicked yet
 * (docs/wpf-migration-file-map.md §6, Phase 6).
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using GrblPilot.Wpf.App.Controls;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The surface as a whole: every tab and sub-tab clicked, every interaction point named and wired.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class SurfaceAuditUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>Sub-tab strips inside the shell, by the id of the TabControl that holds them.</summary>
    private static readonly string[] SubTabIds = ["grbl.subtabs"];

    [Fact]
    public void EveryMainTabAndSubTab_ShowsItsContent() =>
        RunScenario("surface-tabs", (session, artifacts) =>
        {
            TabControl main = session.Ui.Require<TabControl>("shell.tabs.main");
            var report = new StringBuilder();

            for (int index = 0; index < main.Items.Count; index++)
            {
                var tab = (TabItem)main.Items[index];
                session.Ui.SelectTab(tab);

                session.Main.MainTabIndex.Should().Be(index,
                    "selecting a tab must reach the view model (it owns the index)");
                tab.IsSelected.Should().BeTrue("the tab the operator clicked is the one that shows");

                // The content is attached and really laid out: a zero-sized panel is a blank tab.
                var content = (FrameworkElement)tab.Content;
                content.IsVisible.Should().BeTrue($"tab {index} content must be visible");
                content.ActualWidth.Should().BeGreaterThan(0, $"tab {index} content must have a width");
                content.ActualHeight.Should().BeGreaterThan(0, $"tab {index} content must have a height");

                report.AppendLine($"tab {index} '{tab.Header}': " +
                                  $"{content.ActualWidth:F0}x{content.ActualHeight:F0}, " +
                                  content.GetType().Name);

                foreach (string subTabId in SubTabIds)
                {
                    if (session.Ui.Find(subTabId) is not TabControl subTabs)
                        continue;

                    for (int sub = 0; sub < subTabs.Items.Count; sub++)
                    {
                        var subTab = (TabItem)subTabs.Items[sub];
                        session.Ui.SelectTab(subTab);

                        subTab.IsSelected.Should().BeTrue($"sub-tab {sub} of '{subTabId}' must select");

                        var subContent = (FrameworkElement)subTab.Content;
                        subContent.IsVisible.Should().BeTrue($"sub-tab {sub} content must be visible");
                        subContent.ActualHeight.Should().BeGreaterThan(0);

                        report.AppendLine($"  sub-tab {sub} '{subTab.Header}': " +
                                          $"{subContent.ActualWidth:F0}x{subContent.ActualHeight:F0}");
                    }

                    session.Ui.SelectTab((TabItem)subTabs.Items[0]);
                }
            }

            Output.WriteLine(report.ToString());
            session.Ui.Capture(artifacts.ScreenPath);
        });

    [Fact]
    public void EveryInteractionPoint_CarriesAnAutomationId() =>
        RunScenario("surface-ids", (session, _) =>
        {
            var offenders = new List<string>();
            TabControl main = session.Ui.Require<TabControl>("shell.tabs.main");

            // Every tab's content, not only the one that is showing: walk them one by one.
            for (int index = 0; index < main.Items.Count; index++)
            {
                var tab = (TabItem)main.Items[index];
                session.Ui.SelectTab(tab);

                Walk(session.Ui.Window, offenders, $"tab {index} '{tab.Header}'");
            }

            // Menu items only exist while their menu is open, and they live in a popup of their own.
            foreach (MenuItem menu in session.Ui.FindAll<MenuItem>().Where(m => m.HasItems).ToList())
            {
                string id = AutomationProperties.GetAutomationId(menu);
                session.Ui.Invoke(id);

                foreach (DependencyObject root in session.Ui.PopupRoots)
                    Walk(root, offenders, $"menu '{menu.Header}'");

                session.Ui.Invoke(id);
            }

            offenders.Should().BeEmpty(
                "every control the operator can press or type into needs an AutomationId so a test can " +
                "reach it without depending on text:\n" + string.Join("\n", offenders));
        });

    /// <summary>
    /// No <c>AutomationId</c> is used twice in the shell.
    /// </summary>
    /// <remarks>
    /// A scenario takes the <b>first</b> match for an id, so a duplicate is silent: two panels on
    /// screen where one was meant. Found by hand once — an edit to the widget column left the macro
    /// panel listed twice, and every assertion still passed because both copies were "on screen".
    /// </remarks>
    [Fact]
    public void NoAutomationId_IsUsedTwice() =>
        RunScenario("surface-duplicate-ids", (session, _) =>
        {
            List<string> duplicates = session.Ui.FindAllAnywhere<DependencyObject>()
                .Select(AutomationProperties.GetAutomationId)
                .Where(id => !string.IsNullOrEmpty(id))
                .GroupBy(id => id)
                .Where(group => group.Count() > 1)
                .Select(group => $"{group.Key} x{group.Count()}")
                .ToList();

            duplicates.Should().BeEmpty(
                "a duplicate id hides a second control from every scenario that looks it up:\n" +
                string.Join("\n", duplicates));
        });

    [Fact]
    public void EveryEnabledButton_IsWired() =>
        RunScenario("surface-wired", (session, _) =>
        {
            // The bar's controller controls (Home / Unlock / Reset / Cycle Start / Feed Hold) are
            // disabled without a link, and a disabled button is skipped below — so the audit connects
            // first, or it would stop covering exactly the controls an operator reaches for.
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            var dead = new List<string>();
            TabControl main = session.Ui.Require<TabControl>("shell.tabs.main");

            for (int index = 0; index < main.Items.Count; index++)
            {
                session.Ui.SelectTab((TabItem)main.Items[index]);

                foreach (ButtonBase button in Buttons(session.Ui.Window))
                {
                    if (!button.IsEnabled || button.Visibility != Visibility.Visible)
                        continue;   // a disabled placeholder is a documented state, not a defect

                    if (IsWired(button))
                        continue;

                    dead.Add($"{AutomationProperties.GetAutomationId(button)} " +
                             $"({button.GetType().Name} '{Label(button)}') on tab {index}");
                }
            }

            dead.Should().BeEmpty(
                "an enabled button with nothing behind it is the '무반응 버튼' defect this harness " +
                "exists to catch (a Command, or a control that exposes its own press/release API):\n" +
                string.Join("\n", dead));
        });

    [Fact]
    public void EveryRadioGroup_IsDisplayOnlyAndClickRunsACommand() =>
        RunScenario("surface-radios", (session, _) =>
        {
            var offenders = new List<string>();
            TabControl main = session.Ui.Require<TabControl>("shell.tabs.main");

            for (int index = 0; index < main.Items.Count; index++)
            {
                session.Ui.SelectTab((TabItem)main.Items[index]);

                foreach (RadioButton radio in Buttons(session.Ui.Window).OfType<RadioButton>())
                {
                    string id = AutomationProperties.GetAutomationId(radio);
                    Binding? binding = BindingOperations.GetBinding(radio, ToggleButton.IsCheckedProperty);

                    // Two-way IsChecked is the defect D1 shape: WPF's radio-group housekeeping (unchecking
                    // the other radio) travels back through the binding and "undoes" the setting, so a
                    // view being realised could change the theme or the jog mode on its own.
                    if (binding is { Mode: BindingMode.Default or BindingMode.TwoWay or BindingMode.OneWayToSource })
                        offenders.Add($"{id}: IsChecked is bound '{binding.Path.Path}' with mode " +
                                      $"{binding.Mode} (must be OneWay)");

                    if (radio.Command is null)
                        offenders.Add($"{id}: no Command (clicking it would only flip the radio)");
                }
            }

            offenders.Should().BeEmpty(
                "a radio group is display plus a command, never a two-way write-back:\n" +
                string.Join("\n", offenders));
        });

    /// <summary>
    /// A keyboard shortcut a control advertises in its tooltip has to be bound — and to that control's own
    /// command.
    /// </summary>
    /// <remarks>
    /// The tip is the operator's only notice that a key exists (the Reset button reads "Ctrl-X — 소프트
    /// 리셋"), so a tip with nothing behind it is a promise the app does not keep: pressing the key does
    /// nothing, or — in a focused text box, where Ctrl-X is cut — something else entirely. Comparing the
    /// binding with the button's <b>own</b> command also keeps the two from drifting apart, and makes a
    /// gesture claimed by two controls fail whichever of them the binding does not run.
    /// </remarks>
    [Fact]
    public void EveryAdvertisedShortcut_IsBoundToItsControlCommand() =>
        RunScenario("surface-shortcuts", (session, _) =>
        {
            var offenders = new List<string>();
            TabControl main = session.Ui.Require<TabControl>("shell.tabs.main");

            for (int index = 0; index < main.Items.Count; index++)
            {
                session.Ui.SelectTab((TabItem)main.Items[index]);

                foreach (ButtonBase button in Buttons(session.Ui.Window))
                {
                    if (button.ToolTip is not string tip || button.Command is not { } command)
                        continue;

                    Match shortcut = AdvertisedShortcut(tip);

                    if (!shortcut.Success)
                        continue;

                    if (!IsBound(session.Ui.Window, shortcut, command))
                        offenders.Add($"{AutomationProperties.GetAutomationId(button)} " +
                                      $"('{Label(button)}') advertises '{shortcut.Value}' with nothing " +
                                      "bound to its command");
                }
            }

            offenders.Should().BeEmpty(
                "a tip that names a key is the operator's only notice that the key exists, so the key has " +
                "to run that control's command (MainWindow.InputBindings):\n" + string.Join("\n", offenders));
        });

    /// <summary>The keyboard gesture a tip advertises (<c>Ctrl+X</c>), or a no-match when it names none.</summary>
    private static Match AdvertisedShortcut(string tip) => Regex.Match(tip, @"Ctrl\s*\+\s*([A-Za-z0-9])");

    /// <summary>Whether the window binds <paramref name="gesture"/> to <paramref name="command"/>.</summary>
    private static bool IsBound(Window window, Match gesture, ICommand command)
    {
        var key = (Key)Enum.Parse(typeof(Key), gesture.Groups[1].Value.ToUpperInvariant());

        return window.InputBindings.OfType<KeyBinding>().Any(binding =>
            binding.Modifiers == ModifierKeys.Control
            && binding.Key == key
            && ReferenceEquals(binding.Command, command));
    }

    /// <summary>
    /// Whether pressing the button does something. Three shapes count, and they are the three ways this
    /// shell wires an operator's press:
    /// <list type="bullet">
    /// <item>a <c>Command</c> (a <c>[RelayCommand]</c> on the view model);</item>
    /// <item>a <see cref="JogButton"/>, which has no <c>Command</c> of its own — it exposes the commands
    /// its template binds to (<c>PressCommand</c>/<c>ReleaseCommand</c>), which is how a test drives it;</item>
    /// <item>a toggle (<see cref="CheckBox"/>) whose <c>IsChecked</c> writes back to the view model.
    /// Pressing it is what moves the setting, so a one-way binding is flagged: the box would flip on
    /// screen and change nothing. A <see cref="RadioButton"/> is <b>not</b> allowed to use this shape —
    /// see <see cref="EveryRadioGroup_IsDisplayOnlyAndClickRunsACommand"/> (defect D1).</item>
    /// </list>
    /// </summary>
    private static bool IsWired(ButtonBase button) => button switch
    {
        JogButton jog => jog.PressCommand is not null && jog.ReleaseCommand is not null,

        // Radios must carry a command; their IsChecked is display-only (audited above).
        RadioButton radio => radio.Command is not null,

        ToggleButton toggle => toggle.Command is not null
                               || BindingOperations.GetBinding(toggle, ToggleButton.IsCheckedProperty)
                                   is { Mode: BindingMode.Default or BindingMode.TwoWay or BindingMode.OneWayToSource },

        _ => button.Command is not null,
    };

    /// <summary>
    /// Adds every interactive element without an <c>AutomationId</c> to <paramref name="offenders"/>.
    /// </summary>
    /// <remarks>
    /// Almost nothing is skipped, and that is deliberate: an earlier version stopped at any control
    /// that had an id, which silenced the whole audit — every view is a <see cref="UserControl"/> with a
    /// <c>*.view</c> id, so nothing inside any tab was ever looked at (found by removing one id on
    /// purpose and watching the audit pass anyway). The only subtrees that are skipped are
    /// <see cref="ScrollBar"/> (chrome in every scrollable panel) and the insides of the controls whose
    /// parts are generated by their own template — <see cref="MenuItem"/>, <see cref="Expander"/>,
    /// <see cref="ComboBox"/>, <see cref="DataGrid"/> headers and <see cref="NumericField"/>/<see
    /// cref="JogButton"/> spinners — since those are driven through the identified control itself.
    /// A failing line names the whole ancestor chain, so an unexpected offender shows who owns it.
    /// </remarks>
    private static void Walk(DependencyObject node, List<string> offenders, string where)
    {
        if (node is ScrollBar)
            return;

        if (node is UIElement element && IsInteractive(element) && !HasId(element)
            && OwnedByItsControl(element) is null)
        {
            offenders.Add($"{where}: {element.GetType().Name} '{Label(element)}' " +
                          $"← {Chain(element)}");
        }

        foreach (DependencyObject child in Children(node))
            Walk(child, offenders, where);
    }

    /// <summary>Every button in the tree, control internals excluded (same two rules as the id audit).</summary>
    private static IEnumerable<ButtonBase> Buttons(DependencyObject node)
    {
        if (node is ScrollBar)
            yield break;

        if (node is UIElement element && IsInteractive(element) && HasId(element))
        {
            if (element is ButtonBase button)
                yield return button;

            yield break;
        }

        if (node is ButtonBase orphan)
            yield return orphan;

        foreach (DependencyObject child in Children(node))
            foreach (ButtonBase found in Buttons(child))
                yield return found;
    }

    private static IEnumerable<DependencyObject> Children(DependencyObject node)
    {
        if (node is not Visual and not System.Windows.Media.Media3D.Visual3D)
            yield break;

        int count = VisualTreeHelper.GetChildrenCount(node);

        for (int i = 0; i < count; i++)
            yield return VisualTreeHelper.GetChild(node, i);
    }

    /// <summary>
    /// The control that owns <paramref name="element"/> as one of its own template parts, or <c>null</c>
    /// when the element is something a view placed. Those parts have no id of their own by design: the
    /// identified control is what the operator (and a test) reaches.
    /// </summary>
    private static DependencyObject? OwnedByItsControl(DependencyObject element)
    {
        for (DependencyObject? parent = ParentOf(element); parent is not null; parent = ParentOf(parent))
        {
            // Each of these generates its own parts and is itself the identified control: a menu item's
            // header button, an expander's header, a combo box's entry, a text box's clear button, a
            // slider's track buttons, a grid's corner button and column headers, a numeric field's or jog
            // button's spinner. Measured with the ancestor chain this audit prints.
            if (parent is MenuItem or Expander or ComboBox or TextBoxBase or Slider or DataGrid
                or DataGridColumnHeader or NumericField or JogButton)
                return parent;
        }

        return null;
    }

    /// <summary>The ancestor chain a failing line reports, so an unexpected offender shows who owns it.</summary>
    private static string Chain(DependencyObject element)
    {
        var chain = new List<string>();

        for (DependencyObject? parent = ParentOf(element); parent is not null && chain.Count < 6;
             parent = ParentOf(parent))
        {
            chain.Add(parent is FrameworkElement { } framework && !string.IsNullOrEmpty(framework.Name)
                ? $"{parent.GetType().Name}#{framework.Name}"
                : parent.GetType().Name);
        }

        return string.Join(" > ", chain);
    }

    private static DependencyObject? ParentOf(DependencyObject element) =>
        element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);

    /// <summary>
    /// What an operator can act on. <see cref="DataGridColumnHeader"/> is left out on purpose: the grid
    /// generates one per column definition, and nothing in this shell sorts or filters by them (wired
    /// sorting would have to add them back here).
    /// </summary>
    private static bool IsInteractive(UIElement element) =>
        element is (ButtonBase or TextBoxBase or ComboBox or TabItem or Slider or DataGrid
                    or PasswordBox or Calendar or DatePicker)
        && element is not DataGridColumnHeader;

    private static bool HasId(DependencyObject element) =>
        !string.IsNullOrEmpty(AutomationProperties.GetAutomationId(element));

    private static string Label(UIElement element) => element switch
    {
        ContentControl { Content: string text } => text,
        ContentControl { Content: TextBlock block } => block.Text,
        ContentControl content => content.Content?.ToString() ?? string.Empty,
        TextBox box => box.Text,
        _ => string.Empty,
    };
}
