/*
 * OffsetUiTests.cs - part of GrblPilot UI tests
 *
 * Contract: the offsets screen reads the coordinate systems the controller holds, over a real socket
 * at a real simulator. The panel's cache and the machine's table are two different things, and only
 * this read puts the machine's numbers on screen — the ones the viewer, the NGC parameters and a
 * later save all work from.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;
using GrblPilot.UI.Features.Offsets;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The path that comes back from the machine: a coordinate system set outside the app, read into the
/// panel by its own 불러오기 button and drawn there.
/// </summary>
/// <remarks>
/// The value is set with the app's own MDI line rather than through the offsets screen, so what the
/// read brings back cannot be the panel echoing what it wrote itself. MDI belongs to the main tab,
/// which is why the line goes out before the scenario changes screens.
/// </remarks>
[Collection(UiCollection.Name)]
public sealed class OffsetUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void TheOffsetsScreen_ReadsTheCoordinateSystemsTheControllerHolds() =>
        RunScenario("offsets-read-controller-table", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            OffsetViewModel offsets = session.Services.GetRequiredService<OffsetViewModel>();

            // 기계의 G54 를 앱 밖에서 바꾼다 — 운영자가 MDI 에 적는 그 줄이다.
            session.Ui.SetValue("mdi.box.command", "G10 L2 P1 X10 Y20 Z30");
            session.Ui.Invoke("mdi.button.send");

            session.Ui.WaitFor(() => Received(session, "G10 L2 P1").Count > 0, TimeSpan.FromSeconds(5))
                   .Should().BeTrue("G54 를 기계에 적어야 한다\n" + session.DumpState());

            session.Ui.SelectTab("shell.tab.offsets");

            // 화면은 아직 기계의 값이 아니다: 캐시는 앱이 마지막으로 읽은 것을 들고 있다.
            // (상자는 double 을 그대로 바인딩하므로 10 은 "10" 이다 — 서식이 붙지 않는다.)
            Drawn(session, "offset.box.x").Text.Should().NotBe("10",
                "읽기 전의 화면은 기계의 표가 아니다");

            session.Ui.WaitFor(() => offsets.LoadOffsetCommand.CanExecute(null), TimeSpan.FromSeconds(5))
                   .Should().BeTrue("링크가 열렸으면 불러오기가 살아 있어야 한다\n" + session.DumpState());

            session.Ui.Invoke("offset.button.load");

            // 그려진 상자의 값까지 본다 — VM 만 맞고 화면이 안 따라오는 결함을 막는다.
            session.Ui.WaitFor(() => offsets.OffsetX == 10d
                                     && Drawn(session, "offset.box.x").Text == "10"
                                     && Drawn(session, "offset.box.y").Text == "20"
                                     && Drawn(session, "offset.box.z").Text == "30",
                               TimeSpan.FromSeconds(5))
                   .Should().BeTrue("컨트롤러가 들고 있는 좌표계가 화면에 와야 한다\n" + session.DumpState());

            // 읽었다는 사실은 컨트롤러에게도 물어볼 수 있다: $# 이 나갔는지.
            Received(session, "$#").Should().NotBeEmpty("읽기는 $# 요청이다");

            offsets.StatusMessage.Should().NotBeEmpty("무엇을 읽었는지 화면이 말해야 한다");

            session.Ui.Capture(artifacts.ScreenPath);
        });

    /// <summary>The drawn text box with this id — the peer name of a box is a label, not its value.</summary>
    private static TextBox Drawn(UiSession session, string automationId) =>
        session.Ui.Require<TextBox>(automationId);

    /// <summary>Lines the controller received that contain <paramref name="needle"/>.</summary>
    private static List<string> Received(UiSession session, string needle) =>
        session.Log.Lines.Where(line => line.Contains(needle)).ToList();
}
