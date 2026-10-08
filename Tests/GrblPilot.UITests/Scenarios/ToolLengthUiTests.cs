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

    /// <summary>Lines the controller received that contain <paramref name="needle"/>.</summary>
    private static List<string> SentLines(UiSession session, string needle) =>
        session.Log.Lines.Where(line => line.Contains(needle)).ToList();
}
