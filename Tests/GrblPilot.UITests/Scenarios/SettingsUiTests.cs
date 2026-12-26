/*
 * SettingsUiTests.cs - part of GrblPilot UI tests
 *
 * Contract: the controller settings dialog works end to end — built after the link came up it still
 * reads the controller, an edit in a row's own box makes Save live, and Save puts that row on the
 * wire and nothing else.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;
using GrblPilot.UI.Features.Settings;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The settings dialog on a real link.
/// </summary>
/// <remarks>
/// The panel is built when the operator first opens the dialog, which is after the link is already
/// up — <c>Connected</c> has been and gone. A panel that only waited for that event opened empty and
/// its Save button, fed by a change nothing ever announced, was dead. The same reading of "changed"
/// fixes both, so they are pinned together here: the value is typed into the row's own box, and what
/// the controller receives is read off the link's log.
/// </remarks>
[Collection(UiCollection.Name)]
public sealed class SettingsUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void TheSettingsDialog_ReadsTheController_AndWritesOnlyWhatChanged() =>
        RunScenario("settings-dialog", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            // The dialog's own ViewModel, built here exactly as the menu builds it: after the link.
            SettingsViewModel panel = session.Services.GetRequiredService<SettingsViewModel>();

            session.Ui.WaitFor(() => panel.Settings.Count > 0, TimeSpan.FromSeconds(10))
                   .Should().BeTrue(
                       "연결된 컨트롤러의 설정을, 대화상자를 여는 순간 읽어야 한다\n" + session.DumpState());

            session.Ui.RunModal(
                () => session.Main.ToolWindows!.OpenSettingsCommand.Execute(null),
                window =>
                {
                    var ui = new Ui(window);

                    ui.IsVisibleAndSized("settings.filter").Should().BeTrue(
                        "찾기 상자와 목록이 실제로 놓여 있어야 한다 — 빈 대화상자는 아니다");
                    ui.IsVisibleAndSized("settings.list").Should().BeTrue();

                    ui.Require<Button>("settings.button.save").IsEnabled.Should().BeFalse(
                        "아무것도 고치지 않았으니 저장할 것이 없다 — 예전에는 이 상태가 영원히 참이었다");

                    // Narrow the list to one row, then type into that row's own box.
                    ui.SetValue("settings.filter", "110");
                    ui.SetValue("settings.box.value.110", "1234.000");
                    ui.Pump();

                    ui.Require<Button>("settings.button.save").IsEnabled.Should().BeTrue(
                        "값을 고치면 저장할 것이 생긴다\n" + session.DumpState());

                    ui.Invoke("settings.button.save");
                    ui.Pump();

                    ui.CaptureElement("settings.view", Path.Combine(artifacts.Root, "settings-dialog.png"));
                });

            session.Ui.WaitFor(() => SentLines(session, "$110=1234").Count > 0, TimeSpan.FromSeconds(5))
                   .Should().BeTrue("저장은 바뀐 그 줄을 컨트롤러로 보내야 한다\n" + session.DumpState());

            panel.Settings.Where(setting => setting.IsDirty).Should().BeEmpty(
                "컨트롤러가 받은 줄은 더 이상 변경이 아니다");

            session.Ui.Capture(artifacts.ScreenPath);
        });

    [Fact]
    public void TheSettingsDialog_HostsTheStepperCalibrationTab() =>
        RunScenario("settings-stepper-tab", (session, artifacts) =>
        {
            session.Ui.RunModal(
                () => session.Main.ToolWindows!.OpenSettingsCommand.Execute(null),
                window =>
                {
                    var ui = new Ui(window);

                    ui.IsVisibleAndSized("settings.tabs").Should().BeTrue();
                    ui.SelectTab("settings.tab.stepperCalibration");
                    ui.Pump();

                    foreach (string id in new[] { "stepper.combo.axis", "stepper.button.read",
                                                  "stepper.box.distance", "stepper.button.goPlus",
                                                  "stepper.button.goMinus", "stepper.box.measured",
                                                  "stepper.button.save" })
                    {
                        ui.IsVisibleAndSized(id).Should().BeTrue($"'{id}' must be on screen");
                    }

                    ui.CaptureElement("settings.view", Path.Combine(artifacts.Root, "settings-stepper.png"));
                });
        });

    /// <summary>Lines the controller received that contain <paramref name="needle"/>.</summary>
    private static List<string> SentLines(UiSession session, string needle) =>
        session.Log.Lines.Where(line => line.Contains(needle)).ToList();
}
