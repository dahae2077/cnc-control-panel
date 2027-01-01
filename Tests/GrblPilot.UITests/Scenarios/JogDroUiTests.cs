/*
 * JogDroUiTests.cs - part of GrblPilot UI tests
 *
 * Contract: Jog buttons on the main window send $J= moves to the controller over a real socket,
 * and the rendered DRO displays ONLY the coordinates the firmware reports — never hardcoded or
 * locally mutated values.
 */

using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using GrblPilot.App.Controls;
using GrblPilot.App.Services;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Jog;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

[Collection(UiCollection.Name)]
public sealed class JogDroUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void MainWindowJogButtons_UpdateRenderedDroFromFirmwareReports() =>
        RunScenario("jog-dro-mainwindow", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            // Ensure the Grbl tab (hosting DROControl and JogView) is active.
            if (session.Main.MainTabIndex != 0)
                session.Ui.SelectTab("shell.tab.grbl");
            session.Ui.Pump();

            session.Ui.IsVisibleAndSized("jogdro.strip.text.x").Should().BeTrue("DRO X must be rendered on the main window");
            session.Ui.IsVisibleAndSized("jogdro.strip.x.plus").Should().BeTrue("Jog +X button must be rendered");

            // Select 1.0 mm step through the one-touch step chip (slot 4 default).
            session.Ui.Invoke("jogdro.strip.step.slot4");
            session.Ui.Pump();
            session.Main.Jog.CurrentStepDistance.Should().Be(1.0);

            AssertAxisJogUpdatesDro(session, "X", "jogdro.strip.x.plus", "jogdro.strip.x.minus",
                "jogdro.strip.text.x", "jogdro.strip.mpos.x", () => session.Status.PosX, () => session.Status.MposX);
            AssertAxisJogUpdatesDro(session, "Y", "jogdro.strip.y.plus", "jogdro.strip.y.minus",
                "jogdro.strip.text.y", "jogdro.strip.mpos.y", () => session.Status.PosY, () => session.Status.MposY);
            AssertAxisJogUpdatesDro(session, "Z", "jogdro.strip.z.plus", "jogdro.strip.z.minus",
                "jogdro.strip.text.z", "jogdro.strip.mpos.z", () => session.Status.PosZ, () => session.Status.MposZ);

            session.Log.Lines.Where(l => l.Contains("$J=G91")).Should().HaveCount(6,
                "every + and - press across X/Y/Z must send a real $J=G91 command to the firmware");

            session.Ui.Capture(artifacts.ScreenPath);
        });

    [Fact]
    public void Dro_DisplaysExactFirmwareReportedValues_NeverHardcoded() =>
        RunScenario("dro-firmware-truth", (session, _) =>
        {
            if (session.Main.MainTabIndex != 0)
                session.Ui.SelectTab("shell.tab.grbl");
            session.Ui.Pump();

            // Inject raw firmware status reports with distinct MPos and WCO values.
            // Work position must equal MPos - WCO as defined by the Grbl/grblHAL protocol.
            ControllerState report1 = GrblStateParser.ParseStatus(
                "<Idle|MPos:12.345,-6.789,3.210|WCO:2.000,-1.000,0.500|Bf:100,1023|FS:0,0>");
            session.Status.OnStatusReportReceived(report1);
            session.Ui.Pump();

            AssertDroText(session, "jogdro.strip.mpos.x", 12.345);
            AssertDroText(session, "jogdro.strip.mpos.y", -6.789);
            AssertDroText(session, "jogdro.strip.mpos.z", 3.210);
            AssertDroText(session, "jogdro.strip.text.x", 10.345);
            AssertDroText(session, "jogdro.strip.text.y", -5.789);
            AssertDroText(session, "jogdro.strip.text.z", 2.710);

            // A second firmware report must replace the displayed DRO values verbatim.
            ControllerState report2 = GrblStateParser.ParseStatus(
                "<Idle|MPos:0.000,0.000,0.000|WCO:0.000,0.000,0.000|Bf:100,1023|FS:0,0>");
            session.Status.OnStatusReportReceived(report2);
            session.Ui.Pump();

            AssertDroText(session, "jogdro.strip.mpos.x", 0.0);
            AssertDroText(session, "jogdro.strip.mpos.y", 0.0);
            AssertDroText(session, "jogdro.strip.mpos.z", 0.0);
            AssertDroText(session, "jogdro.strip.text.x", 0.0);
            AssertDroText(session, "jogdro.strip.text.y", 0.0);
            AssertDroText(session, "jogdro.strip.text.z", 0.0);

            // Pressing a jog button while disconnected (no firmware report arrives) must NOT alter DRO.
            var plusX = session.Ui.Require<JogButton>("jogdro.strip.x.plus");
            plusX.Press();
            plusX.Release();
            session.Ui.Pump();

            AssertDroText(session, "jogdro.strip.mpos.x", 0.0);
            AssertDroText(session, "jogdro.strip.text.x", 0.0);
        });

    [Fact]
    public void Dro_DrawsTheDecimalPlacesChosenInTheApplicationSettings()
    {
        // Saving must not touch the operator's own settings file on this computer.
        string configPath = Path.Combine(Path.GetTempPath(), $"grblpilot-dro-{Guid.NewGuid():N}.json");

        RunScenario("dro-decimal-places", (session, artifacts) =>
        {
            if (session.Main.MainTabIndex != 0)
                session.Ui.SelectTab("shell.tab.grbl");

            session.Status.OnStatusReportReceived(GrblStateParser.ParseStatus(
                "<Idle|MPos:12.345,-0.004,3.210|WCO:2.000,0.000,0.500|Bf:100,1023|FS:0,0>"));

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
                    dialogUi.Require<ComboBox>("appconfig.combo.droDecimals").SelectedIndex = 1;
                    session.Ui.Pump();
                    dialogUi.Invoke("appconfig.button.save");
                    session.Ui.Pump();
                    dialogUi.CaptureElement("appconfig.view",
                        artifacts.ScreenPath.Replace(".png", "-settings.png", StringComparison.Ordinal));
                });
            session.Ui.Pump();

            session.Ui.Text("jogdro.strip.text.x")!.Trim().Should().Be("10.3");
            session.Ui.Text("jogdro.strip.mpos.x").Should().Be("M 12.3");
            session.Ui.Text("jogdro.strip.text.y")!.Trim().Should().Be("0.0", "a rounded zero has no sign");
            session.Ui.Capture(artifacts.ScreenPath);

            new AppConfigService(filePath: configPath).GetInt("AppConfig", "DroDecimalPlaces")
                .Should().Be(1, "the choice survives a restart");

            session.Main.AppConfig!.DroDecimalPlaces = 3;
            session.Ui.Pump();
            session.Ui.Text("jogdro.strip.text.x")!.Trim().Should().Be("10.345", "only the text was shortened");
        }, services => services.AddSingleton<IAppConfigService>(_ => new AppConfigService(filePath: configPath)));

        File.Delete(configPath);
    }

    [Fact]
    public void RapidRepeatedJogClicks_AllReachFirmwareAndUpdateDro() =>
        RunScenario("jog-dro-rapid-clicks", (session, _) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            if (session.Main.MainTabIndex != 0)
                session.Ui.SelectTab("shell.tab.grbl");
            session.Ui.Pump();

            session.Ui.Invoke("jogdro.strip.step.slot4");
            session.Ui.Pump();

            double startMpos = session.Status.MposX;
            const int clicks = 10;

            for (int i = 0; i < clicks; i++)
            {
                PressJogButton(session, "jogdro.strip.x.plus");
            }

            session.Ui.WaitFor(
                () => session.Log.Lines.Count(l => l.Contains("$J=G91 X1.000")) == clicks,
                TimeSpan.FromSeconds(5))
                .Should().BeTrue(
                    $"all {clicks} rapid +X presses must reach the firmware " +
                    $"(got {session.Log.Lines.Count(l => l.Contains("$J=G91 X1.000"))})");

            // The simulator executes overlapping $J= tasks concurrently rather than queuing them in a
            // planner buffer, so the exact final coordinate is whatever the firmware reports — assert
            // that motion occurred and that the rendered DRO mirrors the firmware's reported MPos.
            session.Ui.WaitFor(
                () => session.Status.State == ControllerStatus.Idle
                      && session.Status.MposX > startMpos
                      && Math.Abs(ParseDro(session, "jogdro.strip.mpos.x") - session.Status.MposX) < 0.01,
                TimeSpan.FromSeconds(10))
                .Should().BeTrue(
                    $"DRO must follow firmware after {clicks} rapid clicks " +
                    $"(VM={session.Status.MposX:F3}, UI='{session.Ui.Text("jogdro.strip.mpos.x")}')");

            Output.WriteLine($"rapid {clicks}x +X: {startMpos:F3} -> {session.Status.MposX:F3} (UI='{session.Ui.Text("jogdro.strip.mpos.x")}')");
        });

    [Fact]
    public void SequentialRepeatedJogClicks_EachUpdatesDroToExactFirmwarePosition() =>
        RunScenario("jog-dro-sequential-clicks", (session, _) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            if (session.Main.MainTabIndex != 0)
                session.Ui.SelectTab("shell.tab.grbl");
            session.Ui.Pump();

            session.Ui.Invoke("jogdro.strip.step.slot4");
            session.Ui.Pump();

            double expected = session.Status.MposX;
            const int clicks = 5;

            for (int i = 1; i <= clicks; i++)
            {
                expected += 1.0;
                PressJogButton(session, "jogdro.strip.x.plus");

                session.Ui.WaitFor(
                    () => session.Status.State == ControllerStatus.Idle
                          && Math.Abs(session.Status.MposX - expected) < 0.05
                          && Math.Abs(ParseDro(session, "jogdro.strip.mpos.x") - session.Status.MposX) < 0.01
                          && Math.Abs(ParseDro(session, "jogdro.strip.text.x") - session.Status.PosX) < 0.01,
                    TimeSpan.FromSeconds(5))
                    .Should().BeTrue(
                        $"click #{i}/{clicks} must reach {expected:F3} mm and match DRO " +
                        $"(VM MPos={session.Status.MposX:F3}, UI MPos='{session.Ui.Text("jogdro.strip.mpos.x")}')");
            }

            session.Log.Lines.Count(l => l.Contains("$J=G91 X1.000")).Should().Be(clicks);
            Output.WriteLine($"sequential {clicks}x +X: final MPos={session.Status.MposX:F3}, UI='{session.Ui.Text("jogdro.strip.mpos.x")}'");
        });

    private void AssertAxisJogUpdatesDro(
        UiSession session,
        string axis,
        string plusButtonId,
        string minusButtonId,
        string wposDroId,
        string mposDroId,
        Func<double> wposVm,
        Func<double> mposVm)
    {
        double startMpos = mposVm();
        double startWpos = wposVm();

        PressJogButton(session, plusButtonId);

        session.Ui.WaitFor(
            () => Math.Abs(mposVm() - (startMpos + 1.0)) < 0.05
                  && Math.Abs(ParseDro(session, mposDroId) - mposVm()) < 0.01
                  && Math.Abs(ParseDro(session, wposDroId) - wposVm()) < 0.01,
            TimeSpan.FromSeconds(5))
            .Should().BeTrue(
                $"{axis}+ must move firmware and update rendered DRO (start MPos={startMpos:F3}, VM MPos={mposVm():F3}, UI MPos='{session.Ui.Text(mposDroId)}', UI WPos='{session.Ui.Text(wposDroId)}')");

        double afterPlusMpos = mposVm();
        double afterPlusWpos = wposVm();
        AssertDroText(session, mposDroId, afterPlusMpos);
        AssertDroText(session, wposDroId, afterPlusWpos);

        PressJogButton(session, minusButtonId);

        session.Ui.WaitFor(
            () => Math.Abs(mposVm() - startMpos) < 0.05
                  && Math.Abs(ParseDro(session, mposDroId) - mposVm()) < 0.01
                  && Math.Abs(ParseDro(session, wposDroId) - wposVm()) < 0.01,
            TimeSpan.FromSeconds(5))
            .Should().BeTrue(
                $"{axis}- must return firmware and update rendered DRO (start MPos={startMpos:F3}, VM MPos={mposVm():F3}, UI MPos='{session.Ui.Text(mposDroId)}', UI WPos='{session.Ui.Text(wposDroId)}')");

        Output.WriteLine($"{axis}: {startWpos:F3} -> {afterPlusWpos:F3} -> {wposVm():F3} (MPos {startMpos:F3} -> {afterPlusMpos:F3} -> {mposVm():F3})");
    }

    private static void PressJogButton(UiSession session, string automationId)
    {
        var button = session.Ui.Require<JogButton>(automationId);
        button.IsEnabled.Should().BeTrue($"{automationId} must be enabled");
        button.Press();
        button.Release();
        session.Ui.Pump();
    }

    private static void AssertDroText(UiSession session, string automationId, double expected)
    {
        double shown = ParseDro(session, automationId);
        shown.Should().BeApproximately(expected, 0.001,
            $"'{automationId}' must display the exact firmware-reported value");
    }

    private static double ParseDro(UiSession session, string automationId)
    {
        string text = session.Ui.Text(automationId) ?? string.Empty;
        Match match = Regex.Match(text, @"[-+]?\d+(?:[.,]\d+)?");

        foreach (CultureInfo culture in new[] { CultureInfo.CurrentCulture, CultureInfo.InvariantCulture })
        {
            if (match.Success && double.TryParse(match.Value, NumberStyles.Float, culture, out double value))
                return value;
        }

        throw new InvalidOperationException($"'{automationId}' did not hold a number: '{text}'");
    }
}
