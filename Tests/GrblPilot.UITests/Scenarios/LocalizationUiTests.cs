/*
 * LocalizationUiTests.cs - part of GrblPilot UI tests
 *
 * Phase 1 acceptance: the string dictionaries are wired into the rendered shell, culture switching
 * changes what is on screen, and neither culture is missing a key.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using GrblPilot.UI.Services;
using GrblPilot.Wpf.App.Services;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// Holds the resource plumbing that the Avalonia head had: strings come from per-culture
/// dictionaries, switching culture updates the live UI, and the two dictionaries stay complete.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class LocalizationUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>A header that exists in both dictionaries and differs between them (rail tab 0: Main).</summary>
    private const string RailTabId = "shell.tab.grbl";

    [Fact]
    public void SwitchingCulture_ChangesWhatTheUserSees() =>
        RunScenario("language-switch-headers", (session, _) =>
        {
            var localization = session.Services.GetRequiredService<ILocalizationService>();

            localization.Apply("ko-KR");
            session.Ui.Pump();
            string? korean = session.Ui.Text(RailTabId);
            korean.Should().NotBeNullOrWhiteSpace("the header must resolve from the Korean dictionary");

            localization.Apply("en-US");
            session.Ui.Pump();
            string? english = session.Ui.Text(RailTabId);
            english.Should().NotBeNullOrWhiteSpace("the header must resolve from the English dictionary");

            english.Should().NotBe(korean,
                "switching culture must change the rendered header, or DynamicResource is not wired");

            Output.WriteLine($"ko='{korean}' en='{english}'");
        });

    [Fact]
    public void UnknownCulture_FallsBackToTheDefaultAndStillRenders() =>
        RunScenario("language-unknown-culture", (session, _) =>
        {
            var localization = session.Services.GetRequiredService<ILocalizationService>();

            localization.Apply("xx-XX");
            session.Ui.Pump();

            localization.CurrentCulture.Should().Be(LocalizationService.DefaultCulture,
                "a stale setting must never leave the UI without strings");
            session.Ui.Text(RailTabId).Should().NotBeNullOrWhiteSpace();
        });

    [Fact]
    public void SwitchingTheme_KeepsTheShellRendered() =>
        RunScenario("theme-switch", (session, _) =>
        {
            var theme = session.Services.GetRequiredService<IThemeService>();

            theme.Apply(true);
            session.Ui.Pump();
            Application.Current!.ThemeMode.Should().Be(ThemeMode.Dark);
            session.Ui.IsVisibleAndSized("shell.tabs.main").Should().BeTrue(
                "the Fluent theme swap must not tear the layout down");

            theme.Apply(false);
            session.Ui.Pump();
            Application.Current.ThemeMode.Should().Be(ThemeMode.Light);
            session.Ui.IsVisibleAndSized("shell.tabs.main").Should().BeTrue();

            // The Application is process-wide, so the light theme would leak into whatever scenario runs
            // next — boot-theme exists to pin the shipped theme and would fail on the leftovers (measured;
            // the suite is otherwise order-dependent). Put the shipped theme back.
            theme.Apply(true);
            session.Ui.Pump();
        });

    [Fact]
    public void OpeningTheSettings_DoesNotChangeTheSettings() =>
        RunScenario("appconfig-radios-do-not-apply", (session, _) =>
        {
            var config = session.Main.AppConfig!;
            bool darkBefore = config.IsDarkTheme;
            bool stepJogBefore = config.IsJogStepMode;

            // The screen the operator opens to *read* the settings (a modal dialog from the menu now):
            // realising the radio groups must not touch them. When they were bound two-way, WPF's
            // radio-group housekeeping (unchecking the other radio) travelled back through the binding
            // and undid the setting — opening App Settings switched the theme to Light, and the jog-mode
            // pair had the same shape (defect D1, stack: RadioButton.UpdateRadioButtonGroup →
            // BindingExpression.UpdateSource → set_IsDarkTheme).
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
                            "the app settings dialog must be laid out");

                        config.IsDarkTheme.Should().Be(darkBefore,
                            "opening App Settings must not change the theme (D1)");
                        config.IsJogStepMode.Should().Be(stepJogBefore,
                            "opening App Settings must not change the jog mode (same defect shape)");
                        Application.Current!.ThemeMode.Should().Be(
                            darkBefore ? ThemeMode.Dark : ThemeMode.Light,
                            "and what is rendered must still be what the settings say");

                        // Choosing is still possible: the click runs the command that owns the setting.
                        ui.Invoke("appconfig.radio.jogContinuous");
                        config.IsJogStepMode.Should().BeFalse("clicking the radio must apply the mode");
                        ui.Invoke("appconfig.radio.jogStep");
                        config.IsJogStepMode.Should().Be(stepJogBefore, "and back again");

                        ui.Invoke("appconfig.radio.light");
                        Application.Current.ThemeMode.Should().Be(ThemeMode.Light,
                            "the radio really switches the theme when the operator picks it");

                        // Leave the process as it was found.
                        ui.Invoke("appconfig.radio.dark");
                        Application.Current.ThemeMode.Should().Be(ThemeMode.Dark);
                    })
                .Should().NotBeNull("설정 → 앱 must open the application settings dialog");
        });

    [Fact]
    public void BothCultureDictionaries_DefineTheSameKeys() =>
        UiPlatform.Run(() =>
        {
            ICollection<object?> korean = KeysOf("ko-KR");
            ICollection<object?> english = KeysOf("en-US");

            korean.Should().NotBeEmpty();
            english.Should().BeEquivalentTo(korean,
                "a key missing from one culture renders an empty control instead of a translated one");
        });

    /// <summary>Keys of a culture dictionary, loaded exactly the way the service loads it.</summary>
    private static ICollection<object?> KeysOf(string culture)
    {
        var dictionary = new ResourceDictionary { Source = new Uri(LocalizationService.UriFor(culture)) };
        return dictionary.Keys.Cast<object?>().ToList();
    }
}
