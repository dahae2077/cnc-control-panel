/*
 * DialogUiTests.cs - part of GrblPilot UI tests
 *
 * Phase 2 acceptance: the menu's dialog commands really open a window with the right view in it, and
 * the dialog's own controls are wired.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using GrblPilot.UI.Features.Connection;
using GrblPilot.Wpf.App.Features.AppConfig;
using GrblPilot.Wpf.App.Features.Connection;
using GrblPilot.Wpf.App.Features.ToolWindows;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// Holds the dialog contract the Avalonia head had: <c>IWindowService</c> maps a ViewModel to its
/// View, the dialog is modal, and its commands are live (docs/wpf-migration-design.md §6.6).
/// </summary>
/// <remarks>
/// Two hosting shapes exist, and the assertions go through <see cref="Ui.RequireView{T}"/> so they
/// hold for both: About and the error reference are windows themselves, while the connection bar,
/// language panel and stepper wizard are panels that <c>WindowService</c> wraps in a dialog.
/// </remarks>
[Collection(UiCollection.Name)]
public sealed class DialogUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void OpeningAbout_ShowsTheAboutView_AndItsCloseButtonClosesIt() =>
        RunScenario("dialog-about", (session, _) =>
        {
            bool closeButtonWorked = false;

            Window? dialog = session.Ui.RunModal(
                () => session.Main.ToolWindows!.OpenAboutCommand.Execute(null),
                window =>
                {
                    // The dialog's own close button is what the user clicks; driving it by id proves
                    // CloseCommand → IClosableDialog.OnClose → Window.Close() is wired end to end.
                    var ui = new Ui(window);
                    ui.Invoke("dialog.close");
                    closeButtonWorked = !window.IsVisible;
                });

            dialog.Should().NotBeNull("the About command must open a dialog");
            Ui.RequireView<AboutView>(dialog!).Should().BeOfType<AboutView>();
            dialog!.Title.Should().NotBeNullOrWhiteSpace("the title comes from the string dictionary");
            closeButtonWorked.Should().BeTrue("the dialog's close button must close the window");

            Output.WriteLine($"about dialog title='{dialog.Title}'");
        });

    [Fact]
    public void OpeningConnectionSettings_ShowsTheConnectionView() =>
        RunScenario("dialog-connection", (session, _) =>
        {
            Window? dialog = session.Ui.RunModal(
                () => session.Main.ToolWindows!.OpenConnectionSettingsCommand.Execute(null),
                window => new Ui(window).IsVisibleAndSized("connection.button.connect")
                    .Should().BeTrue("the connection bar must be laid out, not a blank dialog"));

            dialog.Should().NotBeNull();
            Ui.RequireView<ConnectionView>(dialog!).Should().BeOfType<ConnectionView>();
            dialog!.DataContext.Should().BeOfType<ConnectionViewModel>(
                "the dialog binds the shell's own connection ViewModel");
        });

    [Fact]
    public void OpeningLanguageSettings_ShowsTheLanguageView() =>
        RunScenario("dialog-language", (session, _) =>
        {
            Window? dialog = session.Ui.RunModal(
                () => session.Main.ToolWindows!.OpenLanguageCommand.Execute(null),
                window => new Ui(window).IsVisibleAndSized("language.combo.culture")
                    .Should().BeTrue("the culture combo box must be on screen"));

            dialog.Should().NotBeNull();
            Ui.RequireView<LanguageView>(dialog!).Should().BeOfType<LanguageView>();
        });

    [Fact]
    public void OpeningTheErrorReference_ShowsBothLists() =>
        RunScenario("dialog-errors", (session, _) =>
        {
            Window? dialog = session.Ui.RunModal(
                () => session.Main.ToolWindows!.OpenErrorsAndAlarmsCommand.Execute(null),
                window =>
                {
                    var ui = new Ui(window);
                    ui.IsVisibleAndSized("errors.tabs").Should().BeTrue();
                    ui.IsVisibleAndSized("errors.list.alarms").Should().BeTrue(
                        "the alarm reference tab is the one shown first");
                });

            dialog.Should().NotBeNull();
            Ui.RequireView<ErrorsAndAlarmsView>(dialog!).Should().BeOfType<ErrorsAndAlarmsView>();
        });

    [Fact]
    public void OpeningTheStepperWizard_ShowsItsControls() =>
        RunScenario("dialog-stepper", (session, _) =>
        {
            Window? dialog = session.Ui.RunModal(
                () => session.Main.ToolWindows!.OpenStepperCalibrationCommand.Execute(null),
                window =>
                {
                    var ui = new Ui(window);
                    foreach (string id in new[] { "stepper.combo.axis", "stepper.button.read",
                                                  "stepper.button.goPlus", "stepper.button.goMinus",
                                                  "stepper.button.save" })
                    {
                        ui.IsVisibleAndSized(id).Should().BeTrue($"'{id}' must be on screen");
                    }
                });

            dialog.Should().NotBeNull();
            Ui.RequireView<StepperCalibrationView>(dialog!).Should().BeOfType<StepperCalibrationView>();
        });
}
