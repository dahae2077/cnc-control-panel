/*
 * AlarmSurfaceUiTests.cs - part of GrblPilot UI tests
 *
 * The requirement this pins: when the controller locks itself (ALARM), the operator must be able to
 * read *why* on the machine screen, keep seeing where the axes are, and see the bar clear when the
 * alarm is unlocked. The state word alone ("Alarm") is not actionable — the receiver this replaces
 * showed the ALARM line in the status bar, and the binding was left dead in the port.
 *
 * The reports go in through the real protocol (IControllerProtocol.SetStream), so what is asserted is
 * the same path a controller's words take on a live link — not a view-model poke.
 *
 * 2026-11-13 / GrblPilot
 */

using System.Windows.Controls;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Protocol;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// An alarm on a live link: state, coordinates and the controller's own ALARM line, as rendered.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class AlarmSurfaceUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void AnAlarmIsShownWithItsCause_AndTheCoordinatesStayLive() =>
        RunScenario("alarm-surface", (session, artifacts) =>
        {
            IControllerProtocol protocol = session.Services.GetRequiredService<IControllerProtocol>();

            var stream = new ReportedStatusStream();
            protocol.SetStream(stream);
            session.Ui.Pump();

            // ① The axes were somewhere when the machine locked. The report is the only source of the
            //    coordinates, and an alarm must not take them off the screen — the operator needs the
            //    position to back the tool out.
            stream.Report("<Alarm|MPos:12.345,2.500,0.000|FS:0,0>");
            session.Ui.Pump();

            session.Status.State.Should().Be(ControllerStatus.Alarm,
                "the state the controller reports is what the bar shows");
            session.Status.MposX.Should().BeApproximately(12.345, 0.001,
                "the report has to reach the status model (the alert is not an empty bar)");
            session.Status.MposY.Should().BeApproximately(2.5, 0.001);

            var stateText = session.Ui.Require<TextBlock>("status.text.state");
            stateText.Text.Should().Be("Alarm", "the rendered state word follows the report");
            stateText.IsVisible.Should().BeTrue("the alarm has to be on screen, not only in the view model");

            // ② The controller says which alarm it is. The status bar displays its localized cause.
            stream.Report("ALARM:2");
            session.Ui.Pump();

            session.Status.Message.Should().NotBeNullOrWhiteSpace(
                "the ALARM line must surface a cause message to the operator");
            var message = session.Ui.Require<TextBlock>("status.text.message");
            message.Text.Should().Be(session.Status.Message);
            message.IsVisible.Should().BeTrue("the cause has to be drawn in the bar");

            session.Ui.Capture(artifacts.ScreenPath);

            // ③ Unlocking ($X) puts the machine back to Idle; the alarm line goes with it, so a later
            //    state is never read through the words of an alarm that is over.
            stream.Report("<Idle|MPos:12.345,2.500,0.000>");
            session.Ui.Pump();

            session.Status.State.Should().Be(ControllerStatus.Idle);
            session.Status.Message.Should().BeEmpty("the alarm is over, so its line has to go away");
            message.Text.Should().BeEmpty("the bar is redrawn, not left holding the old alarm");
            session.Status.MposX.Should().BeApproximately(12.345, 0.001,
                "the coordinates survive the transition — the axis did not move");
        });

    /// <summary>
    /// Status reports without a socket: the protocol's receive path is what feeds the app, so the
    /// scenario exercises the same parse and dispatch a live link would (see
    /// <c>IControllerProtocol.SetStream</c>).
    /// </summary>
    private sealed class ReportedStatusStream : ICommunicationStream
    {
        public event EventHandler<string> DataReceived = delegate { };

        public bool IsOpen => true;

        public int OutCount => 0;

        public StreamType Type => StreamType.Tcp;

        public CommandState State { get; set; }

        /// <summary>Plays a controller line — routed through the protocol exactly as a socket line is.</summary>
        public void Report(string line) => DataReceived(this, line);

        public int ReadByte() => -1;

        public void WriteByte(byte data)
        {
        }

        public void WriteBytes(byte[] bytes, int length)
        {
        }

        public void WriteCommand(string command)
        {
        }

        public void PurgeQueue()
        {
        }

        public void Dispose()
        {
        }
    }
}
