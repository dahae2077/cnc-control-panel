/*
 * ToolLengthUiTests.cs - part of GrblPilot UI tests
 *
 * Contract: the tools panel's three controller buttons really reach the controller. The panel's own
 * table is the app's file on disk; these presses are the ones that change what the machine holds, so
 * what they put on the wire is what this scenario fixes.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.Features.Tools;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The path that leaves the app: a measured length written into the controller's tool table, applied
/// from there, and taken off again — over a real socket, at a real simulator.
/// </summary>
/// <remarks>
/// The panel's rows come back from <c>tools.json</c> and are the operator's own table; only these
/// three presses go to the machine, which keeps its table in its own storage. Each button is disabled
/// until there is a link and a row to act on, so the scenario waits for the write to be possible
/// rather than pressing into nothing.
/// </remarks>
[Collection(UiCollection.Name)]
public sealed class ToolLengthUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void TheToolsPanel_WritesAppliesAndCancelsTheToolLength() =>
        RunScenario("tools-controller-length", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            ToolViewModel tools = session.Services.GetRequiredService<ToolViewModel>();
            session.Ui.SelectTab("shell.tab.tools");

            // 한 줄을 만들고 길이를 적는다 — 운영자가 측정해 적는 그 상자다.
            session.Ui.Invoke("tool.button.add");
            session.Ui.SetValue("tool.box.lengthOffset.1", "-12.5");

            session.Ui.WaitFor(() => tools.CanWrite, TimeSpan.FromSeconds(5))
                   .Should().BeTrue("연결됐고 공구가 골라졌으면 쓰기 버튼이 살아 있어야 한다\n" +
                                    session.DumpState());

            session.Ui.Invoke("tool.button.write");
            session.Ui.WaitFor(() => SentLines(session, "G10 L1 P1 Z-12.500").Count > 0,
                               TimeSpan.FromSeconds(5))
                   .Should().BeTrue("컨트롤러의 툴 테이블에 길이가 들어가야 한다\n" + session.DumpState());

            session.Ui.Invoke("tool.button.apply");
            session.Ui.WaitFor(() => SentLines(session, "G43 H1").Count > 0, TimeSpan.FromSeconds(5))
                   .Should().BeTrue("적용은 표에 있는 그 공구를 이름으로 불러야 한다\n" + session.DumpState());

            session.Ui.Invoke("tool.button.cancel");
            session.Ui.WaitFor(() => SentLines(session, "G49").Count > 0, TimeSpan.FromSeconds(5))
                   .Should().BeTrue("해제는 공구를 이름 대지 않는 G49다\n" + session.DumpState());

            session.Ui.Capture(artifacts.ScreenPath);
        });

    [Fact]
    public void TheToolsPanel_ReadsTheTableBackFromTheController() =>
        RunScenario("tools-read-controller-table", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            ToolViewModel tools = session.Services.GetRequiredService<ToolViewModel>();
            session.Ui.SelectTab("shell.tab.tools");

            // 한 줄을 만들어 컨트롤러 표에 적는다 — 이제 그 길이를 들고 있는 쪽은 기계다.
            session.Ui.Invoke("tool.button.add");
            session.Ui.SetValue("tool.box.lengthOffset.1", "-12.5");

            session.Ui.WaitFor(() => tools.CanWrite, TimeSpan.FromSeconds(5))
                   .Should().BeTrue("연결됐고 공구가 골라졌으면 쓰기 버튼이 살아 있어야 한다\n" +
                                    session.DumpState());

            session.Ui.Invoke("tool.button.write");
            session.Ui.WaitFor(() => SentLines(session, "G10 L1 P1 Z-12.500").Count > 0,
                               TimeSpan.FromSeconds(5))
                   .Should().BeTrue("컨트롤러의 툴 테이블에 길이가 들어가야 한다\n" + session.DumpState());

            // 화면의 값을 다른 수로 바꿔 둔다: 읽어 온 줄이 컨트롤러에서 온 것임을 가르는 조건이다.
            session.Ui.SetValue("tool.box.lengthOffset.1", "-99");

            session.Ui.Invoke("tool.button.read");

            // 그려진 상자의 값까지 본다 — VM 만 맞고 화면이 안 따라오는 결함을 막는다. peer 이름이
            // 아니라 TextBox 의 Text 를 읽어야 한다(이름은 라벨이라 값이 아니다).
            session.Ui.WaitFor(() => tools.Tools.Count == 1
                                     && session.Ui.Find("tool.box.lengthOffset.1")
                                            is System.Windows.Controls.TextBox drawn
                                     && drawn.Text == "-12.5",
                               TimeSpan.FromSeconds(5))
                   .Should().BeTrue("컨트롤러가 들고 있는 표가 화면에 와야 한다\n" + session.DumpState());

            tools.Tools[0].ToolNumber.Should().Be(1);

            session.Ui.Capture(artifacts.ScreenPath);
        });

    /// <summary>Lines the controller received that contain <paramref name="needle"/>.</summary>
    private static List<string> SentLines(UiSession session, string needle) =>
        session.Log.Lines.Where(line => line.Contains(needle)).ToList();
}
