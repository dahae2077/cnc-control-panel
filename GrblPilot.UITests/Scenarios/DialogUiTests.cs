/*
 * DialogUiTests.cs - part of GrblPilot UI tests
 *
 * Phase 2 acceptance: the menu's dialog commands really open a window with the right view in it, and
 * the dialog's own controls are wired.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using GrblPilot.Core.Communication;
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

    /// <summary>
    /// The connection dialog swaps its input fields with the transport: serial takes a port name and a
    /// baud rate, while telnet / raw TCP / WebSocket take a host/IP and a port.
    /// </summary>
    [Fact]
    public void ConnectionSettings_ShowsTheFieldsForTheChosenTransport() =>
        RunScenario("dialog-connection-network", (session, artifacts) =>
        {
            OpenConnectionDialog(session, StreamType.Tcp, ui =>
            {
                ui.IsVisibleAndSized("connection.box.host")
                    .Should().BeTrue("a network link is addressed by IP/host");
                ui.IsVisibleAndSized("connection.box.port")
                    .Should().BeTrue("a network link needs a port");
                ui.IsVisibleAndSized("connection.box.portName")
                    .Should().BeFalse("the serial port-name field must be hidden for a network link");

                // A picture of the dialog itself: the window's own capture is the shell, and this panel
                // is what the operator reads when aiming at a controller (debug bundle).
                ui.CaptureElement("connection.view",
                    Path.Combine(artifacts.Root, "connection-network.png"));
            });

            OpenConnectionDialog(session, StreamType.Serial, ui =>
            {
                ui.IsVisibleAndSized("connection.box.portName")
                    .Should().BeTrue("a serial link is addressed by port name");
                ui.IsVisibleAndSized("connection.box.host")
                    .Should().BeFalse("the host field must be hidden for a serial link");
            });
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

    /// <summary>
    /// Selects <paramref name="type"/> on the connection ViewModel, opens the settings dialog and runs
    /// <paramref name="inspect"/> against its controls while it is up.
    /// </summary>
    private static void OpenConnectionDialog(UiSession session, StreamType type, Action<Ui> inspect)
    {
        session.Main.Connection.StreamType = type;
        session.Ui.Pump();

        session.Ui.RunModal(
            () => session.Main.ToolWindows!.OpenConnectionSettingsCommand.Execute(null),
            window => inspect(new Ui(window)));
    }
}
