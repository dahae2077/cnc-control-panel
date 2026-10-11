/*
 * LatheMachineViewUiTests.cs - part of GrblPilot UI tests
 *
 * The console's machine view: the bar in the chuck, the picture it is drawn from, and the stroke the
 * controller reports. These are the automation ids the 2D machine view was reverted with — fcdec76
 * reverted 4c9b26c ("선반 마법사에 2D 기계 뷰 — 소재·DRO·스트로크 연동 대화형 가공"), and this scenario
 * is the contract for bringing it back.
 *
 * The pilot's gate copies this file in on every check, so it is not meant to be edited by hand: an
 * edit here cannot change the verdict.
 */

using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The console's interactive half: the machine and the bar in its chuck, driven from the sizes on the
/// page, with the controller's own stroke on it. Everything is asserted through automation ids — what
/// the operator can see — so the picture may be drawn any way that shows those things.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class LatheMachineViewUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void TheMachineView_ShowsTheBarAndFollowsTheMachine() =>
        RunScenario("lathe-machine-view", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);
            Settle(session);

            session.Ui.SelectTab("shell.tab.lathe");

            // The machine is on the page, and an empty machine is still a machine — it says so.
            session.Ui.Find("lathe.machine").Should().NotBeNull(
                "the console must have a machine view: lathe.machine");
            session.Ui.IsVisibleAndSized("lathe.machine").Should().BeTrue(
                $"the machine must be on screen: {session.Ui.Describe("lathe.machine")}");
            session.Ui.IsVisibleAndSized("lathe.text.machineEmpty").Should().BeTrue(
                "nothing is in the chuck yet, and the console says so (lathe.text.machineEmpty)");

            // The bar goes into the chuck from the sizes on the page.
            session.Ui.SetValue("lathe.field.stockDiameter", "30");
            session.Ui.Key("lathe.field.stockDiameter", Key.Enter);
            session.Ui.SetValue("lathe.field.stockLength", "100");
            session.Ui.Key("lathe.field.stockLength", Key.Enter);
            session.Ui.Invoke("lathe.button.addStock");
            session.Ui.Pump();

            session.Ui.IsVisibleAndSized("lathe.text.machineEmpty").Should().BeFalse(
                "the bar is in the chuck, so the machine is not empty any more");
            session.Ui.IsVisibleAndSized("lathe.button.removeStock").Should().BeTrue(
                "a bar in the chuck can be taken out again: lathe.button.removeStock");

            // It is really drawn: the machine and the bar in its jaws are pixels, not only layout.
            Painted(session, session.Ui.Require<FrameworkElement>("lathe.machine"), Color.FromRgb(0x1F, 0x1F, 0x1F))
                .Should().BeGreaterThan(1000,
                    "the machine and the bar in its chuck must have been drawn, not only laid out");

            // The controller says how far the machine's slides go, and that reaches the screen.
            session.Ui.WaitFor(() => session.Ui.IsVisibleAndSized("lathe.text.stroke"), TimeSpan.FromSeconds(10))
                .Should().BeTrue($"the machine's own stroke must reach the picture\n{session.DumpState()}");

            string page = Path.Combine(artifacts.Root, "lathe-machine.png");
            session.Ui.CaptureElement("lathe.view", page);
            Output.WriteLine($"lathe machine page: {page}");
            session.Ui.Capture(artifacts.ScreenPath);

            // Taking the bar out leaves an empty machine again.
            session.Ui.Invoke("lathe.button.removeStock");
            session.Ui.Pump();
            session.Ui.IsVisibleAndSized("lathe.text.machineEmpty").Should().BeTrue(
                "the chuck is empty again, and the console says so");
        });

    /// <summary>Waits for the app's connect-time settings queries to finish before a run begins.</summary>
    private static void Settle(UiSession session) => session.Ui.PumpFor(TimeSpan.FromSeconds(2));

    /// <summary>
    /// The pixels of <paramref name="element"/> that are not <paramref name="background"/> — what it
    /// actually drew, measured inside the region it occupies.
    /// </summary>
    private static int Painted(UiSession session, FrameworkElement element, Color background)
    {
        Point origin = element
            .TransformToAncestor((Visual)session.Window.Content)
            .Transform(new Point(0, 0));

        return Pixels.CountNonBackground(session.Window, background, new Rect(origin, element.RenderSize));
    }
}
