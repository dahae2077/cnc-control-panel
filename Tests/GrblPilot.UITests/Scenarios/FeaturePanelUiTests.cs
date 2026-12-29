/*
 * FeaturePanelUiTests.cs - part of GrblPilot UI tests
 *
 * Contract: the panels that exist are reachable from the shell, and the rest at least
 * load, bind and lay out on their own.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GrblPilot.Core.Macros;
using GrblPilot.UI.Features.Macros;
using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Features.Offsets;
using GrblPilot.UI.Features.Settings;
using GrblPilot.UI.Features.Tools;
using GrblPilot.App.Features.Macros;
using GrblPilot.App.Features.MachineStatus;
using GrblPilot.App.Features.Offsets;
using GrblPilot.App.Features.Probing;
using GrblPilot.App.Features.Settings;
using GrblPilot.App.Features.Tools;
using GrblPilot.App.Shell;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// A view that parses but never lays out, or whose converters do not resolve, is invisible to a build
/// and to a binding-warning scan. These scenarios put each ported panel on a real window.
/// </summary>
/// <remarks>
/// Panels whose host arrives later are still verified here, so a broken converter or a mistyped
/// automation id cannot sit unnoticed until then.
/// </remarks>
[Collection(UiCollection.Name)]
public sealed class FeaturePanelUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void TheProbingDialog_ShowsTheProbingPanel() =>
        RunScenario("panel-probing", (session, _) =>
        {
            // Probing is a modal since 2026-11-14: the jog panel's button opens it, and it is not in
            // the shell's tree until it does.
            session.Ui.Find("probing.view").Should().BeNull(
                "the panel lives in its dialog now, not in a column of the shell");

            session.OpenProbing(ui =>
            {
                ui.Require<ProbingPanelView>("probing.view");

                foreach (string id in new[] { "probing.button.z.minus", "probing.button.z.plus",
                                              "probing.button.x.minus", "probing.button.x.plus",
                                              "probing.button.y.minus", "probing.button.y.plus",
                                              "probing.text.direction",
                                              "probing.field.feedRate", "probing.field.maxDistance",
                                              "probing.field.offset",
                                              "probing.radio.toward", "probing.radio.away",
                                              "probing.button.start", "probing.button.cancel",
                                              "probing.button.setZero", "probing.button.close" })
                {
                    ui.IsVisibleAndSized(id).Should().BeTrue($"'{id}' must be on screen");
                }

                // The result line belongs to a probe: there is nothing to say until one has run.
                ui.Require<TextBlock>("probing.text.result").IsVisible.Should().BeFalse(
                    "the panel must not claim a result it does not have");

                // The pad's shape is the contract: X and Y are fixed squares (a fingertip lands on them
                // without aiming) and Z keeps that width stretched down the pad's height, because Z is the
                // axis the head travels along.
                foreach (string id in new[] { "probing.button.x.minus", "probing.button.x.plus",
                                              "probing.button.y.minus", "probing.button.y.plus" })
                {
                    var square = ui.Require<Button>(id);
                    square.ActualWidth.Should().BeApproximately(square.ActualHeight, 0.5,
                        $"'{id}' must be square ({square.ActualWidth:F0}x{square.ActualHeight:F0})");
                }

                foreach (string id in new[] { "probing.button.z.minus", "probing.button.z.plus" })
                {
                    var vertical = ui.Require<Button>(id);
                    vertical.ActualHeight.Should().BeGreaterThan(vertical.ActualWidth,
                        $"'{id}' must be stretched vertically " +
                        $"({vertical.ActualWidth:F0}x{vertical.ActualHeight:F0})");
                }
            }).Should().NotBeNull("the jog panel's probing button must open the dialog");
        });

    /// <summary>
    /// The direction pad replaces the drop-down: one press picks that direction, the ViewModel holds
    /// it and the pad reads it back. A drop-down on a touch panel was tap-open-tap-item for a choice
    /// the operator makes between probes.
    /// </summary>
    [Fact]
    public void TheProbingDirectionPad_SetsTheDirection() =>
        RunScenario("panel-probing-direction", (session, _) =>
        {
            session.Main.Probing.Direction.Should().Be("-Z",
                "a probe is set up on Z first, so it starts pointing down");

            session.OpenProbing(ui =>
            {
                ui.Text("probing.text.direction").Should().Be("-Z",
                    "and the pad's readout shows it");

                ui.Invoke("probing.button.x.plus");
                session.Main.Probing.Direction.Should().Be("+X");
                ui.Text("probing.text.direction").Should().Be("+X",
                    "the readout follows the button that was pressed");

                ui.Invoke("probing.button.y.minus");
                session.Main.Probing.Direction.Should().Be("-Y");
                ui.Text("probing.text.direction").Should().Be("-Y");
            });
        });

    [Fact]
    public void TheStatusBar_ShowsTheMachineStateAndBuffers() =>
        RunScenario("panel-status-bar", (session, _) =>
        {
            // The status bar is docked in the shell and binds the shell's own view model.
            session.Ui.Require<StatusBarView>("status.bar");

            // An empty WCS text is zero-width in an Auto column, so give the report a value the way a
            // status report would — otherwise this asserts layout of nothing.
            session.Main.Status.WorkCoordinateSystem = "G54";
            session.Ui.Pump();

            foreach (string id in new[] { "status.lamp.state", "status.text.state",
                                          "status.text.rxBuffer", "status.text.planBuffer",
                                          "status.text.wcs" })
            {
                session.Ui.IsVisibleAndSized(id).Should().BeTrue($"'{id}' must be on screen");
            }

            session.Ui.Text("status.text.wcs").Should().Be("G54",
                "the status bar shows the WCS the controller reported");

            Output.WriteLine($"state text: '{session.Ui.Text("status.text.state")}'");
        });

    // ── Machine-status panels (they live in the Grbl tab) ──

    [Fact]
    public void TheDro_LaysOutAndShowsAWorkPosition() =>
        RunScenario("panel-dro", (session, _) =>
            AssertViewLaysOut<DROControl, StatusViewModel>(session, "dro.view",
                "dro.text.x", "dro.text.y", "dro.text.z", "dro.button.zero.x",
                "dro.text.mpos.x"));

    [Fact]
    public void TheOverridePanel_LaysOut() =>
        RunScenario("panel-override", (session, _) =>
        {
            OverrideViewModel overrides = session.Services.GetRequiredService<OverrideViewModel>();
            overrides.ApplyReport(new GrblPilot.Core.Protocol.ControllerState
            {
                FeedRate = 850,
                FeedOverride = 175,
                RapidOverride = 50,
                SpindleOverride = 120,
            });

            UiViewHost.OnInactiveWindow(session, new OverrideView(), overrides, ui =>
            {
                foreach (string id in new[] { "override.view", "override.text.rate", "override.slider.feed",
                                              "override.slider.rapid", "override.slider.spindle" })
                    ui.IsVisibleAndSized(id).Should().BeTrue($"'{id}' must be on screen");

                // 이송·주축 슬라이더의 상한이 곧 컨트롤러가 받는 상한이다 — 여기서 줄이면 작업자가
                // 올릴 수 있는 값이 조용히 줄어든다.
                ui.Require<Slider>("override.slider.feed").Maximum.Should().Be(200,
                    "the feed override reaches 200%");
                ui.Require<Slider>("override.slider.spindle").Maximum.Should().Be(200,
                    "and so does the spindle override");

                // 급이송은 Grbl 이 세 단계만 받으므로 눈금으로 그 사실이 보여야 한다(100% 에서 멈춘
                // 것처럼 보이지 않도록).
                Slider rapid = ui.Require<Slider>("override.slider.rapid");
                rapid.Maximum.Should().Be(100);
                rapid.Ticks.Should().Equal(25d, 50d, 100d);
                rapid.TickPlacement.Should().NotBe(System.Windows.Controls.Primitives.TickPlacement.None,
                    "the three stops must be visible");
            });
        });

    /// <summary>
    /// 다이얼을 돌리면 컨트롤러가 실제로 따라오고, 그 값이 붙는다(100% 로 되돌아가지 않는다).
    /// </summary>
    /// <remarks>
    /// Grbl 은 절대값을 받지 않으므로 다이얼은 스텝을 보내 컨트롤러를 그 값까지 데려간다. 스텝이
    /// 나가지 않던 구현에서는 다음 상태보고(아직 100%)가 슬라이더를 되돌려 놓았다 — 사용자 보고가
    /// "100% 에서 조정하면 다시 100% 로 돌아온다"였다. 그래서 여기서는 **상태보고가 여러 번 오갈
    /// 시간을 준 뒤에도** 값이 남아 있는지 본다.
    /// </remarks>
    [Fact]
    public void TheFeedOverrideDial_MovesTheController_AndTheSettingSticks() =>
        RunScenario("override-dial", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            OverrideViewModel overrides = session.Main.Status.Overrides;
            overrides.FeedOverride.Should().Be(100, "the controller starts at 100%");

            // 상한까지 올려 본다: 작업자가 200% 를 원할 때 실제로 거기까지 가는지.
            overrides.FeedOverride = 200;
            session.Ui.PumpFor(TimeSpan.FromSeconds(1.5));

            overrides.FeedOverride.Should().Be(200,
                "the steps must have reached the controller; otherwise the next report puts the dial back to 100");

            overrides.SpindleOverride = 200;
            session.Ui.PumpFor(TimeSpan.FromSeconds(1.5));

            overrides.SpindleOverride.Should().Be(200, "the spindle override has the same range");

            overrides.FeedOverride = 80;
            session.Ui.PumpFor(TimeSpan.FromSeconds(1.5));

            overrides.FeedOverride.Should().Be(80, "dialling down goes the same way");

            // 100% 로 되돌리는 것은 스텝을 쌓지 않고 컨트롤러의 리셋 한 바이트로 끝난다 —
            // 시뮬레이터가 그 바이트를 받지 못하면 다음 보고가 80 으로 되돌린다.
            overrides.FeedOverride = 100;
            session.Ui.PumpFor(TimeSpan.FromSeconds(1.5));

            overrides.FeedOverride.Should().Be(100,
                "the reset byte must have reached the controller; otherwise the report puts the dial back to 80");

            session.Ui.Capture(artifacts.ScreenPath);
        });

    [Fact]
    public void TheSpindlePanel_LaysOut() =>
        RunScenario("panel-spindle", (session, _) =>
        {
            StatusViewModel vm = session.Services.GetRequiredService<StatusViewModel>();

            // Give it the values a real controller would have reported, so the shot is the panel an
            // operator sees rather than a disabled one.
            vm.SpindleMinRpm = 0d;
            vm.SpindleMaxRpm = 12000d;
            vm.SpindleRpmTarget = 6000d;
            vm.SpindleDirection = 'S';

            UiViewHost.OnInactiveWindow(session, new SpindlePanelView(), vm, ui =>
            {
                ui.IsVisibleAndSized("spindle.view").Should().BeTrue("'spindle.view' must lay out");
                ui.IsVisibleAndSized("spindle.slider.rpm").Should().BeTrue("'spindle.slider.rpm' must be on screen");
                ui.IsVisibleAndSized("spindle.text.rpm").Should().BeTrue("'spindle.text.rpm' must be on screen");
                ui.IsVisibleAndSized("spindle.button.ccw").Should().BeTrue("'spindle.button.ccw' must be on screen");
                ui.IsVisibleAndSized("spindle.button.off").Should().BeTrue("'spindle.button.off' must be on screen");
                ui.IsVisibleAndSized("spindle.button.cw").Should().BeTrue("'spindle.button.cw' must be on screen");
            });
        });

    [Fact]
    public void TheCoolantPanel_LaysOut() =>
        RunScenario("panel-coolant", (session, _) =>
            AssertViewLaysOut<CoolantPanelView, StatusViewModel>(session, "coolant.view",
                "coolant.toggle.flood", "coolant.toggle.mist"));

    /// <summary>
    /// 절삭유 토글은 **이름과 상태를 자기 안에** 담는다 — 이름 행 위, 상태 행 아래. 이름이 버튼 밖에
    /// 별도 라벨로 있으면 반 열 폭에서 둘이 서로를 밀어낸다(합치기 전 194.5 대 반 열 157).
    /// </summary>
    /// <remarks>
    /// 상태 행은 버튼의 IsChecked 를 따라간다 — ViewModel 이 아니라 **버튼**에 붙여 두었으므로 화면의
    /// 버튼과 글자가 갈라질 수 없다. 그래서 여기서는 누르는 경로(UIA)와 ViewModel 로 켜는 경로를 모두 본다.
    /// </remarks>
    [Fact]
    public void TheCoolantToggles_CarryTheirNameOverTheirState() =>
        RunScenario("panel-coolant-rows", (session, artifacts) =>
        {
            StatusViewModel vm = session.Services.GetRequiredService<StatusViewModel>();
            vm.IsFlood = false;
            vm.IsMist = false;

            // 절삭유가 실제로 받는 폭은 320 짜리 오른쪽 열의 반(157)이다 — 그 폭에서 렌더한다.
            // 창 폭(480)으로 넓게 띄우면 실제 폭에서만 드러나는 넘침을 숨기고, 찍히는 아티팩트도
            // 실제 모습이 아니게 된다. 높이는 자연 높이로 둔다(앱에서도 StackPanel 안의 자연 높이다).
            // Left·Top 으로 붙이는 것은 이제 **취향이 아니라 이 시나리오의 뜻**이다 — 이 패널이 실제로
            // 받는 폭이 157 이라는 것을 재는 자리라, 늘리지 않고 왼쪽에 둔다. (한때는 캡처를 위해서도
            // 필요했다: 캡처가 요소를 부모 오프셋에 그려 가운데 정렬이면 빈 PNG 가 나왔다. 그 고침은
            // `Ui.CaptureElement` 안에 있다 — `iss-0031`.)
            var panel = new CoolantPanelView
            {
                Width = 157d,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
            };

            UiViewHost.OnInactiveWindow(session, panel, vm, ui =>
            {
                static List<TextBlock> Rows(Ui ui, string id) =>
                    Ui.DescendantsOf<TextBlock>(ui.Require<ToggleButton>(id)).ToList();

                (string Id, string NameKey)[] toggles =
                [
                    ("coolant.toggle.flood", "Grbl_CoolantFlood"),
                    ("coolant.toggle.mist", "Grbl_CoolantMist"),
                ];

                foreach ((string id, string nameKey) in toggles)
                {
                    List<TextBlock> rows = Rows(ui, id);

                    // 이름 행 + 상태 행 둘뿐이다. 라벨이 버튼 밖으로 나가면 여기서 2 가 아니게 된다.
                    rows.Should().HaveCount(2, $"'{id}' carries its name over its state");

                    Application.Current.TryFindResource(nameKey).Should().BeOfType<string>(
                        $"'{nameKey}' must be in the locale dictionary");
                    rows[0].Text.Should().Be((string)Application.Current.TryFindResource(nameKey)!,
                        "the top row names the coolant");
                    rows[1].Text.Should().Be("OFF", "and the row under it is the state");
                }

                // 누른 경로: UIA 토글 → IsChecked → 상태 행.
                ui.SetChecked("coolant.toggle.flood", true);
                Rows(ui, "coolant.toggle.flood")[1].Text.Should().Be("ON");

                // ViewModel 경로: 상태보고가 절삭유를 켰을 때도 같은 행이 따라온다.
                vm.IsMist = true;
                ui.Pump();
                Rows(ui, "coolant.toggle.mist")[1].Text.Should().Be("ON");

                ui.CaptureElement("coolant.view", artifacts.ScreenPath);
            });
        });

    [Fact]
    public void TheThcMonitor_LaysOutWhenVisible() =>
        RunScenario("panel-thc", (session, _) =>
        {
            var viewModel = session.Services.GetRequiredService<THCMonitorViewModel>();
            viewModel.IsVisible = true;

            AssertViewLaysOut<THCMonitorView>(session, viewModel, "thc.view",
                "thc.text.voltage", "thc.button.close");
        });


    // ── offsets, tools, settings, macros ──

    [Fact]
    public void TheOffsetsPanel_LaysOutOnItsOwn() =>
        RunScenario("panel-offsets", (session, _) =>
            AssertViewLaysOut<OffsetView, OffsetViewModel>(session, "offset.view",
                "offset.button.g54", "offset.button.g59", "offset.button.g92",
                "offset.box.x", "offset.button.setToCurrent",
                "offset.button.save", "offset.button.load", "offset.button.cancel",
                "offset.text.status"));

    [Fact]
    public void TheToolTable_LaysOutOnItsOwn() =>
        RunScenario("panel-tools", (session, _) =>
            AssertViewLaysOut<ToolView, ToolViewModel>(session, "tool.view",
                "tool.button.add", "tool.button.remove", "tool.button.save", "tool.button.load",
                "tool.button.read", "tool.button.write", "tool.button.apply", "tool.button.cancel",
                "tool.list", "tool.text.status"));

    [Fact]
    public void TheSettingsList_LaysOutOnItsOwn() =>
        RunScenario("panel-settings", (session, _) =>
            AssertViewLaysOut<SettingsView, SettingsViewModel>(session, "settings.view",
                "settings.tabs", "settings.tree", "settings.button.export", "settings.button.import",
                "settings.button.save", "settings.button.restore"));

    /// <summary>
    /// The macro panel as an operator with no macros defined meets it: the way into the editor, and the
    /// line telling them how to add one.
    /// </summary>
    /// <remarks>
    /// The macros are the operator's own file, so the scenario registers the in-memory store: without
    /// it, "nothing defined yet" would depend on whose machine ran the suite.
    /// </remarks>
    [Fact]
    public void TheMacroPanel_LaysOutOnItsOwn() =>
        RunScenario("panel-macros", (session, _) =>
                AssertViewLaysOut<MacroExecuteView, MacroExecuteViewModel>(session, "macro.view",
                    "macro.list", "macro.button.manage", "macro.text.empty"),
            services => services.AddSingleton<IMacroStore, InMemoryMacroStore>());

    /// <summary>Resolves the ViewModel from the container and hosts the view on an inactive window.</summary>
    private static void AssertViewLaysOut<TView, TViewModel>(UiSession session, string rootId,
                                                             params string[] controlIds)
        where TView : UserControl, new()
        where TViewModel : class
    {
        session.Services.GetService(typeof(TViewModel)).Should().NotBeNull(
            $"'{typeof(TViewModel).Name}' must be in the container, or the panel binds to nothing");

        AssertViewLaysOut<TView>(session, session.Services.GetRequiredService<TViewModel>(), rootId,
            controlIds);
    }

    /// <summary>
    /// Puts a panel on an inactive window and checks it really laid out (<see cref="UiViewHost"/>).
    /// </summary>
    private static void AssertViewLaysOut<TView>(UiSession session, object viewModel, string rootId,
                                                params string[] controlIds)
        where TView : UserControl, new()
    {
        UiViewHost.OnInactiveWindow(session, new TView(), viewModel, ui =>
        {
            ui.IsVisibleAndSized(rootId).Should().BeTrue($"'{rootId}' must lay out");

            foreach (string id in controlIds)
                ui.IsVisibleAndSized(id).Should().BeTrue($"'{id}' must be on screen");
        });
    }
}
